using Liserdi.Presence.Aion2.Models;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class Aion2MapCatalogTests
{
    [Theory]
    [InlineData(600002, "Krao Cave", "Печера Крао")]
    [InlineData(600011, "Urugugu Canyon", "Каньйон Уругугу")]
    [InlineData(600021, "Fire Temple", "Храм Вогню")]
    [InlineData(600031, "Draupnir", "Драупнір")]
    [InlineData(600071, "Vakron Sky Island", "Небесний острів Вакрона")]
    [InlineData(600091, "Ferocious Horn Den", "Лігво Лютого Рогу")]
    [InlineData(600053, "Deus Research Base", "Дослідницька база Деус")]
    [InlineData(600063, "Shattered Arkanis", "Зруйнований Арканіс")]
    [InlineData(600082, "Abyssal Forge: Ludra", "Плавильня Безодні: Лудра")]
    [InlineData(600041, "Dying Dramata's Nest", "Гніздо Вмираючої Драмати")]
    [InlineData(600121, "Cradle of Nihility", "Колиска Небуття")]
    [InlineData(600131, "Hall of Illusion", "Зала Ілюзій")]
    [InlineData(600141, "Azure Breath Island", "Острів Лазурового Подиху")]
    [InlineData(600151, "Citadel of the Fallen Daeva", "Цитадель Полеглого Даева")]
    [InlineData(620011, "Corroded Decontamination Facility", "Іржавий комплекс знезараження")]
    [InlineData(910041, "Depository of Fates", "Сховище Доль")]
    public void KnownMapIdsKeepEnglishOriginalAndResolveUkrainianName(
        int mapId,
        string expectedEnglishName,
        string expectedUkrainianName)
    {
        Assert.Equal(expectedEnglishName, Aion2MapCatalog.GetName(mapId));
        Assert.Equal(expectedUkrainianName, Aion2MapCatalog.GetNameUk(mapId));
    }

    [Fact]
    public void UnknownMapIdsDoNotProduceTechnicalLabels()
    {
        Assert.Null(Aion2MapCatalog.GetName(987654));
        Assert.Null(Aion2MapCatalog.GetNameUk(987654));
        Assert.Null(Aion2MapCatalog.GetLocationLabelUk(987654, 79));
    }

    [Theory]
    [InlineData(600002, 79, true)]
    [InlineData(620011, 80, true)]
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
    public void KnownDungeonLabelUsesUkrainianNameAndDoesNotShowNumericId()
    {
        var label = Aion2MapCatalog.GetLocationLabelUk(600002, 79);
        Assert.Equal("Підземелля · Печера Крао", label);
        Assert.DoesNotContain("600002", label!);
        Assert.DoesNotContain("Krao Cave", label!);
    }

    [Fact]
    public void CorrodedDecontaminationFacilityUsesItsSanctuaryMapId()
    {
        Assert.Equal("Corroded Decontamination Facility", Aion2MapCatalog.GetName(620011));
        Assert.Equal("Іржавий комплекс знезараження", Aion2MapCatalog.GetNameUk(620011));
        Assert.Equal(
            "Підземелля · Іржавий комплекс знезараження",
            Aion2MapCatalog.GetLocationLabelUk(620011, 80));
    }

    [Fact]
    public void OpenWorldLabelIsAlsoLocalized()
    {
        Assert.Equal("Альтґард", Aion2MapCatalog.GetLocationLabelUk(1110, 30));
        Assert.Equal("Вертерон", Aion2MapCatalog.GetLocationLabelUk(1010, 0));
    }

    [Fact]
    public void AltgardRiftIsNotMisclassifiedAsDungeon()
    {
        Assert.Equal("Альтґард", Aion2MapCatalog.GetLocationLabelUk(1110, 30));
    }
}
