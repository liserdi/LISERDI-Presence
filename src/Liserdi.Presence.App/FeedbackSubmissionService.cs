using System.Net.Http;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Liserdi.Presence.App;

internal enum FeedbackCategory
{
    Bug,
    Suggestion,
    Other
}

internal sealed class FeedbackSubmissionService
{
    internal const int MaximumMessageLength = 1500;

    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private readonly HttpClient _httpClient;
    private readonly Func<string?> _endpointProvider;

    public FeedbackSubmissionService()
        : this(SharedHttpClient, FeedbackWebhookEndpoint.GetWebhookUrl)
    {
    }

    internal FeedbackSubmissionService(HttpClient httpClient, Func<string?> endpointProvider)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _endpointProvider = endpointProvider ?? throw new ArgumentNullException(nameof(endpointProvider));
    }

    internal bool IsConfigured => !string.IsNullOrWhiteSpace(_endpointProvider());

    internal async Task SendAsync(
        FeedbackCategory category,
        string message,
        string appVersion,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new InvalidOperationException("Повідомлення не може бути порожнім.");
        }

        var normalizedMessage = message.Trim();
        if (normalizedMessage.Length > MaximumMessageLength)
        {
            throw new InvalidOperationException(
                $"Повідомлення має містити не більше {MaximumMessageLength} символів.");
        }

        var categoryName = category switch
        {
            FeedbackCategory.Bug => "Помилка",
            FeedbackCategory.Suggestion => "Пропозиція",
            FeedbackCategory.Other => "Інше",
            _ => throw new InvalidOperationException("Невідомий тип повідомлення.")
        };

        var version = string.IsNullOrWhiteSpace(appVersion)
            ? "невідома"
            : appVersion.Trim();

        if (version.Length > 40)
        {
            version = version[..40];
        }

        var endpoint = ValidateEndpoint(_endpointProvider());
        var payload = new
        {
            username = "LISERDI Presence",
            allowed_mentions = new
            {
                parse = Array.Empty<string>()
            },
            embeds = new[]
            {
                new
                {
                    title = $"Зворотний зв’язок · {categoryName}",
                    description = normalizedMessage,
                    color = 0x6252E8,
                    fields = new[]
                    {
                        new { name = "Категорія", value = categoryName, inline = true },
                        new { name = "Версія", value = $"v{version}", inline = true }
                    },
                    footer = new { text = "Анонімне повідомлення LISERDI Presence" },
                    timestamp = DateTimeOffset.UtcNow
                }
            }
        };

        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync(endpoint, content, cancellationToken);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new InvalidOperationException(
                "Discord тимчасово обмежив надсилання. Спробуй трохи пізніше.");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Discord не прийняв повідомлення (HTTP {(int)response.StatusCode}).");
        }
    }

    private static Uri ValidateEndpoint(string? endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "discord.com", StringComparison.OrdinalIgnoreCase)
            || uri.Port != 443
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !System.Text.RegularExpressions.Regex.IsMatch(
                uri.AbsolutePath,
                @"^/api/webhooks/[0-9]+/[A-Za-z0-9._-]+$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            throw new InvalidOperationException(
                "Адреса каналу зворотного зв’язку не пройшла перевірку.");
        }

        return uri;
    }
}
