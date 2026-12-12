using Liserdi.Presence.Aion2.Models;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class Aion2MapCatalogTests
{
    [Theory]
    [InlineData(20, "Chaotic Lower Reshanta", "Нижня хаотична Решанта")]
    [InlineData(22, "Chaotic Middle Reshanta", "Середня хаотична Решанта")]
    [InlineData(23, "Chaotic Outer Reshanta", "Зовнішня хаотична Решанта")]
    [InlineData(1011, "Eltnen", "Ельтнен")]
    [InlineData(100001, "Poeta", "Поета")]
    [InlineData(100002, "Poeta", "Поета")]
    [InlineData(101012, "Astin's Secret Storage", "Таємне сховище Астіна")]
    [InlineData(101020, "Blessing Room", "Зала благословення")]
    [InlineData(101039, "Aullaeu Village", "Селище Ауллеу")]
    [InlineData(110005, "Azrakar Brigade Prison Compound", "Тюремний комплекс бригади Азракара")]
    [InlineData(111004, "Amunta's Hideout", "Схованка Амунти")]
    [InlineData(111026, "Canyon Dispatch Area", "Пункт відправлення каньйону")]
    [InlineData(142019, "Barahta Extermination Unit Outpost", "Форпост загону знищення Барахти")]
    [InlineData(142020, "Amurahta Surveillance Base", "Спостережна база Амурахти")]
    [InlineData(142021, "Andsha Forward Base", "Передова база Андши")]
    [InlineData(142101, "Ashen Campsite", "Попелястий табір")]
    [InlineData(151006, "Cold-Hearted Kandak's Recon Site", "Розвідувальний пункт холоднокровного Кандака")]
    [InlineData(153005, "Canyon Thieves Den", "Лігво каньйонних злодіїв")]
    [InlineData(154001, "Cohta Outpost", "Форпост Кохти")]
    [InlineData(210027, "Chloris's Abyss", "Безодня Хлоріс")]
    [InlineData(310003, "Cursed Hideout", "Проклята схованка")]
    [InlineData(310005, "Cave of the Defeated", "Печера переможених")]
    [InlineData(310008, "Dehinon's Hideout", "Схованка Дехінона")]
    [InlineData(310010, "Cave of the Desperate", "Печера відчайдушних")]
    [InlineData(310012, "Distorted Cave", "Спотворена печера")]
    [InlineData(310013, "Corrupted Spiritmaster's Residence", "Оселя зіпсованого заклинача духів")]
    [InlineData(310018, "Abandoned Odylium Cave", "Покинута печера одиліуму")]
    [InlineData(310023, "Canyon Library", "Бібліотека каньйону")]
    [InlineData(310024, "Chilly Hideout", "Холодна схованка")]
    [InlineData(310025, "Cave Storage", "Печерне сховище")]
    [InlineData(310027, "Akilo Thieves Den", "Лігво злодіїв Акіло")]
    [InlineData(310028, "Deadly Poison Den", "Лігво смертельної отрути")]
    [InlineData(310032, "Broken Hall of Knowledge", "Зруйнована зала знань")]
    [InlineData(310033, "Deep Underground Cave", "Глибока підземна печера")]
    [InlineData(310042, "Deep and Dark Pit", "Глибока темна яма")]
    [InlineData(310045, "Anguish Hideout", "Схованка страждань")]
    [InlineData(310046, "Aullaeu Oratory", "Молитовня Ауллеу")]
    [InlineData(310049, "Dratona Outpost", "Форпост Дратони")]
    [InlineData(310050, "Balaur Scouts Campsite", "Табір розвідників балаурів")]
    [InlineData(310053, "Balaur Scouts Outpost", "Форпост розвідників балаурів")]
    [InlineData(310058, "Bibliophile's Grave", "Могила бібліофіла")]
    [InlineData(310060, "Collapsed Fortress Basement", "Підвал зруйнованої фортеці")]
    [InlineData(310077, "Barrier Tower Fortress Vault", "Сховище фортеці Вежі бар’єра")]
    [InlineData(320004, "Dratona Cave", "Печера Дратони")]
    [InlineData(320006, "Dusk Pit", "Сутінкова яма")]
    [InlineData(320012, "Abandoned Archon Jail", "Покинута в’язниця архонтів")]
    [InlineData(320015, "Bloodsoaked Confessional", "Закривавлена сповідальня")]
    [InlineData(320018, "Blue Dragon's Trap", "Пастка синього дракона")]
    [InlineData(320027, "Drana Depository", "Сховище драни")]
    [InlineData(320029, "Closed Hideout", "Закрита схованка")]
    [InlineData(320030, "All-Curing Cave", "Печера всезцілення")]
    [InlineData(320033, "Destroyed Scriptorium", "Зруйнований скрипторій")]
    [InlineData(320034, "Dark Root Cave", "Печера темного кореня")]
    [InlineData(320042, "Dratona Assembly Area", "Місце збору Дратони")]
    [InlineData(320048, "Empty Cave", "Порожня печера")]
    [InlineData(320051, "Den of Exiles", "Лігво вигнанців")]
    [InlineData(320054, "Destruction Archons Armory", "Арсенал архонтів руйнування")]
    [InlineData(320055, "Ascetic's Cave", "Печера аскета")]
    [InlineData(320064, "Blades Secret Repository", "Таємне сховище Клинків")]
    [InlineData(320069, "Cave of the Stranded", "Печера покинутих")]
    [InlineData(320070, "Cave of the Exiled Ones", "Печера вигнанців")]
    [InlineData(320071, "Blades Base", "База Клинків")]
    [InlineData(320074, "Camouflaged Fate Archon Base", "Замаскована база архонтів Долі")]
    [InlineData(620021, "Chalice of Muspel (Item Level 4500)", "Чаша Муспеля (спорядження 4500)")]
    [InlineData(620022, "Chalice of Muspel (Item Level 4300)", "Чаша Муспеля (спорядження 4300)")]
    [InlineData(800015, "Aullaeu Funeral Island", "Поховальний острів Ауллеу")]
    [InlineData(800021, "Contaminated Slime Purification Experiment Site", "Місце експерименту з очищення зараженого слизу")]
    [InlineData(800022, "Cedric's Tombstone", "Надгробок Седрика")]
    [InlineData(820040, "Chloris's Dwelling", "Оселя Хлоріс")]
    [InlineData(850000, "Calderon Canyon", "Каньйон Кальдерона")]
    [InlineData(850006, "Crash Site Cave", "Печера місця падіння")]
    [InlineData(850010, "Black Claw Storage", "Сховище Чорного Кігтя")]
    [InlineData(870021, "Burned Village", "Спалене селище")]
    [InlineData(870032, "Cave of Past Fragments", "Печера уламків минулого")]
    [InlineData(910061, "Chamber of the Dead (Easy)", "Палата мертвих (легкий)")]
    [InlineData(910062, "Chamber of the Dead (Normal)", "Палата мертвих (звичайний)")]
    [InlineData(910063, "Chamber of the Dead (Hard)", "Палата мертвих (складний)")]
    [InlineData(910064, "Chamber of the Dead (Challenge)", "Палата мертвих (випробування)")]
    [InlineData(910065, "Chamber of the Dead (Insane)", "Палата мертвих (божевільний)")]
    [InlineData(910066, "Chamber of the Dead (Hell)", "Палата мертвих (пекельний)")]
    [InlineData(910067, "Chamber of the Dead (Doom)", "Палата мертвих (погибель)")]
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
    [InlineData(910041, "Depository of Fates (Easy)", "Сховище доль (легкий)")]
    [InlineData(910042, "Depository of Fates (Normal)", "Сховище доль (звичайний)")]
    [InlineData(910043, "Depository of Fates (Hard)", "Сховище доль (складний)")]
    [InlineData(910044, "Depository of Fates (Challenge)", "Сховище доль (випробування)")]
    [InlineData(910045, "Depository of Fates (Insane)", "Сховище доль (божевільний)")]
    [InlineData(910046, "Depository of Fates (Hell)", "Сховище доль (пекельний)")]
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
    [InlineData(100001, null, true)]
    [InlineData(101012, null, true)]
    [InlineData(110005, null, true)]
    [InlineData(111004, null, true)]
    [InlineData(142020, null, true)]
    [InlineData(151006, null, true)]
    [InlineData(320012, null, true)]
    [InlineData(320074, null, true)]
    [InlineData(20, null, false)]
    [InlineData(1011, null, false)]
    [InlineData(152001, null, false)]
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
        Assert.Equal("Ельтнен", Aion2MapCatalog.GetLocationLabelUk(1011, 0));
        Assert.Equal("Нижня хаотична Решанта", Aion2MapCatalog.GetLocationLabelUk(20, 0));
    }

    [Fact]
    public void AltgardRiftIsNotMisclassifiedAsDungeon()
    {
        Assert.Equal("Альтґард", Aion2MapCatalog.GetLocationLabelUk(1110, 30));
    }
}
