using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class CouponTabUiSmokeTests
{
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

                var window = new MainWindow();
                try
                {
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
