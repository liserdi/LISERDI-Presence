using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.Aion2.Services;

/// <summary>
/// Read-only client for the public character endpoints used by the NCSOFT AION 2
/// character website. These are unofficial/private web endpoints, not a supported
/// developer API; response JSON is retained so fields can be added without throwing
/// away data this version does not yet model.
/// </summary>
public sealed class Aion2PublicApiClient : IDisposable
{
    private const string SearchEndpoint =
        "https://api-search.plaync.com/aion2global/search/v2/character";
    private const string CharacterBase = "https://aion2.plaync.com";
    private const int MaximumResponseBytes = 4 * 1024 * 1024;
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultHostInterval = TimeSpan.FromSeconds(1);
    private static readonly Regex HtmlTagPattern = new("<[^>]+>", RegexOptions.Compiled);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly TimeSpan _minimumHostInterval;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _nextRequestAt =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _hostGates =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CachedCharacter> _characterCache =
        new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public Aion2PublicApiClient(HttpClient? httpClient = null, TimeSpan? minimumHostInterval = null)
    {
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        _minimumHostInterval = minimumHostInterval ?? DefaultHostInterval;
    }

    public async Task<Aion2ApiCharacterData> GetCharacterAsync(
        Aion2CharacterIdentity identity,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(identity);

        var region = Aion2CharacterIdentity.RegionFromServerId(identity.ServerId);
        if (region is null || !string.Equals(region, identity.Region, StringComparison.OrdinalIgnoreCase))
        {
            throw new Aion2ApiException("Не вдалося підтвердити регіон сервера персонажа.");
        }

        var cacheKey = $"{region}|{identity.ServerId}|{identity.CharacterName}";
        if (_characterCache.TryGetValue(cacheKey, out var cached) &&
            DateTimeOffset.UtcNow - cached.RetrievedAtUtc < CacheLifetime)
        {
            return cached.Data;
        }

        var characterId = await FindCharacterIdAsync(identity, region, cancellationToken)
            .ConfigureAwait(false);

        var infoUri = BuildCharacterUri("info", characterId, identity.ServerId, region);
        var info = await GetJsonAsync(infoUri, cancellationToken).ConfigureAwait(false);

        var equipmentUri = BuildCharacterUri("equipment", characterId, identity.ServerId, region);
        var equipment = await GetJsonAsync(equipmentUri, cancellationToken).ConfigureAwait(false);

        var data = new Aion2ApiCharacterData(
            characterId,
            identity.ServerId,
            region,
            DateTimeOffset.UtcNow,
            info,
            equipment);

        // Only cache a fully validated pair. If one endpoint fails, a later attempt can retry.
        _characterCache[cacheKey] = new CachedCharacter(data.RetrievedAtUtc, data);
        return data;
    }

    public Task<JsonElement> GetDaevanionBoardAsync(
        Aion2ApiCharacterData character,
        int boardId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (boardId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(boardId));
        }

        var uri = BuildCharacterUri(
            "daevanion/detail",
            character.CharacterId,
            character.ServerId,
            character.Region,
            ("boardId", boardId.ToString()));
        return GetJsonAsync(uri, cancellationToken);
    }

    public async Task<IReadOnlyList<Aion2DaevanionBoard>> GetAllDaevanionBoardsAsync(
        Aion2ApiCharacterData character,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(character);

        var boards = Aion2ApiCharacterData.TryGet(character.Daevanion, "boardList");
        if (boards is not { ValueKind: JsonValueKind.Array } boardArray)
        {
            return [];
        }

        var results = new List<Aion2DaevanionBoard>();
        foreach (var board in boardArray.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!board.TryGetProperty("id", out var idElement) ||
                !idElement.TryGetInt32(out var boardId) ||
                boardId <= 0)
            {
                continue;
            }

            var name = board.TryGetProperty("name", out var nameElement) &&
                       nameElement.ValueKind == JsonValueKind.String
                ? nameElement.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(name))
            {
                name = $"Дошка {boardId}";
            }

            var detail = await GetDaevanionBoardAsync(character, boardId, cancellationToken)
                .ConfigureAwait(false);
            results.Add(new Aion2DaevanionBoard(boardId, name, detail));
        }

        return results;
    }

    public void InvalidateCharacterCache()
    {
        _characterCache.Clear();
    }

    private async Task<string> FindCharacterIdAsync(
        Aion2CharacterIdentity identity,
        string region,
        CancellationToken cancellationToken)
    {
        var query = string.Join("&",
        [
            $"keyword={Uri.EscapeDataString(identity.CharacterName)}",
            $"region={Uri.EscapeDataString(region)}",
            "localeInfo=en-US"
        ]);
        var uri = new Uri($"{SearchEndpoint}?{query}");
        var response = await GetJsonAsync(uri, cancellationToken).ConfigureAwait(false);

        if (response.ValueKind != JsonValueKind.Object ||
            !response.TryGetProperty("list", out var list) ||
            list.ValueKind != JsonValueKind.Array)
        {
            throw new Aion2ApiException("Пошук персонажа повернув неочікувану відповідь.", requestUri: uri);
        }

        foreach (var candidate in list.EnumerateArray())
        {
            var name = CleanName(ReadString(candidate, "name"));
            var serverId = ReadStringOrNumber(candidate, "serverId");
            var encodedId = ReadString(candidate, "characterId");

            if (!string.Equals(name, identity.CharacterName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(serverId, identity.ServerId, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(encodedId))
            {
                continue;
            }

            var characterId = Uri.UnescapeDataString(encodedId);
            if (characterId.Length is < 8 or > 256)
            {
                throw new Aion2ApiException("API повернув некоректний ідентифікатор персонажа.", requestUri: uri);
            }

            return characterId;
        }

        throw new Aion2ApiException(
            "У публічному профілі NCSOFT не знайдено точного збігу імені та сервера. Дані профілю не оновлено.",
            requestUri: uri);
    }

    private async Task<JsonElement> GetJsonAsync(Uri uri, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt <= 2; attempt++)
        {
            await WaitForHostSlotAsync(uri.Host, cancellationToken).ConfigureAwait(false);

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.UserAgent.ParseAdd("LISERDI-Presence/0.4");
            request.Headers.Referrer = new Uri($"{CharacterBase}/en-us/characters/index");

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if ((response.StatusCode == HttpStatusCode.TooManyRequests ||
                 response.StatusCode == HttpStatusCode.ServiceUnavailable) &&
                attempt < 2)
            {
                var delay = GetRetryDelay(response, attempt);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new Aion2ApiException(
                    $"API NCSOFT повернув HTTP {(int)response.StatusCode} ({response.StatusCode}).",
                    response.StatusCode,
                    uri);
            }

            if (response.Content.Headers.ContentLength is > MaximumResponseBytes)
            {
                throw new Aion2ApiException("Відповідь API перевищує допустимий розмір.", response.StatusCode, uri);
            }

            var json = await ReadBoundedAsync(
                response.Content,
                MaximumResponseBytes,
                cancellationToken).ConfigureAwait(false);

            try
            {
                using var document = JsonDocument.Parse(json, new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 64
                });
                return document.RootElement.Clone();
            }
            catch (JsonException exception)
            {
                throw new Aion2ApiException(
                    "API NCSOFT повернув некоректний JSON.",
                    response.StatusCode,
                    uri,
                    exception);
            }
        }

        throw new Aion2ApiException("API NCSOFT не відповідає після повторних спроб.", requestUri: uri);
    }

    private async Task WaitForHostSlotAsync(string host, CancellationToken cancellationToken)
    {
        var gate = _hostGates.GetOrAdd(host, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = DateTimeOffset.UtcNow;
            var next = _nextRequestAt.GetOrAdd(host, now);
            var scheduled = next > now ? next : now;
            _nextRequestAt[host] = scheduled + _minimumHostInterval;

            var delay = scheduled - now;
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        var retryAfter = response.Headers.RetryAfter;
        var delay = retryAfter?.Delta;

        if (delay is null && retryAfter?.Date is { } retryAt)
        {
            delay = retryAt - DateTimeOffset.UtcNow;
        }

        delay ??= TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
        return TimeSpan.FromMilliseconds(Math.Clamp(delay.Value.TotalMilliseconds, 1000, 60_000));
    }

    private static async Task<string> ReadBoundedAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > maximumBytes)
            {
                throw new Aion2ApiException("Відповідь API перевищує допустимий розмір.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static Uri BuildCharacterUri(
        string endpoint,
        string characterId,
        string serverId,
        string region,
        params (string Key, string Value)[] extra)
    {
        var parameters = new List<(string Key, string Value)>
        {
            ("region", region),
            ("lang", "en-US"),
            ("characterId", characterId),
            ("serverId", serverId)
        };
        parameters.AddRange(extra);

        var query = string.Join("&", parameters.Select(parameter =>
            $"{Uri.EscapeDataString(parameter.Key)}={Uri.EscapeDataString(parameter.Value)}"));
        return new Uri($"{CharacterBase}/api/character/{endpoint}?{query}");
    }

    private static string CleanName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var withoutTags = HtmlTagPattern.Replace(value, string.Empty);
        return WebUtility.HtmlDecode(withoutTags).Trim();
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        return element.ValueKind == JsonValueKind.Object &&
               element.TryGetProperty(propertyName, out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static string? ReadStringOrNumber(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            _ => null
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }

        foreach (var gate in _hostGates.Values)
        {
            gate.Dispose();
        }

        _hostGates.Clear();
        _characterCache.Clear();
    }

    private sealed record CachedCharacter(
        DateTimeOffset RetrievedAtUtc,
        Aion2ApiCharacterData Data);
}
