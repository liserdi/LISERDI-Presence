using System.Net;
using System.Text;
using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Services;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class Aion2PublicApiClientTests
{
    [Fact]
    public async Task ResolvesExactCharacterAndPreservesFullApiResponses()
    {
        var handler = new FakeHandler();
        using var httpClient = new HttpClient(handler);
        using var api = new Aion2PublicApiClient(httpClient, TimeSpan.Zero);
        var identity = new Aion2CharacterIdentity(
            "LISERDI", "1301", "eu", Aion2Class.Gladiator, DateTimeOffset.UtcNow);

        var result = await api.GetCharacterAsync(identity);

        Assert.Equal("c2FtcGxl=", result.CharacterId);
        Assert.Equal("LISERDI", result.CharacterName);
        Assert.Equal("Gladiator", result.ApiClassName);
        Assert.Equal(12345L, result.CombatPower);
        Assert.Equal(55, result.CharacterLevel.GetValueOrDefault());
        Assert.Equal("Daminu", result.ServerName);
        Assert.Equal("Elyos", result.FactionName);
        Assert.Equal("1701", result.EquipmentData?.GetProperty("equipmentList")[0].GetProperty("itemId").GetString());
        Assert.Equal(3, handler.Requests.Count);
        Assert.Contains("region=eu", handler.Requests[0].Query);
        Assert.Contains("characterId=c2FtcGxl%3D", handler.Requests[1].Query);
        Assert.Contains("serverId=1301", handler.Requests[2].Query);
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

        Assert.Equal(first.CharacterId, second.CharacterId);
        Assert.Equal(3, handler.Requests.Count);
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
                    """{"profile":{"characterName":"LISERDI","characterLevel":55,"className":"Gladiator","serverName":"Daminu","raceName":"Elyos","combatPower":12345},"stat":{"statList":[{"name":"Attack","value":400}]},"title":{"list":[]},"ranking":{"list":[]},"daevanion":{"boardList":[{"id":1,"name":"Nezekan"}]}}""",
                "/api/character/equipment" =>
                    """{"equipment":{"equipmentList":[{"itemId":"1701","name":"Sample weapon"}]},"petwing":{"wing":{"name":"Sample wings"}},"skill":{"skillList":[{"skillLevel":10}]}}""",
                _ => throw new InvalidOperationException($"Unexpected API path: {uri.AbsolutePath}")
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
