using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.App;
using Aion2GameClass = Liserdi.Presence.Aion2.Models.Aion2Class;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class DiscordPresenceAssetsTests
{
    [Theory]
    [InlineData(Aion2GameClass.Gladiator, "class_gladiator", "Гладіатор", "gladiator")]
    [InlineData(Aion2GameClass.Templar, "class_templar", "Темплар", "templar")]
    [InlineData(Aion2GameClass.Ranger, "class_ranger", "Стрілець", "ranger")]
    [InlineData(Aion2GameClass.Assassin, "class_assassin", "Асасин", "assassin")]
    [InlineData(Aion2GameClass.Elementalist, "class_spiritmaster", "Елементаліст", "elementalist")]
    [InlineData(Aion2GameClass.Sorcerer, "class_sorcerer", "Чарівник", "sorcerer")]
    [InlineData(Aion2GameClass.Cleric, "class_cleric", "Клірик", "cleric")]
    [InlineData(Aion2GameClass.Chanter, "class_chanter", "Чародій", "chanter")]
    [InlineData(Aion2GameClass.Brawler, "class_brawler", "Боєць", "brawler")]
    public void UploadedArtAssetIsUsedAsSmallImageForEverySupportedClass(
        Aion2GameClass gameClass,
        string expectedAssetKey,
        string expectedClassName,
        string expectedClassId)
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = Aion2RuntimeSnapshot.Initial with
        {
            Identity = new Aion2CharacterIdentity(
                "TestHero",
                "1314",
                "eu",
                gameClass,
                now)
        };

        var assets = DiscordIpcClient.BuildAssets(snapshot, new PresenceSettings(ShowClassIcon: true));

        Assert.NotNull(assets);
        Assert.Equal(expectedAssetKey, assets["small_image"]);
        Assert.Equal($"Клас: {expectedClassName} · Персонаж: TestHero", assets["small_text"]);
        Assert.False(assets.ContainsKey("large_image"));

        var catalogEntry = Aion2ClassCatalog.Find(expectedClassId);
        Assert.NotNull(catalogEntry);
        Assert.Equal(expectedAssetKey, catalogEntry.DiscordAssetKey);
    }

    [Fact]
    public void BrawlerUsesTheFighterFilenameOnlyForItsLocalPreviewImage()
    {
        var catalogEntry = Aion2ClassCatalog.Find("brawler");

        Assert.NotNull(catalogEntry);
        Assert.Equal("class_brawler", catalogEntry.DiscordAssetKey);
        Assert.EndsWith("class_icon_fighter.png", catalogEntry.AssetUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void ClassArtAssetsAreOmittedWhenClassIconSettingIsDisabled()
    {
        var snapshot = Aion2RuntimeSnapshot.Initial with
        {
            Identity = new Aion2CharacterIdentity(
                "TestHero",
                "1314",
                "eu",
                Aion2GameClass.Gladiator,
                DateTimeOffset.UtcNow)
        };

        var assets = DiscordIpcClient.BuildAssets(snapshot, new PresenceSettings(ShowClassIcon: false));

        Assert.Null(assets);
    }
}
