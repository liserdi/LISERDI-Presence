using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using System.Windows.Threading;
using Liserdi.Presence.Core.Models;
using Liserdi.Presence.Core.Services;

namespace Liserdi.Presence.App;

public partial class MainWindow : Window
{
    private readonly IGameProcessDetector _detector = new ProcessGameDetector();
    private readonly DiscordPresenceService _discord = new();
    private readonly DispatcherTimer _timer;
    private string _applicationId = string.Empty;
    private string _classId = string.Empty;
    private bool _refreshInProgress;

    public MainWindow()
    {
        InitializeComponent();

        ClassComboBox.ItemsSource = Aion2ClassCatalog.All;
        ClassComboBox.DisplayMemberPath = nameof(Aion2Class.DisplayName);
        ClassComboBox.SelectedValuePath = nameof(Aion2Class.Id);

        var settings = PresenceSettingsStore.LoadSettings();
        _applicationId = settings.DiscordApplicationId;
        _classId = settings.Aion2ClassId ?? string.Empty;

        ApplicationIdTextBox.Text = _applicationId;
        ClassComboBox.SelectedValue = _classId;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await RefreshStatusAsync();

        Loaded += async (_, _) =>
        {
            await RefreshStatusAsync();
            _timer.Start();
        };

        Closed += async (_, _) =>
        {
            _timer.Stop();
            await _discord.DisposeAsync();
        };
    }

    private async Task RefreshStatusAsync()
    {
        if (_refreshInProgress)
        {
            return;
        }

        _refreshInProgress = true;

        try
        {
            var now = DateTimeOffset.Now;
            var snapshot = _detector.GetSnapshot(GameDefinition.Aion2, now);

            if (!snapshot.IsRunning || snapshot.StartedAt is null)
            {
                GameStateText.Text = "Гру не запущено. Очікую AION2.exe…";
                SessionTimeText.Text = string.Empty;
                WindowTitleText.Text = string.Empty;
            }
            else
            {
                GameStateText.Text = "Гра запущена";
                var elapsed = now - snapshot.StartedAt.Value;
                var totalHours = (long)Math.Floor(elapsed.TotalHours);
                SessionTimeText.Text = $"Сесія: {totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
                WindowTitleText.Text = string.IsNullOrWhiteSpace(snapshot.WindowTitle)
                    ? "Назва вікна: недоступна"
                    : $"Назва вікна: {snapshot.WindowTitle}";
            }

            await _discord.RefreshAsync(_applicationId, _classId, snapshot);
            DiscordStateText.Text = _discord.Status;
        }
        catch (Exception exception)
        {
            DiscordStateText.Text = $"Не вдалося оновити статус: {exception.Message}";
        }
        finally
        {
            _refreshInProgress = false;
        }
    }

    private async void SaveApplicationId_Click(object sender, RoutedEventArgs e)
    {
        var applicationId = ApplicationIdTextBox.Text.Trim();
        if (!PresenceSettingsStore.IsValidApplicationId(applicationId))
        {
            DiscordStateText.Text = "Перевір Application ID: він має містити лише цифри.";
            return;
        }

        try
        {
            var classId = ClassComboBox.SelectedValue as string ?? string.Empty;
            await PresenceSettingsStore.SaveSettingsAsync(applicationId, classId);

            _applicationId = applicationId;
            _classId = classId;

            DiscordStateText.Text = "Налаштування збережено. Оновлюю Discord…";
            await RefreshStatusAsync();
        }
        catch (Exception exception)
        {
            DiscordStateText.Text = $"Не вдалося зберегти налаштування: {exception.Message}";
        }
    }

    private void OpenDeveloperPortal(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
