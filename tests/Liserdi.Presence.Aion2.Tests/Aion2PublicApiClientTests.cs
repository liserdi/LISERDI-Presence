using System.Net;
using System.Text;
using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Services;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class Aion2PublicApiClientTests
{
    [Fact]
    public async Task ResolvesExactCharacterAndKeepsOnlyPresenceFields()
    {
        var handler = new FakeHandler();
        using var httpClient = new HttpClient(handler);
        using var api = new Aion2PublicApiClient(httpClient, TimeSpan.Zero);
        var identity = new Aion2CharacterIdentity(
            "LISERDI", "1301", "eu", Aion2Class.Gladiator, DateTimeOffset.UtcNow);

        var result = await api.GetCharacterAsync(identity);

        Assert.Equal(12345L, result.CombatPower);
        Assert.Equal("Daminu", result.ServerName);
        Assert.Equal("Elyos", result.FactionName);
        Assert.Equal("AETERNUM", result.LegionName);
        Assert.Equal(88, result.CharacterLevel);
        Assert.Equal(1450, result.ItemLevel);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("region=eu", handler.Requests[0].Query);
        Assert.Contains("characterId=c2FtcGxl%3D", handler.Requests[1].Query);
        Assert.Contains("serverId=1301", handler.Requests[1].Query);
    }

    [Fact]
    public async Task UsesCachedCharacterDataForRepeatedReads()
    {
        var handler = new FakeHandler();
        using var httpClient = new HttpClient(handler);
        using var api = new Aion2PublicApiClient(httpClient, TimeSpan.Zero);
        var identity = new Aion2CharacterIdentity(
            "LISERDI", "1301", "eu", Aion2Class.Gladiator, DateTimeOffset.UtcNow);

        var first = await api.GetCharacterAsync(identity);
        var second = await api.GetCharacterAsync(identity);

        Assert.Equal(first, second);
        Assert.Equal(2, handler.Requests.Count);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var uri = request.RequestUri ?? throw new InvalidOperationException("Missing request URI.");
            Requests.Add(uri);

            var json = uri.AbsolutePath switch
            {
                "/aion2global/search/v2/character" =>
                    """{"list":[{"characterId":"c2FtcGxl%3D","name":"<strong>LISERDI</strong>","serverId":"1301"}]}""",
                "/api/character/info" =>
                    """{"profile":{"serverName":"Daminu","raceName":"Elyos","regionName":"AETERNUM","combatPower":12345,"characterLevel":88},"stat":{"statList":[{"name":"Item Level","value":1450,"type":"ItemLevel"}]}}""",
                _ => throw new InvalidOperationException($"Unexpected API path: {uri.AbsolutePath}")
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
