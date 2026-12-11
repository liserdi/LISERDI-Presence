using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Navigation;
using System.Windows.Threading;
using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Services;
using Liserdi.Presence.Core.Models;
using Liserdi.Presence.Core.Services;

namespace Liserdi.Presence.App;

public partial class MainWindow : Window
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly Aion2RuntimeService _runtime = new();
    private readonly IGameProcessDetector _gameDetector = new ProcessGameDetector();
    private readonly DiscordPresenceService _discord = new();
    private readonly DispatcherTimer _discordTimer;
    private readonly CancellationTokenSource _lifetime = new();
    private PresenceSettings _settings;
    private Aion2RuntimeSnapshot _snapshot = Aion2RuntimeSnapshot.Initial;
    private bool _discordRefreshInProgress;
    private bool _isClosing;

    public MainWindow()
    {
        InitializeComponent();

        _settings = PresenceSettingsStore.LoadSettings();
        ApplicationIdTextBox.Text = _settings.DiscordApplicationId;
        ApplySettingsToControls();

        _discordTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _discordTimer.Tick += async (_, _) => await RefreshDiscordAsync();

        _runtime.SnapshotChanged += OnRuntimeSnapshotChanged;

        Loaded += (_, _) =>
        {
            ApplySnapshot(_runtime.CurrentSnapshot);
            _runtime.Start();
            _discordTimer.Start();
        };

        Closed += async (_, _) =>
        {
            _isClosing = true;
            _discordTimer.Stop();
            _lifetime.Cancel();
            _runtime.SnapshotChanged -= OnRuntimeSnapshotChanged;
            _runtime.Dispose();
            await _discord.DisposeAsync();
            _lifetime.Dispose();
        };
    }

    private void OnRuntimeSnapshotChanged(Aion2RuntimeSnapshot snapshot)
    {
        if (_isClosing)
        {
            return;
        }

        _ = Dispatcher.InvokeAsync(() => ApplySnapshot(snapshot));
    }

    private void ApplySnapshot(Aion2RuntimeSnapshot snapshot)
    {
        if (_isClosing)
        {
            return;
        }

        _snapshot = snapshot;
        var identity = snapshot.Identity;
        var apiData = snapshot.ApiData;

        CaptureStateText.Text = snapshot.CaptureStatus.Message;
        ApiStatusText.Text = snapshot.ApiMessage;

        CharacterNameText.Text = identity?.CharacterName ?? "Не визначено";
        ClassNameText.Text = identity is null
            ? "Клас: —"
            : $"Клас: {identity.ClassNameUk}";

        ServerNameText.Text = identity is null
            ? "Сервер: —"
            : $"Сервер: {apiData?.ServerName ?? identity.ServerId} · {RegionName(identity.Region)}";

        FactionText.Text = $"Фракція: {LocalizeFaction(apiData?.FactionName) ?? "—"}";
        CombatPowerText.Text = apiData?.CombatPower is long combatPower
            ? $"Бойова сила: {combatPower:N0}"
            : "Бойова сила: —";
        ItemLevelText.Text = snapshot.ItemLevel is int itemLevel
            ? $"Рівень спорядження (GS): {itemLevel:N0}"
            : "Рівень спорядження (GS): —";
        CharacterLevelText.Text = apiData?.CharacterLevel is int level
            ? $"Рівень персонажа: {level}"
            : "Рівень персонажа: —";
        LocationText.Text = snapshot.LocationLabelUk is { } location
            ? location
            : "Локація: —";
        PartySizeText.Text = snapshot.PartySize is int partySize
            ? $"Учасників групи: {partySize}"
            : "Учасників групи: —";

        ProfileJsonText.Text = FormatJson(apiData?.CharacterInfo);
        StatsJsonText.Text = FormatJson(apiData?.Stats);
        TitlesJsonText.Text = FormatJson(apiData?.Titles);
        RankingJsonText.Text = FormatJson(apiData?.Ranking);
        EquipmentJsonText.Text = FormatJson(apiData?.Equipment);
        SkillsJsonText.Text = FormatJson(apiData?.Skills);
        PetWingJsonText.Text = FormatJson(apiData?.PetWing);
        DaevanionJsonText.Text = snapshot.DaevanionBoards.Count == 0
            ? FormatJson(apiData?.Daevanion)
            : JsonSerializer.Serialize(
                snapshot.DaevanionBoards.Select(board => new
                {
                    board.Id,
                    board.Name,
                    board.Data
                }),
                JsonOptions);

        FullApiJsonText.Text = apiData is null
            ? "Дані API ще не отримані."
            : JsonSerializer.Serialize(new
            {
                character = new
                {
                    apiData.CharacterId,
                    apiData.ServerId,
                    apiData.Region,
                    apiData.RetrievedAtUtc
                },
                info = apiData.CharacterInfo,
                equipment = apiData.Equipment,
                daevanionBoards = snapshot.DaevanionBoards.Select(board => new
                {
                    board.Id,
                    board.Name,
                    board.Data
                })
            }, JsonOptions);

        LoadDaevanionButton.IsEnabled = apiData is not null &&
                                        snapshot.DaevanionBoards.Count == 0;
    }

    private async Task RefreshDiscordAsync()
    {
        if (_discordRefreshInProgress || _isClosing)
        {
            return;
        }

        _discordRefreshInProgress = true;
        try
        {
            var processSnapshot = _gameDetector.GetSnapshot(
                GameDefinition.Aion2,
                DateTimeOffset.UtcNow);
            if (!processSnapshot.IsRunning && _snapshot.Identity is not null)
            {
                _runtime.ClearActiveCharacter("AION 2 закрито. Очікую наступний запуск.");
                _snapshot = _runtime.CurrentSnapshot;
            }

            await _discord.RefreshAsync(
                _settings.DiscordApplicationId,
                _snapshot,
                _settings,
                _lifetime.Token);
            DiscordStatusText.Text = _discord.Status;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            DiscordStatusText.Text = $"Помилка Discord: {exception.Message}";
        }
        finally
        {
            _discordRefreshInProgress = false;
        }
    }

    private async void RefreshDiscord_Click(object sender, RoutedEventArgs e)
    {
        await RefreshDiscordAsync();
    }

    private async void RefreshApi_Click(object sender, RoutedEventArgs e)
    {
        if (_snapshot.Identity is null)
        {
            ApiStatusText.Text = "Спершу потрібно визначити активного персонажа.";
            return;
        }

        ApiStatusText.Text = "Оновлюю профіль NCSOFT…";
        try
        {
            await _runtime.RefreshApiAsync(_lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            ApiStatusText.Text = $"Не вдалося оновити профіль: {exception.Message}";
        }
    }

    private async void LoadDaevanion_Click(object sender, RoutedEventArgs e)
    {
        if (_snapshot.ApiData is null)
        {
            ApiStatusText.Text = "Спершу потрібно завантажити профіль персонажа.";
            return;
        }

        LoadDaevanionButton.IsEnabled = false;
        try
        {
            await _runtime.LoadAllDaevanionBoardsAsync(_lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            ApiStatusText.Text = $"Не вдалося завантажити Деавайоніон: {exception.Message}";
            LoadDaevanionButton.IsEnabled = true;
        }
    }

    private async void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var applicationId = ApplicationIdTextBox.Text.Trim();
        if (applicationId.Length > 0 &&
            !PresenceSettingsStore.IsValidApplicationId(applicationId))
        {
            ApiStatusText.Text = "Application ID має складатися лише з 17–20 цифр.";
            return;
        }

        var updated = new PresenceSettings(
            DiscordApplicationId: applicationId,
            Aion2ClassId: _settings.Aion2ClassId,
            ShowCharacterName: ShowCharacterNameCheckBox.IsChecked == true,
            ShowServer: ShowServerCheckBox.IsChecked == true,
            ShowLocation: ShowLocationCheckBox.IsChecked == true,
            ShowCombatPower: ShowCombatPowerCheckBox.IsChecked == true,
            ShowItemLevel: ShowItemLevelCheckBox.IsChecked == true,
            ShowFaction: ShowFactionCheckBox.IsChecked == true,
            ShowPartySize: ShowPartySizeCheckBox.IsChecked == true,
            ShowGathering: ShowGatheringCheckBox.IsChecked == true,
            ShowCrafting: ShowCraftingCheckBox.IsChecked == true,
            ShowGroupActivity: ShowGroupActivityCheckBox.IsChecked == true);

        try
        {
            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;
            ApiStatusText.Text = "Налаштування збережено локально.";
            await RefreshDiscordAsync();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            ApiStatusText.Text = $"Не вдалося зберегти налаштування: {exception.Message}";
        }
    }

    private void ApplySettingsToControls()
    {
        ShowCharacterNameCheckBox.IsChecked = _settings.ShowCharacterName;
        ShowServerCheckBox.IsChecked = _settings.ShowServer;
        ShowLocationCheckBox.IsChecked = _settings.ShowLocation;
        ShowCombatPowerCheckBox.IsChecked = _settings.ShowCombatPower;
        ShowItemLevelCheckBox.IsChecked = _settings.ShowItemLevel;
        ShowFactionCheckBox.IsChecked = _settings.ShowFaction;
        ShowPartySizeCheckBox.IsChecked = _settings.ShowPartySize;
        ShowGatheringCheckBox.IsChecked = _settings.ShowGathering;
        ShowCraftingCheckBox.IsChecked = _settings.ShowCrafting;
        ShowGroupActivityCheckBox.IsChecked = _settings.ShowGroupActivity;
    }

    private void OpenDeveloperPortal(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private static string FormatJson(JsonElement? value)
    {
        return value is { } element
            ? JsonSerializer.Serialize(element, JsonOptions)
            : "Дані ще не отримані.";
    }

    private static string RegionName(string region) => region switch
    {
        "eu" => "Європа",
        "nae" => "Північна Америка · Схід",
        "naw" => "Північна Америка · Захід",
        "la" => "Латинська Америка",
        "as" => "Азія",
        _ => "Регіон не визначено"
    };

    private static string? LocalizeFaction(string? source) => source?.Trim() switch
    {
        "Elyos" => "Елійці",
        "Asmodian" => "Асмодійці",
        _ => null
    };
}
