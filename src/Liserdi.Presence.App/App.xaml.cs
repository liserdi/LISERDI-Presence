using System.Windows;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;

namespace Liserdi.Presence.App;

public partial class App : Application
{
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

        var window = new MainWindow(startInTray);
        MainWindow = window;
        window.Show();
    }
}
