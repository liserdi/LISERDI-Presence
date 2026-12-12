namespace Liserdi.Presence.Aion2.Models;

/// <summary>
/// Hand-maintained Global AION 2 map catalogue.
/// English client names are retained for reference; Ukrainian labels are authored for LISERDI Presence.
/// Unknown IDs deliberately return no display label instead of leaking raw numbers.
/// </summary>
public static class Aion2MapCatalog
{
    private static readonly IReadOnlyDictionary<int, (string English, string Ukrainian)> Names =
        new Dictionary<int, (string English, string Ukrainian)>
        {
            [20] = ("Chaotic Lower Reshanta", "Нижня хаотична Решанта"),
            [22] = ("Chaotic Middle Reshanta", "Середня хаотична Решанта"),
            [23] = ("Chaotic Outer Reshanta", "Зовнішня хаотична Решанта"),
            [1010] = ("Verteron", "Вертерон"),
            [1011] = ("Eltnen", "Ельтнен"),
            [1110] = ("Altgard", "Альтґард"),

            [100001] = ("Poeta", "Поета"),
            [100002] = ("Poeta", "Поета"),
            [101012] = ("Astin's Secret Storage", "Таємне сховище Астіна"),
            [101020] = ("Blessing Room", "Зала благословення"),
            [101039] = ("Aullaeu Village", "Селище Ауллеу"),
            [110005] = ("Azrakar Brigade Prison Compound", "Тюремний комплекс бригади Азракара"),
            [111004] = ("Amunta's Hideout", "Схованка Амунти"),
            [111026] = ("Canyon Dispatch Area", "Пункт відправлення каньйону"),
            [142019] = ("Barahta Extermination Unit Outpost", "Форпост загону знищення Барахти"),
            [142020] = ("Amurahta Surveillance Base", "Спостережна база Амурахти"),
            [142021] = ("Andsha Forward Base", "Передова база Андши"),
            [142101] = ("Ashen Campsite", "Попелястий табір"),
            [151006] = ("Cold-Hearted Kandak's Recon Site", "Розвідувальний пункт холоднокровного Кандака"),
            [153005] = ("Canyon Thieves Den", "Лігво каньйонних злодіїв"),
            [154001] = ("Cohta Outpost", "Форпост Кохти"),

            [210027] = ("Chloris's Abyss", "Безодня Хлоріс"),
            [310003] = ("Cursed Hideout", "Проклята схованка"),
            [310005] = ("Cave of the Defeated", "Печера переможених"),
            [310008] = ("Dehinon's Hideout", "Схованка Дехінона"),
            [310010] = ("Cave of the Desperate", "Печера відчайдушних"),
            [310012] = ("Distorted Cave", "Спотворена печера"),
            [310013] = ("Corrupted Spiritmaster's Residence", "Оселя зіпсованого заклинача духів"),
            [310018] = ("Abandoned Odylium Cave", "Покинута печера одиліуму"),
            [310023] = ("Canyon Library", "Бібліотека каньйону"),
            [310024] = ("Chilly Hideout", "Холодна схованка"),
            [310025] = ("Cave Storage", "Печерне сховище"),
            [310027] = ("Akilo Thieves Den", "Лігво злодіїв Акіло"),
            [310028] = ("Deadly Poison Den", "Лігво смертельної отрути"),
            [310032] = ("Broken Hall of Knowledge", "Зруйнована зала знань"),
            [310033] = ("Deep Underground Cave", "Глибока підземна печера"),
            [310042] = ("Deep and Dark Pit", "Глибока темна яма"),
            [310045] = ("Anguish Hideout", "Схованка страждань"),
            [310046] = ("Aullaeu Oratory", "Молитовня Ауллеу"),
            [310049] = ("Dratona Outpost", "Форпост Дратони"),
            [310050] = ("Balaur Scouts Campsite", "Табір розвідників балаурів"),
            [310053] = ("Balaur Scouts Outpost", "Форпост розвідників балаурів"),
            [310058] = ("Bibliophile's Grave", "Могила бібліофіла"),
            [310060] = ("Collapsed Fortress Basement", "Підвал зруйнованої фортеці"),
            [310077] = ("Barrier Tower Fortress Vault", "Сховище фортеці Вежі бар’єра"),
            [320004] = ("Dratona Cave", "Печера Дратони"),
            [320006] = ("Dusk Pit", "Сутінкова яма"),
            [320012] = ("Abandoned Archon Jail", "Покинута в’язниця архонтів"),
            [320015] = ("Bloodsoaked Confessional", "Закривавлена сповідальня"),
            [320018] = ("Blue Dragon's Trap", "Пастка синього дракона"),
            [320027] = ("Drana Depository", "Сховище драни"),
            [320029] = ("Closed Hideout", "Закрита схованка"),
            [320030] = ("All-Curing Cave", "Печера всезцілення"),
            [320033] = ("Destroyed Scriptorium", "Зруйнований скрипторій"),
            [320034] = ("Dark Root Cave", "Печера темного кореня"),
            [320042] = ("Dratona Assembly Area", "Місце збору Дратони"),
            [320048] = ("Empty Cave", "Порожня печера"),
            [320051] = ("Den of Exiles", "Лігво вигнанців"),
            [320054] = ("Destruction Archons Armory", "Арсенал архонтів руйнування"),
            [320055] = ("Ascetic's Cave", "Печера аскета"),
            [320064] = ("Blades Secret Repository", "Таємне сховище Клинків"),
            [320069] = ("Cave of the Stranded", "Печера покинутих"),
            [320070] = ("Cave of the Exiled Ones", "Печера вигнанців"),
            [320071] = ("Blades Base", "База Клинків"),
            [320074] = ("Camouflaged Fate Archon Base", "Замаскована база архонтів Долі"),

            [600001] = ("Krao Cave", "Печера Крао"),
            [600002] = ("Krao Cave", "Печера Крао"),
            [600004] = ("Krao Cave", "Печера Крао"),

            [600011] = ("Urugugu Canyon", "Каньйон Уругугу"),
            [600012] = ("Urugugu Canyon", "Каньйон Уругугу"),
            [600013] = ("Urugugu Canyon", "Каньйон Уругугу"),

            [600021] = ("Fire Temple", "Храм Вогню"),
            [600022] = ("Fire Temple", "Храм Вогню"),
            [600023] = ("Fire Temple", "Храм Вогню"),

            [600031] = ("Draupnir", "Драупнір"),
            [600032] = ("Draupnir", "Драупнір"),
            [600033] = ("Draupnir", "Драупнір"),

            [600041] = ("Dying Dramata's Nest", "Гніздо Вмираючої Драмати"),
            [600042] = ("Dying Dramata's Nest", "Гніздо Вмираючої Драмати"),
            [610044] = ("Dying Dramata's Nest", "Гніздо Вмираючої Драмати"),

            [600051] = ("Deus Research Base", "Дослідницька база Деус"),
            [600052] = ("Deus Research Base", "Дослідницька база Деус"),
            [600053] = ("Deus Research Base", "Дослідницька база Деус"),
            [600055] = ("Deus Research Base", "Дослідницька база Деус"),
            [600058] = ("Deus Research Base", "Дослідницька база Деус"),
            [610052] = ("Deus Research Base", "Дослідницька база Деус"),

            [600063] = ("Shattered Arkanis", "Зруйнований Арканіс"),
            [600065] = ("Shattered Arkanis", "Зруйнований Арканіс"),
            [600068] = ("Shattered Arkanis", "Зруйнований Арканіс"),
            [610062] = ("Shattered Arkanis", "Зруйнований Арканіс"),

            [600071] = ("Vakron Sky Island", "Небесний острів Вакрона"),
            [600072] = ("Vakron Sky Island", "Небесний острів Вакрона"),
            [600073] = ("Vakron Sky Island", "Небесний острів Вакрона"),

            [600082] = ("Abyssal Forge: Ludra", "Плавильня Безодні: Лудра"),

            [600091] = ("Ferocious Horn Den", "Лігво Лютого Рогу"),
            [600092] = ("Ferocious Horn Den", "Лігво Лютого Рогу"),
            [600093] = ("Ferocious Horn Den", "Лігво Лютого Рогу"),

            [600121] = ("Cradle of Nihility", "Колиска Небуття"),
            [600122] = ("Cradle of Nihility", "Колиска Небуття"),
            [600123] = ("Cradle of Nihility", "Колиска Небуття"),

            [600131] = ("Hall of Illusion", "Зала Ілюзій"),
            [600132] = ("Hall of Illusion", "Зала Ілюзій"),
            [600133] = ("Hall of Illusion", "Зала Ілюзій"),

            [600141] = ("Azure Breath Island", "Острів Лазурового Подиху"),
            [600142] = ("Azure Breath Island", "Острів Лазурового Подиху"),
            [600143] = ("Azure Breath Island", "Острів Лазурового Подиху"),

            [600151] = ("Citadel of the Fallen Daeva", "Цитадель Полеглого Даева"),
            [600152] = ("Citadel of the Fallen Daeva", "Цитадель Полеглого Даева"),
            [600153] = ("Citadel of the Fallen Daeva", "Цитадель Полеглого Даева"),

            [620011] = ("Corroded Decontamination Facility", "Іржавий комплекс знезараження"),
            [620021] = ("Chalice of Muspel (Item Level 4500)", "Чаша Муспеля (спорядження 4500)"),
            [620022] = ("Chalice of Muspel (Item Level 4300)", "Чаша Муспеля (спорядження 4300)"),

            [800015] = ("Aullaeu Funeral Island", "Поховальний острів Ауллеу"),
            [800021] = ("Contaminated Slime Purification Experiment Site", "Місце експерименту з очищення зараженого слизу"),
            [800022] = ("Cedric's Tombstone", "Надгробок Седрика"),
            [820040] = ("Chloris's Dwelling", "Оселя Хлоріс"),
            [850000] = ("Calderon Canyon", "Каньйон Кальдерона"),
            [850006] = ("Crash Site Cave", "Печера місця падіння"),
            [850010] = ("Black Claw Storage", "Сховище Чорного Кігтя"),
            [870021] = ("Burned Village", "Спалене селище"),
            [870032] = ("Cave of Past Fragments", "Печера уламків минулого"),

            [910041] = ("Depository of Fates (Easy)", "Сховище доль (легкий)"),
            [910042] = ("Depository of Fates (Normal)", "Сховище доль (звичайний)"),
            [910043] = ("Depository of Fates (Hard)", "Сховище доль (складний)"),
            [910044] = ("Depository of Fates (Challenge)", "Сховище доль (випробування)"),
            [910045] = ("Depository of Fates (Insane)", "Сховище доль (божевільний)"),
            [910046] = ("Depository of Fates (Hell)", "Сховище доль (пекельний)"),
            [910061] = ("Chamber of the Dead (Easy)", "Палата мертвих (легкий)"),
            [910062] = ("Chamber of the Dead (Normal)", "Палата мертвих (звичайний)"),
            [910063] = ("Chamber of the Dead (Hard)", "Палата мертвих (складний)"),
            [910064] = ("Chamber of the Dead (Challenge)", "Палата мертвих (випробування)"),
            [910065] = ("Chamber of the Dead (Insane)", "Палата мертвих (божевільний)"),
            [910066] = ("Chamber of the Dead (Hell)", "Палата мертвих (пекельний)"),
            [910067] = ("Chamber of the Dead (Doom)", "Палата мертвих (погибель)"),
        };

    public static string? GetName(int mapId) =>
        Names.TryGetValue(mapId, out var name) ? name.English : null;

    public static string? GetNameUk(int mapId) =>
        Names.TryGetValue(mapId, out var name) ? name.Ukrainian : null;

    public static string? GetLocationLabelUk(int? mapId, byte? contentCode)
    {
        if (mapId is not int id || GetNameUk(id) is not { } name)
        {
            return null;
        }

        return IsDungeonOrInstance(id, contentCode)
            ? $"Підземелля · {name}"
            : name;
    }

    public static bool IsKnownContentCode(byte contentCode) =>
        contentCode is 0 or 12 or 30 or 37 or 38 or 40 or 65 or 72 or 79 or 80;

    public static bool IsDungeonOrInstance(int? mapId, byte? contentCode)
    {
        if (contentCode is byte code)
        {
            return code switch
            {
                0 => false,
                12 or 72 or 79 or 80 => true,
                30 => mapId != 1110,
                // Content codes 37, 38, 40 and 65 describe strongholds, not dungeons.
                37 or 38 or 40 or 65 => false,
                _ => IsInstanceMapId(mapId)
            };
        }

        return IsInstanceMapId(mapId);
    }

    private static readonly HashSet<int> AdditionalDungeonMapIds =
    [
        100_001,
        100_002,
        101_012,
        101_020,
        101_039,
        110_005,
        111_004,
        111_026,
        142_019,
        142_020,
        142_021,
        142_101,
        151_006,
        153_005,
        154_001
    ];

    private static bool IsInstanceMapId(int? mapId)
    {
        if (mapId is not int id)
        {
            return false;
        }

        return AdditionalDungeonMapIds.Contains(id)
            || (id is >= 200_000 and < 220_000
                or 400_001
                or >= 310_000 and < 310_100
                or >= 320_000 and < 320_100
                or >= 600_000 and < 700_000
                or >= 800_000 and < 1_000_000);
    }
}
