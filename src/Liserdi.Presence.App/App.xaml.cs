using System.IO;
using System.Windows;
using System.Windows.Threading;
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
        DispatcherUnhandledException += OnDispatcherUnhandledException;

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

    internal static string WriteErrorLog(string context, Exception exception)
    {
        var logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "app-errors.log");

        try
        {
            var directory = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(
                logPath,
                $"[{DateTimeOffset.Now:O}] {context}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
            return logPath;
        }
        catch
        {
            return "не вдалося створити локальний журнал помилок";
        }
    }

    private void OnDispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        var logPath = WriteErrorLog("Unhandled WPF dispatcher exception", e.Exception);
        e.Handled = true;

        MessageBox.Show(
            $"Сталася помилка інтерфейсу. Програма спробувала продовжити роботу.\n\nДеталі: {logPath}\n\n{e.Exception.Message}",
            "LISERDI Presence — помилка інтерфейсу",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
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
