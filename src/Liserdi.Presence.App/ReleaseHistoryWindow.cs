using System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;

namespace Liserdi.Presence.App;

internal sealed class ReleaseHistoryWindow : Window
{
    private ReleaseHistoryWindow(IReadOnlyList<AppReleaseHistoryItem> history)
    {
        Title = "LISERDI Presence — історія змін";
        Width = 520;
        Height = 620;
        MinWidth = 460;
        MinHeight = 420;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = true;
        FontFamily = new WpfMedia.FontFamily("Segoe UI");
        Background = WpfMedia.Brushes.White;

        var root = new WpfControls.Grid
        {
            Margin = new Thickness(22)
        };
        root.RowDefinitions.Add(new WpfControls.RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new WpfControls.RowDefinition { Height = GridLength.Auto });

        var heading = new WpfControls.StackPanel
        {
            Margin = new Thickness(0, 0, 0, 16)
        };
        heading.Children.Add(new WpfControls.TextBlock
        {
            Text = "Історія змін",
            FontSize = 21,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(36, 41, 56)
        });
        heading.Children.Add(new WpfControls.TextBlock
        {
            Text = "Останні п’ять релізів із різними списками змін.",
            FontSize = 12,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = Brush(107, 114, 128)
        });
        root.Children.Add(heading);

        var list = new WpfControls.StackPanel();
        if (history.Count == 0)
        {
            list.Children.Add(new WpfControls.TextBlock
            {
                Text = "Опублікованих релізів поки не знайдено.",
                FontSize = 13,
                Foreground = Brush(107, 114, 128),
                Margin = new Thickness(0, 12, 0, 0)
            });
        }
        else
        {
            foreach (var item in history)
            {
                var card = new WpfControls.Border
                {
                    Background = Brush(248, 248, 252),
                    BorderBrush = Brush(230, 229, 239),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(14),
                    Margin = new Thickness(0, 0, 0, 10)
                };

                var content = new WpfControls.StackPanel();
                var header = new WpfControls.Grid();
                header.ColumnDefinitions.Add(new WpfControls.ColumnDefinition());
                header.ColumnDefinitions.Add(new WpfControls.ColumnDefinition
                {
                    Width = GridLength.Auto
                });

                header.Children.Add(new WpfControls.TextBlock
                {
                    Text = $"v{item.Version.Major}.{item.Version.Minor}.{item.Version.Build}",
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brush(98, 82, 232)
                });

                var date = new WpfControls.TextBlock
                {
                    Text = item.PublishedAtUtc.ToLocalTime().ToString("dd.MM.yyyy"),
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Brush(133, 143, 160)
                };
                WpfControls.Grid.SetColumn(date, 1);
                header.Children.Add(date);
                content.Children.Add(header);
                content.Children.Add(new WpfControls.TextBlock
                {
                    Text = item.ReleaseNotes,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brush(80, 89, 107),
                    Margin = new Thickness(0, 8, 0, 0)
                });

                card.Child = content;
                list.Children.Add(card);
            }
        }

        var scroll = new WpfControls.ScrollViewer
        {
            VerticalScrollBarVisibility = WpfControls.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = WpfControls.ScrollBarVisibility.Disabled,
            Content = list
        };
        WpfControls.Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var footer = new WpfControls.StackPanel
        {
            Orientation = WpfControls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        var closeButton = new WpfControls.Button
        {
            Content = "Закрити",
            MinWidth = 100,
            Padding = new Thickness(14, 8, 14, 8),
            IsDefault = true,
            IsCancel = true
        };
        closeButton.Click += (_, _) => Close();
        footer.Children.Add(closeButton);
        WpfControls.Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
    }

    public static void ShowHistory(IReadOnlyList<AppReleaseHistoryItem> history, Window? owner)
    {
        var window = new ReleaseHistoryWindow(history);
        if (owner is { IsVisible: true })
        {
            window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        window.ShowDialog();
    }

    private static WpfMedia.SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(red, green, blue));
    }
}
