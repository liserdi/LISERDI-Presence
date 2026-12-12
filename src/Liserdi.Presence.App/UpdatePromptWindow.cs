using System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;

namespace Liserdi.Presence.App;

internal sealed class UpdatePromptWindow : Window
{
    private UpdatePromptWindow(Version version)
    {
        Title = "LISERDI Presence — доступне оновлення";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        MinHeight = 190;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        Topmost = true;
        FontFamily = new WpfMedia.FontFamily("Segoe UI");
        Background = WpfMedia.Brushes.White;

        var content = new WpfControls.StackPanel
        {
            Margin = new Thickness(24)
        };

        content.Children.Add(new WpfControls.TextBlock
        {
            Text = $"Доступна нова версія {version}",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(37, 43, 53)),
            TextWrapping = TextWrapping.Wrap
        });

        content.Children.Add(new WpfControls.TextBlock
        {
            Text = "Завантажити та встановити оновлення зараз? Після перевірки файлу програма закриється, оновиться й запуститься знову.",
            FontSize = 13,
            Margin = new Thickness(0, 10, 0, 20),
            Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(91, 99, 111)),
            TextWrapping = TextWrapping.Wrap
        });

        var buttons = new WpfControls.StackPanel
        {
            Orientation = WpfControls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };

        var laterButton = new WpfControls.Button
        {
            Content = "Пізніше",
            MinWidth = 100,
            Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(0, 0, 9, 0),
            IsCancel = true
        };
        laterButton.Click += (_, _) => DialogResult = false;

        var downloadButton = new WpfControls.Button
        {
            Content = "Так, завантажити",
            MinWidth = 150,
            Padding = new Thickness(14, 8, 14, 8),
            IsDefault = true,
            FontWeight = FontWeights.SemiBold
        };
        downloadButton.Click += (_, _) => DialogResult = true;

        buttons.Children.Add(laterButton);
        buttons.Children.Add(downloadButton);
        content.Children.Add(buttons);
        Content = content;
    }

    public static bool Confirm(Version version, Window? owner)
    {
        var dialog = new UpdatePromptWindow(version);
        if (owner is { IsVisible: true })
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.Topmost = false;
        }

        return dialog.ShowDialog() == true;
    }
}
