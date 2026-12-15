using System.Net.Http;
using System.Net;
using System.Text.Json;
using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class FeedbackSubmissionServiceTests
{
    private const string TestEndpoint =
        "https://discord.com/api/webhooks/123456789/abcdefghijklmnopqrstuvwxyz0123456789";

    [Fact]
    public async Task SendAsync_SendsAnonymousFeedbackAndDisablesMentions()
    {
        var handler = new CapturingHandler();
        using var client = new HttpClient(handler);
        var service = new FeedbackSubmissionService(client, () => TestEndpoint);

        await service.SendAsync(
            FeedbackCategory.Bug,
            "Після оновлення вкладка не відкривається. @everyone",
            "0.4.158",
            CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.NotNull(handler.Body);

        using var document = JsonDocument.Parse(handler.Body!);
        var root = document.RootElement;
        Assert.Equal("LISERDI Presence", root.GetProperty("username").GetString());
        Assert.Equal(0, root.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength());

        var embed = root.GetProperty("embeds")[0];
        Assert.Contains("@everyone", embed.GetProperty("description").GetString());
        var fields = embed.GetProperty("fields").EnumerateArray().ToArray();
        Assert.Contains(fields, field =>
            field.GetProperty("name").GetString() == "Категорія"
            && field.GetProperty("value").GetString() == "Помилка");
        Assert.Contains(fields, field =>
            field.GetProperty("name").GetString() == "Версія"
            && field.GetProperty("value").GetString() == "v0.4.158");
    }

    [Fact]
    public async Task SendAsync_RejectsNonDiscordEndpointBeforeSending()
    {
        var handler = new CapturingHandler();
        using var client = new HttpClient(handler);
        var service = new FeedbackSubmissionService(
            client,
            () => "https://example.com/api/webhooks/123456789/abcdefghijklmnopqrstuvwxyz");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendAsync(
                FeedbackCategory.Other,
                "Тест",
                "0.4.158",
                CancellationToken.None));

        Assert.Null(handler.Method);
    }

    [Fact]
    public async Task SendAsync_RejectsBlankMessage()
    {
        var handler = new CapturingHandler();
        using var client = new HttpClient(handler);
        var service = new FeedbackSubmissionService(client, () => TestEndpoint);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendAsync(
                FeedbackCategory.Suggestion,
                "   ",
                "0.4.158",
                CancellationToken.None));

        Assert.Null(handler.Method);
    }

    [Fact]
    public async Task SendAsync_RejectsMessageLongerThanDiscordFormLimit()
    {
        var handler = new CapturingHandler();
        using var client = new HttpClient(handler);
        var service = new FeedbackSubmissionService(client, () => TestEndpoint);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendAsync(
                FeedbackCategory.Other,
                new string('x', FeedbackSubmissionService.MaximumMessageLength + 1),
                "0.4.158",
                CancellationToken.None));

        Assert.Null(handler.Method);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
