using System.Windows;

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

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
