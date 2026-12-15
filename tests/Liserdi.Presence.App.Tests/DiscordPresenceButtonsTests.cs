using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class DiscordPresenceButtonsTests
{
    [Fact]
    public void RichPresenceIncludesDownloadButtonWithValidDiscordLimits()
    {
        var button = Assert.Single(DiscordIpcClient.BuildButtons());

        Assert.Equal("Завантажити LISERDI Presence", button["label"]);
        Assert.InRange(button["label"].Length, 1, 32);
        Assert.Equal(
            "https://github.com/liserdi/LISERDI-Presence-Releases/releases/latest",
            button["url"]);
        Assert.True(Uri.TryCreate(button["url"], UriKind.Absolute, out var url));
        Assert.Equal(Uri.UriSchemeHttps, url!.Scheme);
        Assert.InRange(button["url"].Length, 1, 512);
    }
}
