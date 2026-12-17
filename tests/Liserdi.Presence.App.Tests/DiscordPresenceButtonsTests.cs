using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class DiscordPresenceButtonsTests
{
    [Fact]
    public void RichPresenceIncludesDownloadAndCommunityButtonsWithValidDiscordLimits()
    {
        var buttons = DiscordIpcClient.BuildButtons();

        Assert.Equal(2, buttons.Count);

        Assert.Equal("Завантажити LISERDI Presence", buttons[0]["label"]);
        Assert.Equal(
            "https://github.com/liserdi/LISERDI-Presence-Releases/releases/latest",
            buttons[0]["url"]);

        Assert.Equal("Наш Discord", buttons[1]["label"]);
        Assert.Equal("https://discord.gg/JMUQSKepZr", buttons[1]["url"]);

        foreach (var button in buttons)
        {
            Assert.InRange(button["label"].Length, 1, 32);
            Assert.InRange(button["url"].Length, 1, 512);
            Assert.True(Uri.TryCreate(button["url"], UriKind.Absolute, out var url));
            Assert.Equal(Uri.UriSchemeHttps, url!.Scheme);
        }
    }
}
