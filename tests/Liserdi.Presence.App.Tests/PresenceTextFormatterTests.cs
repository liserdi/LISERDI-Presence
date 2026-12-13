using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.App;
using Aion2CharacterClass = Liserdi.Presence.Aion2.Models.Aion2Class;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class PresenceTextFormatterTests
{
    [Fact]
    public void DetailsLineKeepsCharacterIdentityAndLevelWithoutCombatStats()
    {
        var snapshot = CreateSnapshot();
        var settings = new PresenceSettings(
            ShowCharacterName: true,
            ShowServer: true,
            ShowLocation: true,
            ShowCombatPower: true,
            ShowItemLevel: true,
            ShowFaction: true,
            ShowCharacterLevel: true,
            ShowRegion: true);

        var details = PresenceTextFormatter.BuildDetailsText(snapshot, settings);

        Assert.StartsWith("Obsidya · Чарівник · Печера Крао", details);
        Assert.DoesNotContain("Рів.", details);
        Assert.DoesNotContain("CP ", details);
        Assert.DoesNotContain("GS ", details);
        Assert.DoesNotContain("БС", details);
        Assert.DoesNotContain("IL", details);
        Assert.Contains("Сервер Daminu", details);
    }

    [Fact]
    public void DetailsAndTooltipShowLegionOnlyWhenRequestedAndAvailable()
    {
        var snapshot = CreateSnapshot() with
        {
            ApiData = CreateSnapshot().ApiData! with { LegionName = "AETERNUM" }
        };

        var enabled = new PresenceSettings(ShowLegion: true);
        Assert.Contains("Легіон AETERNUM", PresenceTextFormatter.BuildDetailsText(snapshot, enabled));
        Assert.Contains("Легіон: AETERNUM", PresenceTextFormatter.BuildTooltipText(snapshot, enabled));

        var disabled = new PresenceSettings(ShowLegion: false);
        Assert.DoesNotContain("AETERNUM", PresenceTextFormatter.BuildDetailsText(snapshot, disabled));
        Assert.DoesNotContain("AETERNUM", PresenceTextFormatter.BuildTooltipText(snapshot, disabled));
    }

    [Fact]
    public void StateLinePutsLocationCombatStatsAndPartyAfterCurrentAction()
    {
        var snapshot = CreateSnapshot();
        var settings = new PresenceSettings(
            ShowCharacterName: true,
            ShowLocation: true,
            ShowPartySize: true,
            ShowCombatPower: true,
            ShowItemLevel: true);

        var state = PresenceTextFormatter.BuildStateText(snapshot, settings);

        Assert.Equal("Крафтить · CP 134К · GS 134.6К · Група 4/5", state);
    }

    [Fact]
    public void StateLineKeepsActionWhenLocationIsUnknown()
    {
        var snapshot = CreateSnapshot() with { CurrentMapId = 987654 };
        var settings = new PresenceSettings(ShowLocation: true);

        Assert.Equal("Крафтить", PresenceTextFormatter.BuildStateText(snapshot, settings));
    }

    [Fact]
    public void DetailsLineShowsLocationWhenThereIsNoTransientAction()
    {
        var snapshot = CreateSnapshot() with { PlayerActivity = null };
        var settings = new PresenceSettings(ShowLocation: true);

        Assert.Equal("Чарівник · Печера Крао", PresenceTextFormatter.BuildDetailsText(snapshot, settings));
        Assert.Equal(string.Empty, PresenceTextFormatter.BuildStateText(snapshot, settings));
    }

    [Fact]
    public void DetailsAndStateRespectDiscordTextLengthLimit()
    {
        var snapshot = CreateSnapshot() with
        {
            Identity = new Aion2CharacterIdentity(
                new string('N', 80),
                "1314",
                "eu",
                Aion2CharacterClass.Sorcerer,
                DateTimeOffset.UtcNow),
            ApiData = new Aion2ApiCharacterData(
                DateTimeOffset.UtcNow,
                new string('S', 80),
                "Elyos",
                999999,
                99,
                9999)
        };
        var settings = new PresenceSettings(
            ShowCharacterName: true,
            ShowServer: true,
            ShowLocation: true,
            ShowCombatPower: true,
            ShowCharacterLevel: true,
            ShowRegion: true,
            ShowFaction: true,
            ShowItemLevel: true);

        Assert.InRange(PresenceTextFormatter.BuildDetailsText(snapshot, settings).Length, 1, 128);
        Assert.InRange(PresenceTextFormatter.BuildStateText(snapshot, settings).Length, 1, 128);
    }

    [Theory]
    [InlineData(2149, "2.1К")]
    [InlineData(2150, "2.2К")]
    [InlineData(2500, "2.5К")]
    [InlineData(3200, "3.2К")]
    [InlineData(1600, "1.6К")]
    public void GearScoreKeepsOneDecimalPlace(int gearScore, string expected)
    {
        var snapshot = CreateSnapshot() with
        {
            ApiData = CreateSnapshot().ApiData! with { ItemLevel = gearScore }
        };
        var settings = new PresenceSettings(ShowItemLevel: true);

        var state = PresenceTextFormatter.BuildStateText(snapshot, settings);

        Assert.Equal($"Крафтить · GS {expected}", state);
    }

    [Fact]
    public void SessionCombatPowerOverridesPublicProfileFallback()
    {
        var snapshot = CreateSnapshot() with { CombatPower = 78_310 };
        var settings = new PresenceSettings(ShowCombatPower: true);

        Assert.Equal(78_310, snapshot.EffectiveCombatPower);
        Assert.Equal("Крафтить · CP 78К", PresenceTextFormatter.BuildStateText(snapshot, settings));
    }

    [Fact]
    public void SessionItemLevelOverridesPublicProfileFallback()
    {
        var snapshot = CreateSnapshot() with
        {
            ItemLevel = 1_597,
            ApiData = CreateSnapshot().ApiData! with { ItemLevel = 1_450 }
        };
        var settings = new PresenceSettings(ShowItemLevel: true);

        Assert.Equal(1_597, snapshot.EffectiveItemLevel);
        Assert.Equal("Крафтить · GS 1.6К", PresenceTextFormatter.BuildStateText(snapshot, settings));
    }

    [Fact]
    public void SwitchingCharacterKeepsCurrentMapButClearsCharacterSpecificData()
    {
        var now = DateTimeOffset.UtcNow;
        var next = CreateSnapshot() with
        {
            SessionDataUpdatedAtUtc = now,
            ItemLevel = 134590
        };
        next = next.WithNewCharacter(new Aion2CharacterIdentity(
            "SecondTwin", "1314", "eu", Aion2CharacterClass.Sorcerer, now));

        Assert.Equal("SecondTwin", next.Identity?.CharacterName);
        Assert.Equal(600002, next.CurrentMapId);
        Assert.Equal((byte)79, next.CurrentMapContentCode);
        Assert.Null(next.ApiData);
        Assert.Null(next.PartySize);
        Assert.Null(next.PartyCapacity);
        Assert.Null(next.SessionDataUpdatedAtUtc);
        Assert.Null(next.ItemLevel);
        Assert.Null(next.PlayerActivity);
    }

    private static Aion2RuntimeSnapshot CreateSnapshot()
    {
        var now = DateTimeOffset.UtcNow;
        return Aion2RuntimeSnapshot.Initial with
        {
            Identity = new Aion2CharacterIdentity(
                "Obsidya",
                "1314",
                "eu",
                Aion2CharacterClass.Sorcerer,
                now),
            ApiData = new Aion2ApiCharacterData(
                now,
                "Daminu",
                "Elyos",
                134590,
                45,
                134590),
            CurrentMapId = 600002,
            CurrentMapContentCode = 79,
            PartySize = 4,
            PartyCapacity = 5,
            PlayerActivity = new Aion2PlayerActivity(
                Aion2PlayerActivityKind.Crafting,
                now.AddMinutes(1))
        };
    }
}
