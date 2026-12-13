using System.Diagnostics;
using System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;

namespace Liserdi.Presence.App;

internal sealed class FirstRunSetupWindow : Window
{
    public FirstRunSetupWindow(bool npcapInstalled, bool desktopRuntimeInstalled)
    {
        Title = "LISERDI Presence — перший запуск";
        Width = 500;
        SizeToContent = SizeToContent.Height;
        MinWidth = 460;
        MaxWidth = 560;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = new WpfMedia.FontFamily("Segoe UI");
        Background = WpfMedia.Brushes.White;

        var content = new WpfControls.StackPanel
        {
            Margin = new Thickness(26)
        };

        content.Children.Add(new WpfControls.TextBlock
        {
            Text = "Ласкаво просимо до LISERDI Presence",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(37, 43, 53)),
            TextWrapping = TextWrapping.Wrap
        });

        content.Children.Add(new WpfControls.TextBlock
        {
            Text = "Програма автоматично визначає активного героя AION 2 та передає вибрану інформацію в Discord Rich Presence.",
            FontSize = 13,
            Margin = new Thickness(0, 9, 0, 18),
            Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(91, 99, 111)),
            TextWrapping = TextWrapping.Wrap
        });

        AddStep(content, "1. Npcap",
            npcapInstalled
                ? "Npcap уже встановлено. Додаткове встановлення не потрібне."
                : "Для автоматичного визначення ігрової сесії потрібно окремо встановити Npcap. Під час встановлення залиш режим WinPcap API-compatible увімкненим.");

        if (!npcapInstalled)
        {
            var downloadButton = new WpfControls.Button
            {
                Content = "Завантажити Npcap",
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 16)
            };
            downloadButton.Click += (_, _) =>
                Process.Start(new ProcessStartInfo("https://npcap.com/#download") { UseShellExecute = true });
            content.Children.Add(downloadButton);
        }

        AddStep(content, "2. .NET 10 Desktop Runtime (x64) — необов’язково",
            desktopRuntimeInstalled
                ? ".NET 10 Desktop Runtime уже встановлений. Наступні оновлення зможуть використовувати компактніший формат."
                : "Програма працюватиме й без нього. Якщо встановити Runtime один раз, наступні оновлення зможуть бути значно меншими — не доведеться щоразу завантажувати весь .NET.");

        if (!desktopRuntimeInstalled)
        {
            var runtimeDownloadButton = new WpfControls.Button
            {
                Content = "Завантажити .NET 10 Desktop Runtime",
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 16)
            };
            runtimeDownloadButton.Click += (_, _) =>
                Process.Start(new ProcessStartInfo("https://dotnet.microsoft.com/en-us/download/dotnet/10.0") { UseShellExecute = true });
            content.Children.Add(runtimeDownloadButton);
        }

        AddStep(content, "3. Discord Desktop",
            "Залиш Discord Desktop запущеним. Application ID уже вбудований у програму — вводити його або створювати власний Discord-застосунок не потрібно.");

        AddStep(content, "4. AION 2",
            "Запусти гру та увійди у світ. Коли героя буде визначено, активність з'явиться у твоєму Discord.");

        content.Children.Add(new WpfControls.TextBlock
        {
            Text = "Після закриття вікна програма продовжує працювати в системному треї. Для повного завершення скористайся пунктом «Вийти» в меню іконки LISERDI Presence.",
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 18),
            Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(112, 119, 130)),
            TextWrapping = TextWrapping.Wrap
        });

        var startButton = new WpfControls.Button
        {
            Content = "Почати користування",
            MinWidth = 170,
            Padding = new Thickness(18, 9, 18, 9),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            IsDefault = true,
            FontWeight = FontWeights.SemiBold
        };
        startButton.Click += (_, _) => DialogResult = true;
        content.Children.Add(startButton);

        Content = content;
    }

    private static void AddStep(WpfControls.Panel parent, string title, string description)
    {
        parent.Children.Add(new WpfControls.TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4),
            Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(37, 43, 53))
        });
        parent.Children.Add(new WpfControls.TextBlock
        {
            Text = description,
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 16),
            Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(91, 99, 111)),
            TextWrapping = TextWrapping.Wrap
        });
    }
}
