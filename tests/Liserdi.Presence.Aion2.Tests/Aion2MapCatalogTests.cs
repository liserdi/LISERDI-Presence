using Liserdi.Presence.Aion2.Models;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class Aion2MapCatalogTests
{
    [Theory]
    [InlineData(600002, "Krao Cave")]
    [InlineData(600011, "Urugugu Canyon")]
    [InlineData(600021, "Fire Temple")]
    [InlineData(600031, "Draupnir")]
    [InlineData(600071, "Vakron Sky Island")]
    [InlineData(600091, "Ferocious Horn Den")]
    [InlineData(600053, "Deus Research Base")]
    [InlineData(600063, "Shattered Arkanis")]
    [InlineData(600082, "Abyssal Forge: Ludra")]
    public void KnownMapIdsResolveToReadableNames(int mapId, string expectedName)
    {
        Assert.Equal(expectedName, Aion2MapCatalog.GetName(mapId));
    }

    [Fact]
    public void UnknownMapIdsDoNotProduceTechnicalLabels()
    {
        Assert.Null(Aion2MapCatalog.GetName(987654));
        Assert.Null(Aion2MapCatalog.GetLocationLabelUk(987654, 79));
    }

    [Theory]
    [InlineData(600002, 79, true)]
    [InlineData(600002, 12, true)]
    [InlineData(310001, 30, true)]
    [InlineData(1110, 30, false)]
    [InlineData(1010, 0, false)]
    [InlineData(152001, 37, false)]
    [InlineData(600002, 0, false)]
    [InlineData(600002, null, true)]
    [InlineData(1010, null, false)]
    public void InstanceDetectionUsesContentTypeAndMapFallback(int mapId, int? contentCode, bool expected)
    {
        var parsedContentCode = contentCode is int code ? (byte?)code : null;
        Assert.Equal(expected, Aion2MapCatalog.IsDungeonOrInstance(mapId, parsedContentCode));
    }

    [Fact]
    public void KnownDungeonLabelContainsNameButNotNumericId()
    {
        var label = Aion2MapCatalog.GetLocationLabelUk(600002, 79);
        Assert.Equal("Підземелля · Krao Cave", label);
        Assert.DoesNotContain("600002", label!);
    }

    [Fact]
    public void AltgardRiftIsNotMisclassifiedAsDungeon()
    {
        Assert.Equal("Altgard", Aion2MapCatalog.GetLocationLabelUk(1110, 30));
    }
}
