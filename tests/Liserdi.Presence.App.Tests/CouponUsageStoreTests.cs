using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class CouponUsageStoreTests
{
    [Fact]
    public void UsedCodesPersistAcrossStoreInstances()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "used-codes.json");

            var firstStore = new CouponUsageStore(path);
            firstStore.Save(["SEASON2CELEBRATION", "THANKSFROMAION2"]);

            var secondStore = new CouponUsageStore(path);
            var loaded = secondStore.Load();

            Assert.Equal(2, loaded.Count);
            Assert.Contains("SEASON2CELEBRATION", loaded);
            Assert.Contains("THANKSFROMAION2", loaded);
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
            var path = Path.Combine(directory, "used-codes.json");
            File.WriteAllText(
                path,
                """["VALID-CODE","valid-code","invalid code","https://example.com",""]""");

            var store = new CouponUsageStore(path);
            var loaded = store.Load();

            Assert.Single(loaded);
            Assert.Contains("VALID-CODE", loaded);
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
