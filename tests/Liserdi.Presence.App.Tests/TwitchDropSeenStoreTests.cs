using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class TwitchDropSeenStoreTests
{
    [Fact]
    public void SeenCampaignsPersistAcrossStoreInstances()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "seen-campaigns.json");

            var firstStore = new TwitchDropSeenStore(path);
            firstStore.Save(["daevasgiving", "holiday-drops"]);

            var secondStore = new TwitchDropSeenStore(path);
            var loaded = secondStore.Load();

            Assert.Equal(2, loaded.Count);
            Assert.Contains("DAEVASGIVING", loaded);
            Assert.Contains("HOLIDAY-DROPS", loaded);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LoadIgnoresInvalidEntriesAndDeduplicatesCaseInsensitively()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "seen-campaigns.json");
            File.WriteAllText(
                path,
                """["daevasgiving","DAEVASGIVING","invalid campaign","https://example.com",""]""");

            var store = new TwitchDropSeenStore(path);
            var loaded = store.Load();

            Assert.Single(loaded);
            Assert.Contains("daevasgiving", loaded);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "LiserdiPresenceTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
