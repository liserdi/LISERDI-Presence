using System.Windows;
using System.Windows.Threading;
using Liserdi.Presence.Core.Models;
using Liserdi.Presence.Core.Services;

namespace Liserdi.Presence.App;

public partial class MainWindow : Window
{
    private readonly IGameProcessDetector _detector = new ProcessGameDetector();
    private readonly DispatcherTimer _timer;

    public MainWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += OnTimerTick;
        Loaded += (_, _) =>
        {
            RefreshStatus();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    private void OnTimerTick(object? sender, EventArgs e) => RefreshStatus();

    private void RefreshStatus()
    {
        var snapshot = _detector.GetSnapshot(GameDefinition.Aion2, DateTimeOffset.Now);
        if (!snapshot.IsRunning || snapshot.StartedAt is null)
        {
            GameStateText.Text = "Гру не запущено. Очікую AION2.exe…";
            SessionTimeText.Text = string.Empty;
            return;
        }

        GameStateText.Text = $"Гра запущена · PID {snapshot.ProcessId}";
        var elapsed = DateTimeOffset.Now - snapshot.StartedAt.Value;
        var totalHours = (long)Math.Floor(elapsed.TotalHours);
        SessionTimeText.Text = $"Сесія: {totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
    }
}
