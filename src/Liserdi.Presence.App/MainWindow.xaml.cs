using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Globalization;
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
    private static readonly TimeSpan FeedRefreshInterval = TimeSpan.FromMinutes(15);
    private readonly Aion2RuntimeService _runtime = new();
    private readonly IGameProcessDetector _gameDetector = new ProcessGameDetector();
    private readonly DiscordPresenceService _discord = new();
    private readonly ProtocolObservationCollector _protocolObservations = new();
    private readonly CouponFeedClient _couponFeedClient = new();
    private readonly TwitchDropsFeedClient _twitchDropsFeedClient = new();
    private readonly CouponUsageStore _couponUsageStore = new();
    private readonly HashSet<string> _usedCouponCodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly TwitchDropSeenStore _twitchDropSeenStore = new();
    private readonly HashSet<string> _seenTwitchDropCampaignIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _discordTimer;
    private DateTimeOffset? _lastCouponRefreshAttemptUtc;
    private bool _couponRefreshInProgress;
    private DateTimeOffset? _lastTwitchDropsRefreshAttemptUtc;
    private bool _twitchDropsRefreshInProgress;
    private readonly HashSet<string> _knownCouponCodes = new(StringComparer.OrdinalIgnoreCase);
    private bool _hasLoadedCouponBaseline;
    private readonly HashSet<string> _knownTwitchDropCampaignIds = new(StringComparer.OrdinalIgnoreCase);
    private bool _hasLoadedTwitchDropsBaseline;
    private bool _notificationOpensTwitchTab;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _settingsSaveGate = new(1, 1);
    private readonly Forms.NotifyIcon _trayIcon;
    private readonly bool _startInTray;
    private PresenceSettings _settings;
    private Aion2RuntimeSnapshot _snapshot = Aion2RuntimeSnapshot.Initial;
    private bool _discordRefreshInProgress;
    private DateTimeOffset? _gameNotRunningSinceUtc;
    private DateTimeOffset? _gameProcessDetectedAtUtc;
    private DateTimeOffset? _discordConnectedSinceUtc;
    private DateTimeOffset? _lastProtocolRecordAtUtc;
    private bool _updateCheckInProgress;
    private bool _manualSyncInProgress;
    private bool _releaseHistoryLoading;
    private bool _isClosing;
    private bool _allowClose;
    private bool _trayNoticeShown;
    private bool _initializingControls;
    private bool _firstRunSetupPending;
    private string? _previewClassImageUrl;

    private static readonly IReadOnlyDictionary<string, MediaColor> PreviewClassAccentColors =
        new Dictionary<string, MediaColor>(StringComparer.Ordinal)
        {
            ["gladiator"] = MediaColor.FromRgb(244, 111, 78),
            ["templar"] = MediaColor.FromRgb(225, 185, 104),
            ["ranger"] = MediaColor.FromRgb(104, 194, 139),
            ["assassin"] = MediaColor.FromRgb(177, 132, 226),
            ["elementalist"] = MediaColor.FromRgb(83, 190, 213),
            ["sorcerer"] = MediaColor.FromRgb(117, 143, 236),
            ["cleric"] = MediaColor.FromRgb(235, 205, 126),
            ["chanter"] = MediaColor.FromRgb(222, 137, 182),
            ["brawler"] = MediaColor.FromRgb(210, 125, 91)
        };

    public MainWindow(bool startInTray = false)
    {
        InitializeComponent();
        _usedCouponCodes.UnionWith(_couponUsageStore.Load());
        _seenTwitchDropCampaignIds.UnionWith(_twitchDropSeenStore.Load());
        CouponItemsControl.ItemsSource = Array.Empty<CouponCardViewModel>();
        TwitchDropsItemsControl.ItemsSource = Array.Empty<TwitchDropCardViewModel>();

        _startInTray = startInTray;
        _trayIcon = CreateTrayIcon();

        if (_startInTray)
        {
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowState = WindowState.Minimized;
        }

        _settings = PresenceSettingsStore.LoadSettings();
        _firstRunSetupPending = !_settings.HasCompletedSetup;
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
            UpdateDataSyncLed();

            if (_lastCouponRefreshAttemptUtc is null
                || DateTimeOffset.UtcNow - _lastCouponRefreshAttemptUtc >= FeedRefreshInterval)
            {
                _ = RefreshCouponsAsync(forceRefresh: false);
            }

            if (_lastTwitchDropsRefreshAttemptUtc is null
                || DateTimeOffset.UtcNow - _lastTwitchDropsRefreshAttemptUtc >= FeedRefreshInterval)
            {
                _ = RefreshTwitchDropsAsync(forceRefresh: false);
            }
        };

        _runtime.SnapshotChanged += OnRuntimeSnapshotChanged;
        _runtime.ProtocolRecordObserved += OnProtocolRecordObserved;

        Loaded += async (_, _) =>
        {
            VersionText.Text = $"v{AppUpdateService.CurrentVersionLabel}";
            UpdateSystemDiagnostics();

            try
            {
                WindowsStartupService.SetEnabled(_settings.StartWithWindows);
            }
            catch (Exception exception)
            {
                StartupStatusText.Text = $"Не вдалося перевірити автозапуск: {exception.Message}";
            }

            RefreshStartupStatus();

            if (!_startInTray)
            {
                await ShowFirstRunSetupAsync();
            }

            ApplySnapshot(_runtime.CurrentSnapshot);
            _runtime.Start();
            _discordTimer.Start();
            _ = CheckForUpdatesAsync();
            _ = RefreshCouponsAsync(forceRefresh: true);
            _ = RefreshTwitchDropsAsync(forceRefresh: true);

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
            _runtime.ProtocolRecordObserved -= OnProtocolRecordObserved;
            if (_protocolObservations.IsRecording)
            {
                try
                {
                    _protocolObservations.StopAndSave();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // An optional diagnostic export must not prevent application shutdown.
                }
            }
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
            MainTabs.SelectedItem = _notificationOpensTwitchTab ? TwitchDropsTab : CouponsTab;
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

    private async void RestoreFromTray()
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
        UpdatePreview();
        if (_settings.DeveloperMode && DeveloperDiagnosticsExpander.IsExpanded)
        {
            UpdateDeveloperDiagnostics();
        }
        await ShowFirstRunSetupAsync();
    }

    private void ExitApplication()
    {
        _allowClose = true;
        _trayIcon.Visible = false;
        Close();
    }

    private void OnProtocolRecordObserved(ushort opcode, int frameLength, DateTimeOffset observedAtUtc)
    {
        _protocolObservations.Record(opcode, frameLength, observedAtUtc);
        _lastProtocolRecordAtUtc = observedAtUtc;
        if (!_isClosing)
        {
            _ = Dispatcher.InvokeAsync(UpdateDataSyncLed);
        }
    }

    private void UpdateDataSyncLed()
    {
        if (_isClosing || !IsLoaded)
        {
            return;
        }

        var capture = _snapshot.CaptureStatus;
        if (capture.State is Liserdi.Presence.Aion2.Capture.NpcapCaptureState.Error
            or Liserdi.Presence.Aion2.Capture.NpcapCaptureState.Stopped
            || !Liserdi.Presence.Aion2.Capture.NpcapCaptureService.IsNpcapInstalled()
            || _gameProcessDetectedAtUtc is null)
        {
            DataSyncLed.Fill = new SolidColorBrush(MediaColor.FromRgb(239, 68, 68));
            DataSyncLed.ToolTip = capture.State == Liserdi.Presence.Aion2.Capture.NpcapCaptureState.Error
                ? "Немає зв’язку: помилка захоплення Npcap."
                : "Немає зв’язку з клієнтом AION 2.";
            return;
        }

        var lastDataAt = _lastProtocolRecordAtUtc ?? _gameProcessDetectedAtUtc.Value;
        var silence = DateTimeOffset.UtcNow - lastDataAt;
        if (silence <= TimeSpan.FromSeconds(25))
        {
            DataSyncLed.Fill = new SolidColorBrush(MediaColor.FromRgb(34, 197, 94));
            DataSyncLed.ToolTip = "Синхронізація даних працює.";
        }
        else if (silence <= TimeSpan.FromSeconds(60))
        {
            DataSyncLed.Fill = new SolidColorBrush(MediaColor.FromRgb(234, 179, 8));
            DataSyncLed.ToolTip = "Дані давно не оновлювалися. Перевіряю з’єднання…";
        }
        else
        {
            DataSyncLed.Fill = new SolidColorBrush(MediaColor.FromRgb(239, 68, 68));
            DataSyncLed.ToolTip = "Зв’язок втрачено: дані AION 2 не надходять понад хвилину.";
        }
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
        UpdateNpcapCaptureStatus();
        UpdatePreview();
        if (_settings.DeveloperMode && DeveloperDiagnosticsExpander.IsExpanded)
        {
            UpdateDeveloperDiagnostics();
        }
    }

    private void UpdateSystemDiagnostics()
    {
        var runtimeInstalled = DotNetRuntimeDetector.IsInstalled();
        SetHealthIndicator(
            DotNetRuntimeStatusIcon,
            DotNetRuntimeStatusText,
            runtimeInstalled,
            runtimeInstalled
                ? ".NET 10 Desktop Runtime x64 встановлено · вимогу для компактної версії виконано."
                : ".NET 10 Desktop Runtime x64 не встановлено · він потрібен для запуску компактних версій та оновлень.");

        UpdateNpcapCaptureStatus();
    }

    private void UpdateNpcapCaptureStatus()
    {
        var installed = Liserdi.Presence.Aion2.Capture.NpcapCaptureService.IsNpcapInstalled();
        if (!installed)
        {
            SetHealthIndicator(
                NpcapStatusIcon,
                NpcapStatusText,
                ready: false,
                "Npcap не встановлено · захоплення трафіку недоступне.",
                error: true);
            return;
        }

        var capture = _snapshot.CaptureStatus;
        switch (capture.State)
        {
            case Liserdi.Presence.Aion2.Capture.NpcapCaptureState.Capturing:
                SetHealthIndicator(NpcapStatusIcon, NpcapStatusText, true, "Захоплення трафіку AION 2 активне.");
                break;
            case Liserdi.Presence.Aion2.Capture.NpcapCaptureState.Listening:
                SetHealthIndicator(NpcapStatusIcon, NpcapStatusText, true, "Слухаю мережу · очікую AION 2.");
                break;
            case Liserdi.Presence.Aion2.Capture.NpcapCaptureState.Starting:
                SetHealthIndicator(NpcapStatusIcon, NpcapStatusText, false, "Npcap запускається…");
                break;
            case Liserdi.Presence.Aion2.Capture.NpcapCaptureState.Error:
                SetHealthIndicator(
                    NpcapStatusIcon,
                    NpcapStatusText,
                    ready: false,
                    string.IsNullOrWhiteSpace(capture.Message)
                        ? "Npcap встановлено, але захоплення не запустилося."
                        : capture.Message,
                    error: true);
                break;
            default:
                SetHealthIndicator(
                    NpcapStatusIcon,
                    NpcapStatusText,
                    ready: false,
                    "Npcap встановлено · очікую запуску.",
                    neutral: true);
                break;
        }
    }

    private void MainTabs_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, MainTabs) || _isClosing || !IsLoaded)
        {
            return;
        }

        if (ReferenceEquals(MainTabs.SelectedItem, DiagnosticsTab))
        {
            UpdateSystemDiagnostics();
        }
        else if (ReferenceEquals(MainTabs.SelectedItem, CouponsTab))
        {
            _ = RefreshCouponsAsync(forceRefresh: false);
        }
        else if (ReferenceEquals(MainTabs.SelectedItem, TwitchDropsTab))
        {
            _ = RefreshTwitchDropsAsync(forceRefresh: false);
        }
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
                    _discord.Status);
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
        if (_isClosing || !IsVisible)
        {
            return;
        }

        var identity = _snapshot.Identity;
        if (identity is null)
        {
            PreviewClassText.Text = "Клас визначиться автоматично";
            PreviewActivityText.Text = string.Empty;
            PreviewActivityText.Visibility = Visibility.Collapsed;
            PreviewSessionTimeText.Visibility = Visibility.Collapsed;
            PreviewSessionTimeText.Text = string.Empty;
            SetPreviewImage(null);
            return;
        }

        PreviewClassText.Text = PresenceTextFormatter.BuildDetailsText(_snapshot, _settings);
        var stateText = PresenceTextFormatter.BuildStateText(_snapshot, _settings);
        PreviewActivityText.Text = stateText;
        PreviewActivityText.Visibility = string.IsNullOrWhiteSpace(stateText)
            ? Visibility.Collapsed
            : Visibility.Visible;
        var elapsed = DateTimeOffset.UtcNow - identity.DetectedAtUtc;
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        var totalHours = (int)Math.Floor(elapsed.TotalHours);
        PreviewSessionTimeText.Visibility = _settings.ShowSessionTimer
            ? Visibility.Visible
            : Visibility.Collapsed;
        PreviewSessionTimeText.Text = _settings.ShowSessionTimer
            ? $"Тривалість сесії: {totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
            : string.Empty;
        SetPreviewImage(identity.ClassId);
    }

    private void SetPreviewImage(string? classId)
    {
        if (!_settings.ShowClassIcon)
        {
            PreviewClassImageBorder.Visibility = Visibility.Collapsed;
            _previewClassImageUrl = null;
            ApplyPreviewClassAccent(null);
            return;
        }

        PreviewClassImageBorder.Visibility = Visibility.Visible;
        var selectedClass = Aion2ClassCatalog.Find(classId);
        var assetUrl = selectedClass?.AssetUrl;
        ApplyPreviewClassAccent(string.IsNullOrWhiteSpace(assetUrl) ? null : classId);

        if (string.IsNullOrWhiteSpace(assetUrl))
        {
            _previewClassImageUrl = null;
            ApplyPreviewClassAccent(null);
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
                        ApplyPreviewClassAccent(null);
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
            ApplyPreviewClassAccent(null);
            PreviewClassImage.Source = new BitmapImage(
                new Uri("pack://application:,,,/Assets/LiserdiPresence.ico", UriKind.Absolute));
        }
        catch (InvalidOperationException)
        {
            ApplyPreviewClassAccent(null);
            PreviewClassImage.Source = new BitmapImage(
                new Uri("pack://application:,,,/Assets/LiserdiPresence.ico", UriKind.Absolute));
        }
    }

    private void ApplyPreviewClassAccent(string? classId)
    {
        if (classId is null || !PreviewClassAccentColors.TryGetValue(classId, out var accent))
        {
            PreviewClassImage.Effect = null;
            PreviewClassImageBorder.Background = new SolidColorBrush(MediaColor.FromRgb(58, 61, 68));
            PreviewClassImageBorder.BorderBrush = null;
            PreviewClassImageBorder.BorderThickness = new Thickness(0);
            return;
        }

        // Keep the official emblem pixels untouched; add only a class-colored halo around its transparent silhouette.
        PreviewClassImage.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = accent,
            BlurRadius = 22,
            ShadowDepth = 0,
            Opacity = 0.82
        };
        PreviewClassImageBorder.Background = new SolidColorBrush(
            MediaColor.FromArgb(58, accent.R, accent.G, accent.B));
        PreviewClassImageBorder.BorderBrush = new SolidColorBrush(
            MediaColor.FromArgb(170, accent.R, accent.G, accent.B));
        PreviewClassImageBorder.BorderThickness = new Thickness(1);
    }

    private async Task RefreshCouponsAsync(bool forceRefresh)
    {
        if (_couponRefreshInProgress || _isClosing)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (!forceRefresh
            && _lastCouponRefreshAttemptUtc is DateTimeOffset lastAttempt
            && now - lastAttempt < FeedRefreshInterval)
        {
            return;
        }

        _couponRefreshInProgress = true;
        _lastCouponRefreshAttemptUtc = now;
        RefreshCouponsButton.IsEnabled = false;
        RefreshCouponsButton.Content = "Оновлюю…";
        CouponFeedStatusText.Text = "Перевіряю список промокодів…";

        try
        {
            var result = await _couponFeedClient.RefreshAsync(_lifetime.Token);
            var activeCoupons = CouponFeedClient.GetConfirmedActiveCoupons(
                result.Feed,
                DateTimeOffset.UtcNow);

            NotifyAboutNewCoupons(activeCoupons);
            var cards = activeCoupons
                .Select(coupon => new CouponCardViewModel(
                    coupon.Code,
                    coupon.Title,
                    coupon.Region,
                    coupon.ExpiryLabel,
                    coupon.VerifiedAtUtc!.Value,
                    coupon.Rewards!,
                    coupon.SourceName,
                    coupon.SourceUrl,
                    _usedCouponCodes.Contains(coupon.Code)))
                .ToArray();

            CouponItemsControl.ItemsSource = cards;
            // Force DataTemplate creation while this refresh is still guarded.
            // A malformed template must not escape later as an unhandled dispatcher exception.
            CouponItemsControl.UpdateLayout();
            NoCouponsText.Visibility = cards.Length == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

            var updatedAt = result.Feed.UpdatedAtUtc
                .ToLocalTime()
                .ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("uk-UA"));
            var checkedAt = result.Feed.CheckedAtUtc?
                .ToLocalTime()
                .ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("uk-UA")) ?? "невідомо";

            CouponFeedStatusText.Text = result.IsFromCache
                ? $"Офлайн · показую список, змінений {updatedAt}. Сервер востаннє перевіряв джерела: {checkedAt}."
                : $"Джерела перевірено сервером: {checkedAt} · активних кодів: {cards.Length}.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The application is closing.
        }
        catch (Exception exception)
        {
            _lastCouponRefreshAttemptUtc = null;
            var logPath = App.WriteErrorLog("Coupon feed refresh or card rendering", exception);
            CouponItemsControl.ItemsSource = Array.Empty<CouponCardViewModel>();
            NoCouponsText.Text = "Не вдалося відобразити список промокодів.";
            NoCouponsText.Visibility = Visibility.Visible;
            CouponFeedStatusText.Text = $"Помилка вкладки промокодів. Деталі записано: {logPath}";
        }
        finally
        {
            _couponRefreshInProgress = false;
            if (!_isClosing)
            {
                RefreshCouponsButton.IsEnabled = true;
                RefreshCouponsButton.Content = "Оновити список";
            }
        }
    }

    private async void RefreshTwitchDrops_Click(object sender, RoutedEventArgs e)
    {
        await RefreshTwitchDropsAsync(forceRefresh: true);
    }

    private async Task RefreshTwitchDropsAsync(bool forceRefresh)
    {
        if (_twitchDropsRefreshInProgress || _isClosing)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (!forceRefresh
            && _lastTwitchDropsRefreshAttemptUtc is DateTimeOffset lastAttempt
            && now - lastAttempt < FeedRefreshInterval)
        {
            return;
        }

        _twitchDropsRefreshInProgress = true;
        _lastTwitchDropsRefreshAttemptUtc = now;
        RefreshTwitchDropsButton.IsEnabled = false;
        RefreshTwitchDropsButton.Content = "Оновлюю…";
        TwitchDropsFeedStatusText.Text = "Перевіряю актуальні кампанії…";

        try
        {
            var result = await _twitchDropsFeedClient.RefreshAsync(_lifetime.Token);
            var refreshedAt = DateTimeOffset.UtcNow;
            var visibleCampaigns = TwitchDropsFeedClient.GetVisibleCampaigns(
                result.Feed,
                refreshedAt);
            NotifyAboutNewTwitchDrops(visibleCampaigns);
            var cards = visibleCampaigns
                .Select(campaign => new TwitchDropCardViewModel(
                    campaign,
                    refreshedAt,
                    _seenTwitchDropCampaignIds.Contains(campaign.Id)))
                .ToArray();

            TwitchDropsItemsControl.ItemsSource = cards;
            TwitchDropsItemsControl.UpdateLayout();
            NoTwitchDropsText.Visibility = cards.Length == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

            var updatedAt = result.Feed.UpdatedAtUtc
                .ToLocalTime()
                .ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("uk-UA"));
            var checkedAt = result.Feed.CheckedAtUtc?
                .ToLocalTime()
                .ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("uk-UA")) ?? "невідомо";

            TwitchDropsFeedStatusText.Text = result.IsFromCache
                ? $"Офлайн · показую список, змінений {updatedAt}. Сервер востаннє перевіряв джерела: {checkedAt}."
                : $"Джерела перевірено сервером: {checkedAt} · кампаній для показу: {cards.Length}.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The application is closing.
        }
        catch (Exception exception)
        {
            _lastTwitchDropsRefreshAttemptUtc = null;
            var logPath = App.WriteErrorLog("Twitch Drops feed refresh or card rendering", exception);
            TwitchDropsItemsControl.ItemsSource = Array.Empty<TwitchDropCardViewModel>();
            NoTwitchDropsText.Text = "Не вдалося завантажити список Twitch Drops.";
            NoTwitchDropsText.Visibility = Visibility.Visible;
            TwitchDropsFeedStatusText.Text = $"Помилка вкладки Twitch Drops. Деталі записано: {logPath}";
        }
        finally
        {
            _twitchDropsRefreshInProgress = false;
            if (!_isClosing)
            {
                RefreshTwitchDropsButton.IsEnabled = true;
                RefreshTwitchDropsButton.Content = "Оновити список";
            }
        }
    }

    private void NotifyAboutNewCoupons(IReadOnlyList<CouponFeedEntry> activeCoupons)
    {
        var currentCodes = activeCoupons
            .Select(coupon => coupon.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var knownPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "known-coupon-codes.json");

        try
        {
            if (!_hasLoadedCouponBaseline)
            {
                if (File.Exists(knownPath))
                {
                    var savedCodes = System.Text.Json.JsonSerializer.Deserialize<List<string>>(
                        File.ReadAllText(knownPath));
                    if (savedCodes is not null)
                    {
                        _knownCouponCodes.UnionWith(savedCodes);
                    }
                }
                else
                {
                    // First install: establish a baseline without announcing old codes as new.
                    _knownCouponCodes.UnionWith(currentCodes);
                }

                _hasLoadedCouponBaseline = true;
            }

            var newlyAdded = currentCodes
                .Except(_knownCouponCodes, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (var code in newlyAdded)
            {
                _notificationOpensTwitchTab = false;
                _trayIcon.BalloonTipTitle = "Новий промокод AION 2";
                _trayIcon.BalloonTipText = $"{code} · Натисни, щоб відкрити вкладку «Промокоди».";
                _trayIcon.ShowBalloonTip(6000);
                _knownCouponCodes.Add(code);
            }

            var directory = Path.GetDirectoryName(knownPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temporaryPath = knownPath + ".tmp";
            File.WriteAllText(
                temporaryPath,
                System.Text.Json.JsonSerializer.Serialize(_knownCouponCodes.OrderBy(code => code)));
            File.Move(temporaryPath, knownPath, overwrite: true);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // Coupon display must continue even when notification state cannot be persisted.
        }
    }


    private void NotifyAboutNewTwitchDrops(IReadOnlyList<TwitchDropCampaign> campaigns)
    {
        var currentIds = campaigns
            .Select(campaign => campaign.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var knownPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "known-twitch-drop-campaigns.json");

        try
        {
            if (!_hasLoadedTwitchDropsBaseline)
            {
                if (File.Exists(knownPath))
                {
                    var savedIds = System.Text.Json.JsonSerializer.Deserialize<List<string>>(
                        File.ReadAllText(knownPath));
                    if (savedIds is not null)
                    {
                        _knownTwitchDropCampaignIds.UnionWith(savedIds);
                    }
                }
                else
                {
                    // First install: don't announce campaigns already active at first launch.
                    _knownTwitchDropCampaignIds.UnionWith(currentIds);
                }

                _hasLoadedTwitchDropsBaseline = true;
            }

            var newlyAdded = currentIds
                .Except(_knownTwitchDropCampaignIds, StringComparer.OrdinalIgnoreCase)
                .Select(id => campaigns.First(campaign =>
                    string.Equals(campaign.Id, id, StringComparison.OrdinalIgnoreCase)))
                .ToArray();

            foreach (var campaign in newlyAdded)
            {
                _notificationOpensTwitchTab = true;
                _trayIcon.BalloonTipTitle = "Нові Twitch Drops AION 2";
                _trayIcon.BalloonTipText = $"{campaign.Title} · Натисни, щоб відкрити вкладку Twitch Drops.";
                _trayIcon.ShowBalloonTip(6000);
                _knownTwitchDropCampaignIds.Add(campaign.Id);
            }

            var directory = Path.GetDirectoryName(knownPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temporaryPath = knownPath + ".tmp";
            File.WriteAllText(
                temporaryPath,
                System.Text.Json.JsonSerializer.Serialize(
                    _knownTwitchDropCampaignIds.OrderBy(id => id)));
            File.Move(temporaryPath, knownPath, overwrite: true);
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or System.Text.Json.JsonException)
        {
            // Twitch Drops cards remain available even if notification state cannot be persisted.
        }
    }

    private void OpenFeedback_Click(object sender, RoutedEventArgs e)
    {
        var window = new FeedbackWindow
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private async void RefreshCoupons_Click(object sender, RoutedEventArgs e)
    {
        await RefreshCouponsAsync(forceRefresh: true);
    }

    private void CopyCoupon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string code }
            || string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(code);
            CouponFeedStatusText.Text = $"Код {code} скопійовано.";
        }
        catch (Exception)
        {
            CouponFeedStatusText.Text = "Не вдалося скопіювати код. Виділи його та скопіюй вручну.";
        }
    }

    private void CouponUsed_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox
            {
                Tag: string code,
                DataContext: CouponCardViewModel card
            }
            || string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        var isUsed = card.IsUsed;
        if (isUsed)
        {
            _usedCouponCodes.Add(code);
        }
        else
        {
            _usedCouponCodes.Remove(code);
        }

        try
        {
            _couponUsageStore.Save(_usedCouponCodes);
            CouponFeedStatusText.Text = isUsed
                ? $"Промокод {code} позначено використаним."
                : $"Позначку про використання {code} знято.";
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            if (isUsed)
            {
                _usedCouponCodes.Remove(code);
            }
            else
            {
                _usedCouponCodes.Add(code);
            }

            card.IsUsed = !isUsed;
            CouponFeedStatusText.Text =
                "Не вдалося зберегти позначку. Перевір доступ до папки даних програми.";
        }
    }

    private void TwitchDropSeen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox
            {
                Tag: string campaignId,
                DataContext: TwitchDropCardViewModel card
            }
            || string.IsNullOrWhiteSpace(campaignId))
        {
            return;
        }

        var isSeen = card.IsSeen;
        if (isSeen)
        {
            _seenTwitchDropCampaignIds.Add(campaignId);
        }
        else
        {
            _seenTwitchDropCampaignIds.Remove(campaignId);
        }

        try
        {
            _twitchDropSeenStore.Save(_seenTwitchDropCampaignIds);
            TwitchDropsFeedStatusText.Text = isSeen
                ? "Кампанію позначено переглянутою."
                : "Позначку про перегляд кампанії знято.";
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            if (isSeen)
            {
                _seenTwitchDropCampaignIds.Remove(campaignId);
            }
            else
            {
                _seenTwitchDropCampaignIds.Add(campaignId);
            }

            card.IsSeen = !isSeen;
            TwitchDropsFeedStatusText.Text =
                "Не вдалося зберегти позначку. Перевір доступ до папки даних програми.";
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
                UpdateStatusText.Text = $"У вас остання версія ({AppUpdateService.CurrentVersionLabel}).";
                return;
            }

            UpdateStatusText.Text = $"Доступна нова версія {release.Version}. Потрібне твоє підтвердження перед завантаженням.";
            var accepted = UpdatePromptWindow.Confirm(
                release,
                IsVisible ? this : null);

            if (!accepted)
            {
                UpdateStatusText.Text =
                    $"Доступна версія {release.Version}. Завантаження не починалося. Натисни «Перевірити оновлення», коли будеш готовий.";
                NotifyUpdateAvailable(release.Version);
                return;
            }

            await DownloadAndInstallUpdateAsync(release);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The application is closing.
        }
        catch (Exception exception)
        {
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            UpdateStatusText.Text =
                $"Не вдалося перевірити або встановити оновлення: {exception.Message}";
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

    private async Task DownloadAndInstallUpdateAsync(AppUpdateRelease release)
    {
        CheckUpdatesButton.IsEnabled = false;
        CheckUpdatesButton.Content = "Завантажую…";
        UpdateStatusText.Text = $"Завантажую версію {release.Version}…";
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

        var stagedPath = await AppUpdateService.DownloadUpdateAsync(
            release,
            progress,
            _lifetime.Token);

        UpdateProgressBar.Value = UpdateProgressBar.Maximum;
        UpdateStatusText.Text =
            $"Версію {release.Version} завантажено й перевірено. Закриваю програму для встановлення…";

        try
        {
            SelfUpdateInstaller.Launch(stagedPath);
            _allowClose = true;
            _trayIcon.Visible = false;
            Application.Current.Shutdown();
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text =
                $"Файл завантажено, але не вдалося запустити встановлення: {exception.Message}";
        }
    }

    private void NotifyUpdateAvailable(Version version)
    {
        if (IsVisible)
        {
            return;
        }

        _trayIcon.BalloonTipTitle = "LISERDI Presence — доступне оновлення";
        _trayIcon.BalloonTipText =
            $"Доступна версія {version}. Відкрий програму та натисни «Перевірити оновлення», щоб підтвердити завантаження.";
        _trayIcon.ShowBalloonTip(6000);
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync();
    }

    private async void ReleaseHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_releaseHistoryLoading || _isClosing)
        {
            return;
        }

        _releaseHistoryLoading = true;
        ReleaseHistoryButton.IsEnabled = false;
        ReleaseHistoryButton.Content = "Завантажую…";
        try
        {
            var history = await AppUpdateService.GetRecentReleaseHistoryAsync(
                maximumEntries: 5,
                cancellationToken: _lifetime.Token);
            ReleaseHistoryWindow.ShowHistory(history, IsVisible ? this : null);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The application is closing.
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text = $"Не вдалося завантажити історію змін: {exception.Message}";
        }
        finally
        {
            _releaseHistoryLoading = false;
            if (!_isClosing)
            {
                ReleaseHistoryButton.IsEnabled = true;
                ReleaseHistoryButton.Content = "Історія змін";
            }
        }
    }

    private async void ManualSync_Click(object sender, RoutedEventArgs e)
    {
        if (_manualSyncInProgress || _isClosing)
        {
            return;
        }

        _manualSyncInProgress = true;
        ManualSyncButton.IsEnabled = false;
        ManualSyncButton.Content = "Синхронізую…";
        ManualSyncStatusText.Text =
            "Перезапускаю пасивне прослуховування AION 2 та перевіряю профіль NCSOFT…";

        try
        {
            await _runtime.RefreshNowAsync(_lifetime.Token);
            var snapshot = _runtime.CurrentSnapshot;
            ApplySnapshot(snapshot);

            if (snapshot.Identity is null)
            {
                ManualSyncStatusText.Text =
                    "Повторний пошук запущено. Очікую дані від AION 2: гра має сама надіслати повідомлення про героя та карту.";
            }
            else
            {
                ManualSyncStatusText.Text =
                    $"Профіль перевірено: {snapshot.ApiMessage} Локація та група оновлюються лише з повідомлень гри.";
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The application is closing.
        }
        catch (Exception exception)
        {
            ManualSyncStatusText.Text = $"Не вдалося повторити синхронізацію: {exception.Message}";
        }
        finally
        {
            _manualSyncInProgress = false;
            if (!_isClosing)
            {
                ManualSyncButton.IsEnabled = true;
                ManualSyncButton.Content = "Спробувати синхронізацію";
            }
        }
    }


    private async void ThemePreset_SelectionChanged(
        object sender,
        System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializingControls || _isClosing)
        {
            return;
        }

        var gateAcquired = false;
        try
        {
            await _settingsSaveGate.WaitAsync(_lifetime.Token);
            gateAcquired = true;
            if (_isClosing)
            {
                return;
            }

            var selectedPreset = ThemePalette.NormalizePresetId(ThemePresetComboBox.SelectedValue?.ToString());
            if (selectedPreset == ThemePalette.NormalizePresetId(_settings.ThemePreset))
            {
                return;
            }

            var updated = _settings with { ThemePreset = selectedPreset };
            ThemePalette.Apply(Application.Current.Resources, selectedPreset);
            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;
            ThemePresetComboBox.ToolTip = "Оформлення змінено та збережено.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            ThemePalette.Apply(Application.Current.Resources, _settings.ThemePreset);
            var wasInitializing = _initializingControls;
            _initializingControls = true;
            ThemePresetComboBox.SelectedValue = ThemePalette.NormalizePresetId(_settings.ThemePreset);
            _initializingControls = wasInitializing;
            ThemePresetComboBox.ToolTip = $"Не вдалося зберегти палітру: {exception.Message}";
        }
        finally
        {
            if (gateAcquired)
            {
                _settingsSaveGate.Release();
            }
        }
    }
    private async void DiscordVisibility_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializingControls || _isClosing)
        {
            return;
        }

        var gateAcquired = false;
        try
        {
            // Serialize rapid checkbox changes so the final saved state always matches
            // the controls, even when several options are toggled in quick succession.
            await _settingsSaveGate.WaitAsync(_lifetime.Token);
            gateAcquired = true;
            if (_isClosing)
            {
                return;
            }

            var updated = _settings with
            {
                ShowCharacterName = ShowCharacterNameCheckBox.IsChecked == true,
                ShowServer = ShowServerCheckBox.IsChecked == true,
                ShowLocation = ShowLocationCheckBox.IsChecked == true,
                ShowCombatPower = ShowCombatPowerCheckBox.IsChecked == true,
                ShowItemLevel = ShowItemLevelCheckBox.IsChecked == true,
                ShowFaction = ShowFactionCheckBox.IsChecked == true,
                ShowLegion = ShowLegionCheckBox.IsChecked == true,
                ShowPartySize = ShowPartySizeCheckBox.IsChecked == true,
                ShowCharacterLevel = ShowCharacterLevelCheckBox.IsChecked == true,
                ShowRegion = ShowRegionCheckBox.IsChecked == true,
                ShowClassIcon = ShowClassIconCheckBox.IsChecked == true,
                ShowSessionTimer = ShowSessionTimerCheckBox.IsChecked == true
            };

            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;
            UpdatePreview();
            SettingsSaveStatusText.Text = "Зміни застосовано й збережено.";
            await RefreshDiscordAsync();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            SettingsSaveStatusText.Text = $"Не вдалося зберегти зміни: {exception.Message}";
            _initializingControls = true;
            ApplySettingsToControls();
            _initializingControls = false;
        }
        finally
        {
            if (gateAcquired)
            {
                _settingsSaveGate.Release();
            }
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
        ThemePalette.Apply(Application.Current.Resources, _settings.ThemePreset);
        ThemePresetComboBox.SelectedValue = ThemePalette.NormalizePresetId(_settings.ThemePreset);
        ShowCharacterNameCheckBox.IsChecked = _settings.ShowCharacterName;
        ShowServerCheckBox.IsChecked = _settings.ShowServer;
        ShowLocationCheckBox.IsChecked = _settings.ShowLocation;
        ShowCombatPowerCheckBox.IsChecked = _settings.ShowCombatPower;
        ShowItemLevelCheckBox.IsChecked = _settings.ShowItemLevel;
        ShowFactionCheckBox.IsChecked = _settings.ShowFaction;
        ShowLegionCheckBox.IsChecked = _settings.ShowLegion;
        ShowPartySizeCheckBox.IsChecked = _settings.ShowPartySize;
        ShowCharacterLevelCheckBox.IsChecked = _settings.ShowCharacterLevel;
        ShowRegionCheckBox.IsChecked = _settings.ShowRegion;
        ShowClassIconCheckBox.IsChecked = _settings.ShowClassIcon;
        ShowSessionTimerCheckBox.IsChecked = _settings.ShowSessionTimer;
        StartWithWindowsCheckBox.IsChecked = _settings.StartWithWindows;
        DeveloperModeCheckBox.IsChecked = _settings.DeveloperMode;
        DeveloperDiagnosticsExpander.Visibility = _settings.DeveloperMode
            ? Visibility.Visible
            : Visibility.Collapsed;
        _initializingControls = false;
    }

    private async Task ShowFirstRunSetupAsync()
    {
        if (!_firstRunSetupPending || _isClosing)
        {
            return;
        }

        _firstRunSetupPending = false;
        var setup = new FirstRunSetupWindow(
            Liserdi.Presence.Aion2.Capture.NpcapCaptureService.IsNpcapInstalled(),
            DotNetRuntimeDetector.IsInstalled())
        {
            Owner = this
        };
        setup.ShowDialog();

        var updated = _settings with { HasCompletedSetup = true };
        try
        {
            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The application is closing.
        }
        catch (Exception exception)
        {
            StartupStatusText.Text = $"Не вдалося зберегти стан першого запуску: {exception.Message}";
        }
    }

    private async void DeveloperMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializingControls || _isClosing)
        {
            return;
        }

        var previous = _settings.DeveloperMode;
        var enabled = DeveloperModeCheckBox.IsChecked == true;
        var updated = _settings with { DeveloperMode = enabled };
        DeveloperDiagnosticsExpander.Visibility = enabled
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (enabled)
        {
            DeveloperDiagnosticsExpander.IsExpanded = true;
        }

        try
        {
            await PresenceSettingsStore.SaveSettingsAsync(updated, _lifetime.Token);
            _settings = updated;
            DiagnosticReportStatusText.Text = enabled
                ? "Режим розробника увімкнено."
                : "Режим розробника вимкнено.";

            if (enabled)
            {
                UpdateDeveloperDiagnostics();
            }
            else if (_protocolObservations.IsRecording)
            {
                SaveProtocolObservations();
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception exception)
        {
            _initializingControls = true;
            DeveloperModeCheckBox.IsChecked = previous;
            _initializingControls = false;
            DeveloperDiagnosticsExpander.Visibility = previous
                ? Visibility.Visible
                : Visibility.Collapsed;
            DiagnosticReportStatusText.Text = $"Не вдалося зберегти налаштування: {exception.Message}";
        }
    }

    private void DeveloperDiagnosticsExpander_Expanded(object sender, RoutedEventArgs e)
    {
        if (_settings.DeveloperMode)
        {
            UpdateDeveloperDiagnostics();
        }
    }

    private void ProtocolCollectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_settings.DeveloperMode)
        {
            return;
        }

        if (!_protocolObservations.IsRecording)
        {
            _protocolObservations.Start();
            ProtocolCollectionButton.Content = "Зупинити й зберегти CSV";
            ProtocolCollectionStatusText.Text =
                "Збір активний. Виконай потрібний тестовий сценарій, потім натисни кнопку ще раз. Дані залишаються локально.";
            return;
        }

        SaveProtocolObservations();
    }

    private void SaveProtocolObservations()
    {
        try
        {
            var result = _protocolObservations.StopAndSave();
            ProtocolCollectionButton.Content = "Почати збір типів записів";
            ProtocolCollectionStatusText.Text = result is null
                ? "Кадрів для звіту не знайдено. Файл не створено."
                : $"Збережено {result.TotalRecords} кадрів / {result.UniquePatterns} комбінацій у CSV: {result.FilePath}" +
                  (result.DroppedPatterns > 0 ? $" (не записано нових комбінацій: {result.DroppedPatterns})." : ".");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ProtocolCollectionButton.Content = "Почати збір типів записів";
            ProtocolCollectionStatusText.Text = $"Не вдалося зберегти локальний CSV: {exception.Message}";
        }
    }

    private void UpdateDeveloperDiagnostics()
    {
        CaptureStateText.Text = _snapshot.CaptureStatus.Message;
        ApiStatusText.Text = _snapshot.ApiMessage;
        var identity = _snapshot.Identity;
        var map = _snapshot.CurrentMapId is int mapId
            ? $"{mapId} · {_snapshot.LocationLabelUk ?? _snapshot.LocationNameUk ?? "назву не знайдено"}"
            : "не визначено";
        var party = _snapshot.PartySize is int members
            ? $"{members}/{_snapshot.PartyCapacity?.ToString(CultureInfo.InvariantCulture) ?? "?"}"
            : "дані ще не отримано або персонаж поза групою";

        SessionDiagnosticText.Text =
            $"Герой визначений: {(identity is null ? "ні" : "так")}; " +
            $"клас: {identity?.ClassNameUk ?? "—"}; " +
            $"мапа: {map}; CP: {_snapshot.EffectiveCombatPower?.ToString("N0", CultureInfo.GetCultureInfo("uk-UA")) ?? "—"}; " +
            $"GS: {_snapshot.EffectiveItemLevel?.ToString(CultureInfo.InvariantCulture) ?? "—"}; " +
            $"група: {party}.";
    }

    private void CopyDiagnosticReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(BuildDiagnosticReport());
            DiagnosticReportStatusText.Text = "Звіт скопійовано. Переглянь його перед надсиланням.";
        }
        catch (Exception exception)
        {
            DiagnosticReportStatusText.Text = $"Не вдалося скопіювати звіт: {exception.Message}";
        }
    }

    private string BuildDiagnosticReport()
    {
        var snapshot = _snapshot;
        var identity = snapshot.Identity;
        var capture = snapshot.CaptureStatus;
        var process = _gameDetector.GetSnapshot(GameDefinition.Aion2, DateTimeOffset.UtcNow);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var userName = Environment.UserName;

        string Safe(string value)
        {
            var safe = value.Replace("\r", " ").Replace("\n", " ");
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                safe = safe.Replace(userProfile, "[прихований шлях]", StringComparison.OrdinalIgnoreCase);
            }

            if (!string.IsNullOrWhiteSpace(userName))
            {
                safe = safe.Replace(userName, "[приховано]", StringComparison.OrdinalIgnoreCase);
            }

            if (!string.IsNullOrWhiteSpace(identity?.CharacterName))
            {
                safe = safe.Replace(identity.CharacterName, "[ім'я героя приховано]", StringComparison.OrdinalIgnoreCase);
            }

            if (!string.IsNullOrWhiteSpace(identity?.ServerId))
            {
                safe = safe.Replace(identity.ServerId, "[ідентифікатор сервера приховано]", StringComparison.OrdinalIgnoreCase);
            }

            return safe;
        }

        var map = snapshot.CurrentMapId is int mapId
            ? $"{mapId} / {snapshot.LocationLabelUk ?? snapshot.LocationNameUk ?? "unknown"}"
            : "not detected";
        var party = snapshot.PartySize is int count
            ? $"{count}/{snapshot.PartyCapacity?.ToString(CultureInfo.InvariantCulture) ?? "?"}"
            : "not detected";

        return string.Join(Environment.NewLine,
        [
            "LISERDI Presence — діагностичний звіт",
            $"Час UTC: {DateTimeOffset.UtcNow:O}",
            $"Версія: v{AppUpdateService.CurrentVersionLabel}",
            $"Windows: {Environment.OSVersion.Version}",
            $"AION 2 process: {(process.IsRunning ? "running" : "not detected")}",
            $"Npcap: {capture.State}; відкриті інтерфейси: {capture.OpenInterfaces}",
            $"Npcap details: {Safe(capture.Message)}",
            $"Discord IPC: {(_discord.IsConnected ? "connected" : "disconnected")}",
            $"Герой визначений: {(identity is null ? "ні" : "так")}",
            $"Клас: {identity?.ClassNameUk ?? "не визначено"}",
            $"Локація: {map}",
            $"CP: {snapshot.EffectiveCombatPower?.ToString(CultureInfo.InvariantCulture) ?? "не визначено"}",
            $"GS: {snapshot.EffectiveItemLevel?.ToString(CultureInfo.InvariantCulture) ?? "не визначено"}",
            $"Група: {party}",
            $"Профіль NCSOFT: {Safe(snapshot.ApiMessage)}",
            "Ім'я героя, ідентифікатори сервера та вміст мережевих пакетів до звіту не включаються."
        ]);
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
        var iconBrushKey = ready
            ? "StatusSuccessBrush"
            : error
                ? "StatusErrorBrush"
                : neutral
                    ? "StatusNeutralBrush"
                    : "StatusPendingBrush";
        icon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, iconBrushKey);

        message.Text = text;
        message.SetResourceReference(
            System.Windows.Controls.TextBlock.ForegroundProperty,
            error ? "StatusErrorBrush" : "PrimaryTextBrush");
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