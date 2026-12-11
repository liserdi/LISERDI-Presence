using System.Diagnostics;
using System.IO;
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
    private readonly Aion2RuntimeService _runtime = new();
    private readonly IGameProcessDetector _gameDetector = new ProcessGameDetector();
    private readonly DiscordPresenceService _discord = new();
    private readonly DispatcherTimer _discordTimer;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly System.Windows.Forms.NotifyIcon _trayIcon;
    private readonly bool _startInTray;
    private PresenceSettings _settings;
    private Aion2RuntimeSnapshot _snapshot = Aion2RuntimeSnapshot.Initial;
    private bool _discordRefreshInProgress;
    private DateTimeOffset? _gameNotRunningSinceUtc;
    private AppUpdateRelease? _availableUpdate;
    private string? _downloadedUpdatePath;
    private bool _updateCheckInProgress;
    private bool _isClosing;
    private bool _allowClose;
    private bool _trayNoticeShown;

    public MainWindow(bool startInTray = false)
    {
        InitializeComponent();

        _startInTray = startInTray;
        _trayIcon = CreateTrayIcon();

        if (_startInTray)
        {
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowState = WindowState.Minimized;
        }

        _settings = PresenceSettingsStore.LoadSettings();
        ApplicationIdTextBox.Text = _settings.DiscordApplicationId;
        ApplySettingsToControls();

        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
            {
                HideToTray(showNotification: false);
            }
        };

        Closing += (_, eventArgs) =>
        {
            if (_allowClose)
            {
                return;
            }

            eventArgs.Cancel = true;
            HideToTray(showNotification: true);
        };

        global::System.Windows.Application.Current.SessionEnding += (_, _) =>
        {
            _allowClose = true;
            _trayIcon.Visible = false;
        };

        _discordTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _discordTimer.Tick += async (_, _) => await RefreshDiscordAsync();

        _runtime.SnapshotChanged += OnRuntimeSnapshotChanged;

        Loaded += (_, _) =>
        {
            VersionText.Text = $"v{AppUpdateService.CurrentVersionLabel}  ·  локальна обробка  ·  Npcap встановлюється окремо";
            try
            {
                WindowsStartupService.SetEnabled(_settings.StartWithWindows);
            }
            catch (Exception exception)
            {
                ApiStatusText.Text = $"Не вдалося синхронізувати автозапуск: {exception.Message}";
            }

            ApplySnapshot(_runtime.CurrentSnapshot);
            _runtime.Start();
            _discordTimer.Start();
            _ = CheckForUpdatesAsync();

            if (_startInTray)
            {
                HideToTray(showNotification: false);
            }
        };

        Closed += async (_, _) =>
        {
            _isClosing = true;
            _trayIcon.Visible = false;
            _trayIcon.ContextMenuStrip?.Dispose();
            _trayIcon.Dispose();
            _discordTimer.Stop();
            _lifetime.Cancel();
            _runtime.SnapshotChanged -= OnRuntimeSnapshotChanged;
            _runtime.Dispose();
            await _discord.DisposeAsync();
            _lifetime.Dispose();
        };
    }

    private System.Windows.Forms.NotifyIcon CreateTrayIcon()
    {
        var contextMenu = new System.Windows.Forms.ContextMenuStrip();

        var openItem = contextMenu.Items.Add("Відкрити LISERDI Presence");
        openItem.Click += (_, _) => RestoreFromTray();

        contextMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

        var exitItem = contextMenu.Items.Add("Вийти");
        exitItem.Click += (_, _) => ExitApplication();

        var icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "LISERDI Presence",
            ContextMenuStrip = contextMenu,
            Visible = true
        };

        icon.MouseClick += (_, eventArgs) =>
        {
            if (eventArgs.Button == System.Windows.Forms.MouseButtons.Left)
            {
                RestoreFromTray();
            }
        };

        return icon;
    }

    private void HideToTray(bool showNotification)
    {
        if (showNotification && !_trayNoticeShown)
        {
            _trayIcon.BalloonTipTitle = "LISERDI Presence";
            _trayIcon.BalloonTipText = "Програма продовжує працювати у системному треї.";
            _trayIcon.ShowBalloonTip(2500);
            _trayNoticeShown = true;
        }

        ShowInTaskbar = false;

        if (WindowState != WindowState.Normal)
        {
            WindowState = WindowState.Normal;
        }

        Hide();
    }

    private void RestoreFromTray()
    {
        if (_allowClose || _isClosing)
        {
            return;
        }

        WindowState = WindowState.Normal;
        ShowInTaskbar = true;

        if (!IsVisible)
        {
            Show();
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void ExitApplication()
    {
        _allowClose = true;
        _trayIcon.Visible = false;
        Close();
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
        ItemLevelText.Text = snapshot.EffectiveItemLevel is int itemLevel
            ? $"Рівень спорядження: {itemLevel:N0}"
            : "Рівень спорядження: —";
        LocationText.Text = snapshot.LocationLabelUk is { } location
            ? location
            : "Локація: —";
        PartySizeText.Text = snapshot.PartySize is int partySize
            ? $"Учасників групи: {partySize}"
            : "Учасників групи: —";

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
            if (processSnapshot.IsRunning)
            {
                _gameNotRunningSinceUtc = null;
            }
            else if (_snapshot.Identity is not null)
            {
                _gameNotRunningSinceUtc ??= DateTimeOffset.UtcNow;
                if (DateTimeOffset.UtcNow - _gameNotRunningSinceUtc.Value >= TimeSpan.FromSeconds(15))
                {
                    _runtime.ClearActiveCharacter("AION 2 закрито. Очікую наступний запуск.");
                    _snapshot = _runtime.CurrentSnapshot;
                    _gameNotRunningSinceUtc = null;
                }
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

    private async Task CheckForUpdatesAsync()
    {
        if (_updateCheckInProgress || _isClosing)
        {
            return;
        }

        _updateCheckInProgress = true;
        CheckUpdatesButton.IsEnabled = false;
        CheckUpdatesButton.Content = "Перевіряю…";
        UpdateStatusText.Text = $"Встановлена версія: {AppUpdateService.CurrentVersionLabel}. Перевіряю оновлення…";
        UpdateProgressBar.Visibility = Visibility.Collapsed;

        try
        {
            var release = await AppUpdateService.CheckForUpdateAsync(_lifetime.Token);
            if (release is null)
            {
                _availableUpdate = null;
                _downloadedUpdatePath = null;
                RestartUpdateButton.Visibility = Visibility.Collapsed;
                RestartUpdateButton.IsEnabled = false;
                UpdateStatusText.Text = $"У вас остання версія ({AppUpdateService.CurrentVersionLabel}).";
                return;
            }

            _availableUpdate = release;
            UpdateStatusText.Text = $"Знайдено версію {release.Version}. Завантажую оновлення у фоні…";
            UpdateProgressBar.Maximum = release.AssetSize;
            UpdateProgressBar.Value = 0;
            UpdateProgressBar.Visibility = Visibility.Visible;

            var progress = new Progress<long>(receivedBytes =>
            {
                if (!_isClosing)
                {
                    UpdateProgressBar.Value = Math.Min(receivedBytes, UpdateProgressBar.Maximum);
                }
            });

            _downloadedUpdatePath = await AppUpdateService.DownloadUpdateAsync(
                release,
                progress,
                _lifetime.Token);

            UpdateProgressBar.Value = UpdateProgressBar.Maximum;
            UpdateStatusText.Text = $"Версію {release.Version} завантажено та перевірено. Можна перезапустити програму.";
            RestartUpdateButton.Visibility = Visibility.Visible;
            RestartUpdateButton.IsEnabled = true;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Application is closing.
        }
        catch (Exception exception)
        {
            RestartUpdateButton.Visibility = Visibility.Collapsed;
            RestartUpdateButton.IsEnabled = false;
            UpdateStatusText.Text = _availableUpdate is null
                ? $"Не вдалося перевірити оновлення: {exception.Message}"
                : $"Не вдалося завантажити оновлення. Натисни «Перевірити оновлення», щоб повторити. Деталі: {exception.Message}";
        }
        finally
        {
            _updateCheckInProgress = false;
            if (!_isClosing)
            {
                CheckUpdatesButton.IsEnabled = true;
                CheckUpdatesButton.Content = "Перевірити оновлення";
            }
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync();
    }

    private void RestartAndUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_downloadedUpdatePath) ||
            !File.Exists(_downloadedUpdatePath))
        {
            UpdateStatusText.Text = "Файл оновлення не знайдено. Перевір оновлення ще раз.";
            RestartUpdateButton.IsEnabled = false;
            return;
        }

        try
        {
            SelfUpdateInstaller.Launch(_downloadedUpdatePath);
            _allowClose = true;
            _trayIcon.Visible = false;
            global::System.Windows.Application.Current.Shutdown();
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text = $"Не вдалося запустити встановлення: {exception.Message}";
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

        ApiStatusText.Text = "Оновлюю додаткові дані персонажа…";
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
            ApiStatusText.Text = $"Не вдалося оновити дані персонажа: {exception.Message}";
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
            StartWithWindows: StartWithWindowsCheckBox.IsChecked == true);

        try
        {
            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;

            try
            {
                WindowsStartupService.SetEnabled(updated.StartWithWindows);
            }
            catch (Exception exception)
            {
                ApiStatusText.Text = $"Налаштування збережено, але автозапуск не оновлено: {exception.Message}";
                return;
            }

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
        StartWithWindowsCheckBox.IsChecked = _settings.StartWithWindows;
    }

    private void OpenDeveloperPortal(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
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
