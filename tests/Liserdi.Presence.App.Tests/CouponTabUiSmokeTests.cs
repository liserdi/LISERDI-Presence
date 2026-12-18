using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using PathShape = System.Windows.Shapes.Path;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class CouponTabUiSmokeTests
{
    private static double RelativeLuminance(Color color)
    {
        static double Linearize(byte channel)
        {
            var value = channel / 255d;
            return value <= 0.04045
                ? value / 12.92
                : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linearize(color.R)
            + 0.7152 * Linearize(color.G)
            + 0.0722 * Linearize(color.B);
    }

    private static double ContrastRatio(Color first, Color second)
    {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static void AssertComboBoxUsesActiveTheme(ComboBox combo, App application)
    {
        combo.ApplyTemplate();
        var template = Assert.IsType<ControlTemplate>(combo.Template);
        var selectionPresenter = Assert.IsType<ContentPresenter>(
            template.FindName("SelectionPresenter", combo));
        var popup = Assert.IsType<Popup>(template.FindName("PART_Popup", combo));
        var popupBorder = Assert.IsType<Border>(template.FindName("DropDownBorder", combo));
        var toggle = Assert.IsType<ToggleButton>(template.FindName("DropDownToggle", combo));

        Assert.Same(application.Resources["PrimaryTextBrush"], combo.Foreground);
        Assert.Same(application.Resources["PrimaryTextBrush"], TextElement.GetForeground(selectionPresenter));
        Assert.Same(application.Resources["SurfaceBrush"], combo.Background);
        Assert.Same(application.Resources["SurfaceBrush"], popupBorder.Background);
        Assert.NotNull(popup.PlacementTarget);
        Assert.NotNull(toggle.Template);

        // The toggle must cover the entire closed ComboBox, not only the arrow area.
        // The selection presenter is intentionally transparent to hit testing so
        // clicks on the selected label also reach the toggle.
        Assert.Equal(0, Grid.GetColumn(toggle));
        Assert.Equal(2, Grid.GetColumnSpan(toggle));
        Assert.False(selectionPresenter.IsHitTestVisible);

        var firstItem = Assert.IsType<ComboBoxItem>(combo.Items[0]);
        firstItem.ApplyTemplate();
        var itemTemplate = Assert.IsType<ControlTemplate>(firstItem.Template);
        var itemPresenter = Assert.IsType<ContentPresenter>(
            itemTemplate.FindName("ItemContentPresenter", firstItem));

        Assert.Same(application.Resources["PrimaryTextBrush"], firstItem.Foreground);
        Assert.Same(application.Resources["PrimaryTextBrush"], TextElement.GetForeground(itemPresenter));
    }

    private static void AssertTabIndicatorDoesNotCoverHeader(TabControl tabs)
    {
        var selectedTab = Assert.IsType<TabItem>(tabs.Items[0]);
        selectedTab.ApplyTemplate();

        var template = Assert.IsType<ControlTemplate>(selectedTab.Template);
        var indicator = Assert.IsType<Border>(template.FindName("TabIndicator", selectedTab));
        var header = Assert.IsType<ContentPresenter>(template.FindName("TabHeaderPresenter", selectedTab));

        Assert.Equal(0, Grid.GetColumn(indicator));
        Assert.Equal(1, Grid.GetColumn(header));
        Assert.True(header.Margin.Left >= 6);
    }

    private static void AssertPaletteContrast(ResourceDictionary resources)
    {
        var foregroundKeys = new[]
        {
            "PrimaryTextBrush",
            "SecondaryTextBrush",
            "MutedBrush",
            "AccentBrush",
            "StatusSuccessBrush",
            "StatusErrorBrush",
            "StatusNeutralBrush",
            "StatusPendingBrush"
        };
        var backgroundKeys = new[]
        {
            "WindowBrush",
            "SurfaceBrush",
            "SurfaceSubtleBrush",
            "SidebarBrush"
        };

        foreach (var foregroundKey in foregroundKeys)
        {
            var foreground = Assert.IsType<SolidColorBrush>(resources[foregroundKey]).Color;
            foreach (var backgroundKey in backgroundKeys)
            {
                var background = Assert.IsType<LinearGradientBrush>(resources[backgroundKey]);
                foreach (var stop in background.GradientStops)
                {
                    var ratio = ContrastRatio(foreground, stop.Color);
                    Assert.True(
                        ratio >= 4.5,
                        $"{foregroundKey} has insufficient contrast on {backgroundKey} ({ratio:F2}:1).");
                }
            }
        }

        var buttonText = Assert.IsType<SolidColorBrush>(resources["AccentButtonTextBrush"]).Color;
        var buttonBackground = Assert.IsType<LinearGradientBrush>(resources["AccentButtonBrush"]);
        foreach (var stop in buttonBackground.GradientStops)
        {
            var ratio = ContrastRatio(buttonText, stop.Color);
            Assert.True(
                ratio >= 4.5,
                $"AccentButtonTextBrush has insufficient contrast on AccentButtonBrush ({ratio:F2}:1).");
        }
    }

    [Fact]
    public void CouponCardTemplateCanBeCreatedAndLaidOutOnStaThread()
    {
        Exception? failure = null;
        using var completed = new ManualResetEventSlim();

        var thread = new Thread(() =>
        {
            try
            {
                var application = new App();
                application.InitializeComponent();

                ThemePalette.Apply(application.Resources, ThemePalette.DefaultPresetId);

                SolidColorBrush GetBrush(string key) =>
                    Assert.IsType<SolidColorBrush>(application.Resources[key]);

                Assert.IsType<LinearGradientBrush>(application.Resources["WindowBrush"]);
                Assert.IsType<LinearGradientBrush>(application.Resources["SurfaceBrush"]);
                Assert.IsType<LinearGradientBrush>(application.Resources["SurfaceSubtleBrush"]);
                Assert.IsType<DrawingBrush>(application.Resources["WindowTextureBrush"]);
                Assert.IsType<LinearGradientBrush>(application.Resources["AccentButtonBrush"]);
                Assert.IsType<DropShadowEffect>(application.Resources["PanelShadowEffect"]);
                Assert.IsType<SolidColorBrush>(application.Resources["AccentButtonTextBrush"]);
                Assert.IsType<SolidColorBrush>(application.Resources["StatusSuccessBrush"]);
                Assert.IsType<SolidColorBrush>(application.Resources["StatusErrorBrush"]);
                Assert.IsType<SolidColorBrush>(application.Resources["StatusNeutralBrush"]);
                Assert.IsType<SolidColorBrush>(application.Resources["StatusPendingBrush"]);
                var originalAccentBrush = GetBrush("AccentBrush");
                Assert.Equal(Color.FromRgb(23, 107, 58), originalAccentBrush.Color);
                Assert.Equal(Color.FromRgb(207, 38, 61), GetBrush("HolidayRedBrush").Color);
                Assert.Equal(Color.FromRgb(24, 122, 66), GetBrush("HolidayGreenBrush").Color);
                Assert.Equal(Color.FromRgb(255, 255, 255), GetBrush("HolidayWhiteBrush").Color);

                ThemePalette.Apply(application.Resources, "frosty-winter");
                Assert.Equal(Color.FromRgb(27, 98, 141), GetBrush("AccentBrush").Color);
                Assert.Equal(Color.FromRgb(40, 125, 186), GetBrush("HolidayRedBrush").Color);
                Assert.NotSame(originalAccentBrush, GetBrush("AccentBrush"));
                Assert.Equal(Color.FromRgb(40, 125, 186), Assert.IsType<Color>(application.Resources["HolidayRedGlowColor"]));
                ThemePalette.Apply(application.Resources, "golden-christmas");
                Assert.Equal(Color.FromRgb(128, 80, 24), GetBrush("AccentBrush").Color);
                Assert.Equal(Color.FromRgb(201, 154, 60), GetBrush("HolidayGreenBrush").Color);
                ThemePalette.Apply(application.Resources, "day");
                Assert.Equal(Color.FromRgb(28, 104, 119), GetBrush("AccentBrush").Color);
                ThemePalette.Apply(application.Resources, "night");
                Assert.Equal(Color.FromRgb(120, 216, 197), GetBrush("AccentBrush").Color);
                Assert.Equal(Color.FromRgb(11, 18, 32), Assert.IsType<LinearGradientBrush>(application.Resources["WindowBrush"]).GradientStops[0].Color);
                Assert.Equal(Color.FromRgb(8, 35, 44), GetBrush("AccentButtonTextBrush").Color);
                Assert.Equal(Color.FromRgb(255, 155, 165), GetBrush("StatusErrorBrush").Color);
                Assert.Equal(Color.FromRgb(167, 187, 208), GetBrush("MutedBrush").Color);
                foreach (var preset in new[] { "day", "night", "classic-holiday", "frosty-winter", "golden-christmas" })
                {
                    ThemePalette.Apply(application.Resources, preset);
                    AssertPaletteContrast(application.Resources);
                }
                ThemePalette.Apply(application.Resources, ThemePalette.DefaultPresetId);
                Assert.Equal(Color.FromRgb(23, 107, 58), GetBrush("AccentBrush").Color);

                var window = new MainWindow();
                try
                {
                    var snowCanvas = window.FindName("HolidaySnowCanvas") as Canvas
                        ?? throw new InvalidOperationException("HolidaySnowCanvas was not found.");
                    var garlandCanvas = window.FindName("HolidayGarlandCanvas") as Canvas
                        ?? throw new InvalidOperationException("HolidayGarlandCanvas was not found.");
                    var garlandViewbox = window.FindName("HolidayGarlandViewbox") as Viewbox
                        ?? throw new InvalidOperationException("HolidayGarlandViewbox was not found.");
                    var headerSubtitle = window.FindName("HeaderSubtitleText") as TextBlock
                        ?? throw new InvalidOperationException("HeaderSubtitleText was not found.");
                    var previewSubtitle = window.FindName("DiscordPreviewSubtitleText") as TextBlock
                        ?? throw new InvalidOperationException("DiscordPreviewSubtitleText was not found.");
                    var settingsSubtitle = window.FindName("ActivitySettingsSubtitleText") as TextBlock
                        ?? throw new InvalidOperationException("ActivitySettingsSubtitleText was not found.");
                    var themeSelector = window.FindName("ThemePresetComboBox") as ComboBox
                        ?? throw new InvalidOperationException("ThemePresetComboBox was not found.");
                    Assert.Equal(5, themeSelector.Items.Count);
                    Assert.Equal(188, themeSelector.Width);
                    Assert.Null(window.FindName("ThemeSaveStatusText"));
                    var mainTabs = window.FindName("MainTabs") as TabControl
                        ?? throw new InvalidOperationException("MainTabs was not found.");
                    AssertTabIndicatorDoesNotCoverHeader(mainTabs);

                    foreach (var preset in new[] { "day", "night", "classic-holiday", "frosty-winter", "golden-christmas" })
                    {
                        ThemePalette.Apply(application.Resources, preset);
                        AssertComboBoxUsesActiveTheme(themeSelector, application);
                        Assert.Same(application.Resources["PrimaryTextBrush"], window.Foreground);
                    }

                    ThemePalette.Apply(application.Resources, "night");
                    AssertComboBoxUsesActiveTheme(themeSelector, application);
                    Assert.Same(application.Resources["PrimaryTextBrush"], TextElement.GetForeground(
                        Assert.IsType<ContentPresenter>(
                            themeSelector.Template!.FindName("SelectionPresenter", themeSelector))));
                    ThemePalette.Apply(application.Resources, ThemePalette.DefaultPresetId);

                    ThemePalette.Apply(application.Resources, "frosty-winter");
                    Assert.Same(application.Resources["WindowBrush"], window.Background);
                    ThemePalette.Apply(application.Resources, ThemePalette.DefaultPresetId);
                    Assert.Same(application.Resources["WindowBrush"], window.Background);

                    Assert.False(snowCanvas.IsHitTestVisible);
                    Assert.Equal(24, snowCanvas.Children.Count);
                    Assert.Equal(1.0, snowCanvas.Opacity);
                    var firstSnowflake = Assert.IsType<PathShape>(snowCanvas.Children[0]);
                    Assert.True(firstSnowflake.StrokeThickness >= 1.2);
                    Assert.True(snowCanvas.Resources.Contains("HolidaySnowfallStoryboard"));
                    Assert.False(garlandCanvas.IsHitTestVisible);
                    Assert.Equal(11, garlandCanvas.Children.Count);
                    var garlandWire = Assert.IsType<PathShape>(garlandCanvas.Children[0]);
                    Assert.True(garlandWire.StrokeThickness >= 2.0);
                    Assert.False(garlandViewbox.IsHitTestVisible);
                    Assert.Equal(Stretch.Fill, garlandViewbox.Stretch);
                    Assert.Equal(34, garlandViewbox.Height);
                    Assert.Equal(TextWrapping.Wrap, headerSubtitle.TextWrapping);
                    Assert.Equal(TextWrapping.Wrap, previewSubtitle.TextWrapping);
                    Assert.Equal(TextWrapping.Wrap, settingsSubtitle.TextWrapping);

                    garlandViewbox.Measure(new Size(600, 34));
                    garlandViewbox.Arrange(new Rect(0, 0, 600, 34));
                    garlandViewbox.UpdateLayout();
                    Assert.Equal(600, garlandViewbox.ActualWidth, precision: 1);

                    garlandViewbox.Measure(new Size(900, 34));
                    garlandViewbox.Arrange(new Rect(0, 0, 900, 34));
                    garlandViewbox.UpdateLayout();
                    Assert.Equal(900, garlandViewbox.ActualWidth, precision: 1);

                    var couponItems = window.FindName("CouponItemsControl") as ItemsControl
                        ?? throw new InvalidOperationException("CouponItemsControl was not found.");
                    var couponTab = window.FindName("CouponsTab") as TabItem
                        ?? throw new InvalidOperationException("CouponsTab was not found.");
                    var tabs = window.FindName("MainTabs") as TabControl
                        ?? throw new InvalidOperationException("MainTabs was not found.");
                    var template = couponItems.ItemTemplate
                        ?? throw new InvalidOperationException("Coupon card DataTemplate was not loaded.");

                    var card = new CouponCardViewModel(
                        "TESTCOUPON2026",
                        "Test coupon",
                        "Global",
                        "31.12.2026",
                        DateTimeOffset.UtcNow,
                        ["Test reward ×1"],
                        "Test source",
                        "https://lounge.plaync.com/test");

                    tabs.SelectedItem = couponTab;
                    couponItems.ItemsSource = new[] { card };

                    var templateRoot = template.LoadContent() as FrameworkElement
                        ?? throw new InvalidOperationException("Coupon card template has no visual root.");
                    templateRoot.DataContext = card;
                    templateRoot.Measure(new Size(900, 500));
                    templateRoot.Arrange(new Rect(0, 0, 900, 500));
                    templateRoot.UpdateLayout();

                    window.Measure(new Size(1180, 820));
                    window.Arrange(new Rect(0, 0, 1180, 820));
                    window.UpdateLayout();
                    couponItems.UpdateLayout();

                    var twitchItems = window.FindName("TwitchDropsItemsControl") as ItemsControl
                        ?? throw new InvalidOperationException("TwitchDropsItemsControl was not found.");
                    var twitchTemplate = twitchItems.ItemTemplate
                        ?? throw new InvalidOperationException("Twitch Drops card DataTemplate was not loaded.");
                    var now = DateTimeOffset.UtcNow;
                    var campaign = new TwitchDropCampaign
                    {
                        Id = "smoke-campaign",
                        Title = "Twitch smoke test",
                        CampaignType = "watch",
                        Region = "Global",
                        Description = "Smoke test campaign.",
                        RequiresPaidSubscription = false,
                        IsInGameReward = true,
                        VerifiedAtUtc = now,
                        Rewards = [new TwitchDropReward { Name = "Test reward", Quantity = "×1", WatchMinutes = 30 }],
                        SourceName = "DropScope",
                        SourceUrl = "https://dropscope.games/game/aion-2",
                        OfficialUrl = "https://aion2.plaync.com/en-us/twitchdrops/index"
                    };
                    var twitchCard = new TwitchDropCardViewModel(campaign, now, isSeen: true);
                    twitchItems.ItemsSource = new[] { twitchCard };

                    var twitchTemplateRoot = twitchTemplate.LoadContent() as FrameworkElement
                        ?? throw new InvalidOperationException("Twitch Drops card template has no visual root.");
                    twitchTemplateRoot.DataContext = twitchCard;
                    twitchTemplateRoot.Measure(new Size(900, 500));
                    twitchTemplateRoot.Arrange(new Rect(0, 0, 900, 500));
                    twitchTemplateRoot.UpdateLayout();

                    var twitchDetailsPanel = twitchTemplateRoot.FindName("TwitchDropDetailsPanel") as FrameworkElement
                        ?? throw new InvalidOperationException("TwitchDropDetailsPanel was not found in the Twitch Drops template.");

                    Assert.True(twitchCard.IsSeen);
                    Assert.Equal(Visibility.Collapsed, twitchDetailsPanel.Visibility);

                    twitchCard.IsSeen = false;
                    twitchTemplateRoot.UpdateLayout();
                    Assert.Equal(Visibility.Visible, twitchDetailsPanel.Visibility);

                var feedbackWindow = new FeedbackWindow();
                try
                {
                    var categories = feedbackWindow.FindName("CategoryComboBox") as ComboBox
                        ?? throw new InvalidOperationException("CategoryComboBox was not found.");
                    var feedbackMessage = feedbackWindow.FindName("FeedbackMessageTextBox") as TextBox
                        ?? throw new InvalidOperationException("FeedbackMessageTextBox was not found.");
                    var submitButton = feedbackWindow.FindName("SubmitButton") as Button
                        ?? throw new InvalidOperationException("SubmitButton was not found.");

                    Assert.Equal(3, categories.Items.Count);
                    Assert.Equal(1500, feedbackMessage.MaxLength);
                    Assert.Equal("Надіслати", submitButton.Content);
                    AssertComboBoxUsesActiveTheme(categories, application);
                    ThemePalette.Apply(application.Resources, "night");
                    Assert.Same(application.Resources["AccentButtonTextBrush"], submitButton.Foreground);
                    Assert.Same(application.Resources["AccentButtonBrush"], submitButton.Background);
                    ThemePalette.Apply(application.Resources, ThemePalette.DefaultPresetId);

                    feedbackWindow.Measure(new Size(560, 540));
                    feedbackWindow.Arrange(new Rect(0, 0, 560, 540));
                    feedbackWindow.UpdateLayout();
                }
                finally
                {
                    feedbackWindow.Close();
                }
                }
                finally
                {
                    window.Close();
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                completed.Set();
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(completed.Wait(TimeSpan.FromSeconds(15)), "WPF coupon UI smoke test timed out.");
        thread.Join();
        Assert.Null(failure);
    }
}
