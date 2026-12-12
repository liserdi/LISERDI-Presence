using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using Application = System.Windows.Application;
using MediaColor = System.Windows.Media.Color;
using Forms = System.Windows.Forms;
using DrawingIcon = System.Drawing.Icon;
using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Services;
using Liserdi.Presence.Core.Models;
using Liserdi.Presence.Core.Services;

namespace Liserdi.Presence.App;

public partial class MainWindow : Window
{
    private static readonly TimeSpan ReadyConfirmationDelay = TimeSpan.FromSeconds(6);
    private readonly Aion2RuntimeService _runtime = new();
    private readonly IGameProcessDetector _gameDetector = new ProcessGameDetector();
    private readonly DiscordPresenceService _discord = new();
    private readonly DispatcherTimer _discordTimer;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Forms.NotifyIcon _trayIcon;
    private readonly bool _startInTray;
    private PresenceSettings _settings;
    private Aion2RuntimeSnapshot _snapshot = Aion2RuntimeSnapshot.Initial;
    private bool _discordRefreshInProgress;
    private DateTimeOffset? _gameNotRunningSinceUtc;
    private DateTimeOffset? _gameProcessDetectedAtUtc;
    private DateTimeOffset? _discordConnectedSinceUtc;
    private AppUpdateRelease? _availableUpdate;
    private string? _downloadedUpdatePath;
    private bool _updateCheckInProgress;
    private bool _isClosing;
    private bool _allowClose;
    private bool _trayNoticeShown;
    private bool _initializingControls;
    private string? _previewClassImageUrl;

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

        Application.Current.SessionEnding += (_, _) =>
        {
            _allowClose = true;
            _trayIcon.Visible = false;
        };

        _discordTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _discordTimer.Tick += async (_, _) =>
        {
            await RefreshDiscordAsync();
            UpdatePreview();
        };

        _runtime.SnapshotChanged += OnRuntimeSnapshotChanged;

        Loaded += (_, _) =>
        {
            VersionText.Text = $"v{AppUpdateService.CurrentVersionLabel}  ·  Npcap встановлюється окремо";

            try
            {
                WindowsStartupService.SetEnabled(_settings.StartWithWindows);
            }
            catch (Exception exception)
            {
                StartupStatusText.Text = $"Не вдалося перевірити автозапуск: {exception.Message}";
            }

            RefreshStartupStatus();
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

    private Forms.NotifyIcon CreateTrayIcon()
    {
        var contextMenu = new Forms.ContextMenuStrip();

        var openItem = contextMenu.Items.Add("Відкрити LISERDI Presence");
        openItem.Click += (_, _) => RestoreFromTray();

        contextMenu.Items.Add(new Forms.ToolStripSeparator());

        var exitItem = contextMenu.Items.Add("Вийти");
        exitItem.Click += (_, _) => ExitApplication();

        var iconPath = Environment.ProcessPath;
        var appIcon = !string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath)
            ? DrawingIcon.ExtractAssociatedIcon(iconPath) ?? System.Drawing.SystemIcons.Application
            : System.Drawing.SystemIcons.Application;

        var icon = new Forms.NotifyIcon
        {
            Icon = appIcon,
            Text = "LISERDI Presence",
            ContextMenuStrip = contextMenu,
            Visible = true
        };

        icon.MouseClick += (_, eventArgs) =>
        {
            if (eventArgs.Button == Forms.MouseButtons.Left)
            {
                RestoreFromTray();
            }
        };

        icon.BalloonTipClicked += (_, _) => _ = Dispatcher.InvokeAsync(() =>
        {
            MainTabs.SelectedIndex = 1;
            RestoreFromTray();
        });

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
        CaptureStateText.Text = snapshot.CaptureStatus.Message;
        ApiStatusText.Text = snapshot.ApiMessage;
        UpdatePreview();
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
            var now = DateTimeOffset.UtcNow;
            var processSnapshot = _gameDetector.GetSnapshot(GameDefinition.Aion2, now);

            if (processSnapshot.IsRunning)
            {
                _gameNotRunningSinceUtc = null;
                _gameProcessDetectedAtUtc ??= now;
                var stable = now - _gameProcessDetectedAtUtc.Value >= ReadyConfirmationDelay;
                SetHealthIndicator(
                    GameClientStatusIcon,
                    GameClientStatusText,
                    stable,
                    stable ? "Клієнт запущено" : "Перевіряю клієнт AION 2…");
            }
            else
            {
                _gameProcessDetectedAtUtc = null;
                SetHealthIndicator(
                    GameClientStatusIcon,
                    GameClientStatusText,
                    ready: false,
                    "Очікую клієнт AION 2",
                    neutral: true);

                if (_snapshot.Identity is not null)
                {
                    _gameNotRunningSinceUtc ??= now;
                    if (now - _gameNotRunningSinceUtc.Value >= TimeSpan.FromSeconds(15))
                    {
                        _runtime.ClearActiveCharacter("Клієнт AION 2 закрито. Очікую наступний запуск.");
                        _snapshot = _runtime.CurrentSnapshot;
                        _gameNotRunningSinceUtc = null;
                        UpdatePreview();
                    }
                }
                else
                {
                    _gameNotRunningSinceUtc = null;
                }
            }

            await _discord.RefreshAsync(
                _settings.DiscordApplicationId,
                _snapshot,
                _settings,
                _lifetime.Token);

            await _discord.CheckConnectionAsync(_lifetime.Token);

            if (_discord.IsConnected)
            {
                _discordConnectedSinceUtc ??= now;
                var stable = now - _discordConnectedSinceUtc.Value >= ReadyConfirmationDelay;
                var message = stable
                    ? _snapshot.Identity is null
                        ? "Підключено · очікую ігрову сесію AION 2"
                        : "Присутність активна"
                    : "Перевіряю підключення…";

                SetHealthIndicator(
                    DiscordStatusIcon,
                    DiscordStatusText,
                    stable,
                    message);
            }
            else
            {
                _discordConnectedSinceUtc = null;
                SetHealthIndicator(
                    DiscordStatusIcon,
                    DiscordStatusText,
                    ready: false,
                    _discord.Status,
                    neutral: _settings.DiscordApplicationId.Length == 0);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            _discordConnectedSinceUtc = null;
            SetHealthIndicator(
                DiscordStatusIcon,
                DiscordStatusText,
                ready: false,
                $"Помилка Discord: {exception.Message}",
                error: true);
        }
        finally
        {
            _discordRefreshInProgress = false;
        }
    }

    private void UpdatePreview()
    {
        if (_isClosing)
        {
            return;
        }

        var identity = _snapshot.Identity;
        if (identity is null)
        {
            PreviewActivityText.Text = string.Empty;
            PreviewActivityText.Visibility = Visibility.Collapsed;
            PreviewClassText.Text = "Клас визначиться автоматично";
            PreviewStateText.Text = "Очікую на дані ігрової сесії.";
            PreviewSessionTimeText.Text = _settings.ShowSessionTimer
                ? "Таймер з’явиться після визначення сесії."
                : "Таймер сесії вимкнено.";
            PreviewStatusText.Text = "Запусти AION 2 та увійди у світ гри.";
            PreviewFieldsText.Text = GetEnabledFieldsDescription();
            SetPreviewImage(null);
            return;
        }

        var activeActivity = _snapshot.ActivePlayerActivity;
        PreviewActivityText.Text = activeActivity?.DisplayNameUk ?? string.Empty;
        PreviewActivityText.Visibility = activeActivity is null
            ? Visibility.Collapsed
            : Visibility.Visible;

        PreviewClassText.Text = identity.ClassNameUk;
        var parts = new List<string>
        {
            $"Клас: {identity.ClassNameUk}"
        };

        if (_settings.ShowCharacterName && !string.IsNullOrWhiteSpace(identity.CharacterName))
        {
            parts.Add(identity.CharacterName);
        }

        if (_settings.ShowServer && !string.IsNullOrWhiteSpace(_snapshot.ApiData?.ServerName))
        {
            parts.Add($"Сервер: {_snapshot.ApiData.ServerName}");
        }

        if (_settings.ShowRegion && LocalizeRegion(identity.Region) is { } region)
        {
            parts.Add($"Регіон: {region}");
        }

        if (_settings.ShowCharacterLevel && _snapshot.ApiData?.CharacterLevel is int characterLevel && characterLevel > 0)
        {
            parts.Add($"Рівень: {characterLevel}");
        }

        if (_settings.ShowCombatPower && _snapshot.ApiData?.CombatPower is long combatPower && combatPower > 0)
        {
            parts.Add($"Бойова сила: {combatPower:N0}");
        }

        if (_settings.ShowFaction && LocalizeFaction(_snapshot.ApiData?.FactionName) is { } faction)
        {
            parts.Add($"Фракція: {faction}");
        }

        if (_settings.ShowItemLevel && _snapshot.EffectiveItemLevel is int itemLevel && itemLevel > 0)
        {
            parts.Add($"Рівень спорядження: {itemLevel:N0}");
        }

        if (_settings.ShowLocation && _snapshot.LocationLabelUk is { } location)
        {
            parts.Add(location);
        }

        if (_settings.ShowPartySize && _snapshot.PartySize is int partySize && partySize > 0)
        {
            parts.Add($"Група: {partySize}");
        }

        var stateText = string.Join(" · ", parts);
        PreviewStateText.Text = stateText.Length <= 128 ? stateText : stateText[..127] + "…";
        var elapsed = DateTimeOffset.UtcNow - identity.DetectedAtUtc;
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        var totalHours = (int)Math.Floor(elapsed.TotalHours);
        PreviewSessionTimeText.Text = _settings.ShowSessionTimer
            ? $"Тривалість сесії: {totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
            : "Таймер сесії вимкнено.";
        PreviewStatusText.Text = "Це поточні дані, які надсилаються у Discord з урахуванням вибраних полів.";
        PreviewFieldsText.Text = GetEnabledFieldsDescription();
        SetPreviewImage(identity.ClassId);
    }

    private string GetEnabledFieldsDescription()
    {
        var enabled = new List<string>();
        if (_settings.ShowCharacterName) enabled.Add("ім’я");
        if (_settings.ShowServer) enabled.Add("сервер");
        if (_settings.ShowLocation) enabled.Add("локація");
        if (_settings.ShowCombatPower) enabled.Add("бойова сила");
        if (_settings.ShowItemLevel) enabled.Add("рівень спорядження");
        if (_settings.ShowFaction) enabled.Add("фракція");
        if (_settings.ShowPartySize) enabled.Add("розмір групи");
        if (_settings.ShowCharacterLevel) enabled.Add("рівень героя");
        if (_settings.ShowRegion) enabled.Add("регіон");
        if (_settings.ShowClassIcon) enabled.Add("іконка класу");
        if (_settings.ShowSessionTimer) enabled.Add("таймер сесії");

        return enabled.Count == 0
            ? "Клас та таймер сесії. Додаткові поля вимкнено."
            : string.Join(", ", enabled) + ".";
    }

    private void SetPreviewImage(string? classId)
    {
        if (!_settings.ShowClassIcon)
        {
            PreviewClassImageBorder.Visibility = Visibility.Collapsed;
            _previewClassImageUrl = null;
            return;
        }

        PreviewClassImageBorder.Visibility = Visibility.Visible;
        var selectedClass = Aion2ClassCatalog.Find(classId);
        var assetUrl = selectedClass?.AssetUrl;

        if (string.IsNullOrWhiteSpace(assetUrl))
        {
            _previewClassImageUrl = null;
            PreviewClassImage.Source = new BitmapImage(
                new Uri("pack://application:,,,/Assets/LiserdiPresence.ico", UriKind.Absolute));
            return;
        }

        if (string.Equals(_previewClassImageUrl, assetUrl, StringComparison.Ordinal))
        {
            return;
        }

        _previewClassImageUrl = assetUrl;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnDemand;
            image.DecodePixelWidth = 96;
            image.UriSource = new Uri(assetUrl, UriKind.Absolute);
            image.DownloadFailed += (_, _) =>
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    if (string.Equals(_previewClassImageUrl, assetUrl, StringComparison.Ordinal))
                    {
                        PreviewClassImage.Source = new BitmapImage(
                            new Uri("pack://application:,,,/Assets/LiserdiPresence.ico", UriKind.Absolute));
                    }
                });
            };
            image.EndInit();
            PreviewClassImage.Source = image;
        }
        catch (UriFormatException)
        {
            PreviewClassImage.Source = new BitmapImage(
                new Uri("pack://application:,,,/Assets/LiserdiPresence.ico", UriKind.Absolute));
        }
        catch (InvalidOperationException)
        {
            PreviewClassImage.Source = new BitmapImage(
                new Uri("pack://application:,,,/Assets/LiserdiPresence.ico", UriKind.Absolute));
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
            NotifyUpdateReady(release.Version);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The application is closing.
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

    private void NotifyUpdateReady(Version version)
    {
        _trayIcon.BalloonTipTitle = "LISERDI Presence — оновлення готове";
        _trayIcon.BalloonTipText =
            $"Версію {version} завантажено та перевірено. Натисни це сповіщення, щоб відкрити кнопку перезапуску.";
        _trayIcon.ShowBalloonTip(5000);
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
            Application.Current.Shutdown();
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text = $"Не вдалося запустити встановлення: {exception.Message}";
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
            ShowCharacterLevel: ShowCharacterLevelCheckBox.IsChecked == true,
            ShowRegion: ShowRegionCheckBox.IsChecked == true,
            ShowClassIcon: ShowClassIconCheckBox.IsChecked == true,
            ShowSessionTimer: ShowSessionTimerCheckBox.IsChecked == true,
            StartWithWindows: StartWithWindowsCheckBox.IsChecked == true);

        try
        {
            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;
            UpdatePreview();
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

    private async void StartWithWindows_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializingControls || _isClosing)
        {
            return;
        }

        var enabled = StartWithWindowsCheckBox.IsChecked == true;
        var previous = _settings.StartWithWindows;
        var updated = _settings with { StartWithWindows = enabled };

        try
        {
            WindowsStartupService.SetEnabled(enabled);
            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;
            RefreshStartupStatus();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            try
            {
                WindowsStartupService.SetEnabled(previous);
            }
            catch
            {
                // The diagnostic below reports the current registry state.
            }

            _initializingControls = true;
            StartWithWindowsCheckBox.IsChecked = previous;
            _initializingControls = false;
            StartupStatusText.Text = $"Не вдалося змінити автозапуск: {exception.Message}";
            RefreshStartupStatus(appendError: exception.Message);
        }
    }

    private void ApplySettingsToControls()
    {
        _initializingControls = true;
        ShowCharacterNameCheckBox.IsChecked = _settings.ShowCharacterName;
        ShowServerCheckBox.IsChecked = _settings.ShowServer;
        ShowLocationCheckBox.IsChecked = _settings.ShowLocation;
        ShowCombatPowerCheckBox.IsChecked = _settings.ShowCombatPower;
        ShowItemLevelCheckBox.IsChecked = _settings.ShowItemLevel;
        ShowFactionCheckBox.IsChecked = _settings.ShowFaction;
        ShowPartySizeCheckBox.IsChecked = _settings.ShowPartySize;
        ShowCharacterLevelCheckBox.IsChecked = _settings.ShowCharacterLevel;
        ShowRegionCheckBox.IsChecked = _settings.ShowRegion;
        ShowClassIconCheckBox.IsChecked = _settings.ShowClassIcon;
        ShowSessionTimerCheckBox.IsChecked = _settings.ShowSessionTimer;
        StartWithWindowsCheckBox.IsChecked = _settings.StartWithWindows;
        _initializingControls = false;
    }

    private void RefreshStartupStatus(string? appendError = null)
    {
        var status = WindowsStartupService.GetStatus();
        StartupStatusText.Text = status.Message;
        StartupDiagnosticText.Text = status.Details;

        if (!string.IsNullOrWhiteSpace(appendError))
        {
            StartupDiagnosticText.Text += Environment.NewLine + $"Остання помилка: {appendError}";
        }
    }

    private void OpenDeveloperPortal(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private static void SetHealthIndicator(
        System.Windows.Controls.TextBlock icon,
        System.Windows.Controls.TextBlock message,
        bool ready,
        string text,
        bool neutral = false,
        bool error = false)
    {
        icon.Text = ready ? "✓" : error ? "!" : neutral ? "○" : "…";
        icon.Foreground = ready
            ? new SolidColorBrush(MediaColor.FromRgb(39, 160, 105))
            : error
                ? new SolidColorBrush(MediaColor.FromRgb(196, 67, 67))
                : neutral
                    ? new SolidColorBrush(MediaColor.FromRgb(133, 143, 158))
                    : new SolidColorBrush(MediaColor.FromRgb(196, 143, 48));

        message.Text = text;
        message.Foreground = error
            ? new SolidColorBrush(MediaColor.FromRgb(196, 67, 67))
            : new SolidColorBrush(MediaColor.FromRgb(44, 49, 59));
    }

    private static string? LocalizeRegion(string? source) => source?.Trim().ToLowerInvariant() switch
    {
        "eu" => "Європа",
        "nae" => "Північна Америка · схід",
        "naw" => "Північна Америка · захід",
        "la" => "Південна Америка",
        "as" => "Азія",
        _ => null
    };

    private static string? LocalizeFaction(string? source) => source?.Trim() switch
    {
        "Elyos" => "Елійці",
        "Asmodian" => "Асмодійці",
        _ => null
    };
}