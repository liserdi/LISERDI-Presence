using System.IO;
using System.Windows;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;

namespace Liserdi.Presence.App;

public partial class App : Application
{
    private const string InstanceMutexName = @"Local\LISERDI.Presence.Instance";
    private const string ActivateEventName = @"Local\LISERDI.Presence.Activate";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _activateRegistration;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (SelfUpdateInstaller.IsApplyCommand(e.Args))
        {
            try
            {
                await SelfUpdateInstaller.ApplyAsync(e.Args);
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    $"Не вдалося встановити оновлення. Стара версія залишилася на місці.\n\n{exception.Message}",
                    "LISERDI Presence — помилка оновлення",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }

            Shutdown();
            return;
        }

        var startInTray = e.Args.Any(argument =>
            string.Equals(argument, "--background", StringComparison.OrdinalIgnoreCase));

        if (!TryBecomeSingleInstance(startInTray))
        {
            Shutdown();
            return;
        }

        SelfUpdateInstaller.CleanupStagedFiles();

        var window = new MainWindow(startInTray);
        MainWindow = window;
        window.Show();

        if (_activateEvent is not null)
        {
            _activateRegistration = ThreadPool.RegisterWaitForSingleObject(
                _activateEvent,
                (_, _) => Dispatcher.BeginInvoke(new Action(window.ActivateFromSecondLaunch)),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _activateRegistration?.Unregister(null);
        _activateEvent?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private bool TryBecomeSingleInstance(bool startInTray)
    {
        try
        {
            _instanceMutex = new Mutex(initiallyOwned: false, InstanceMutexName, out var createdNew);
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);

            if (createdNew)
            {
                return true;
            }

            // A manual second launch brings the running window forward.
            if (!startInTray)
            {
                _activateEvent.Set();
            }

            return false;
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            // An elevated copy already owns the names.
            return false;
        }
    }
}
