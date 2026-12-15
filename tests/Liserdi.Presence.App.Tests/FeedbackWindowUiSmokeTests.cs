using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class FeedbackWindowUiSmokeTests
{
    [Fact]
    public void FeedbackWindowLoadsAnonymousFormOnStaThread()
    {
        Exception? failure = null;
        using var completed = new ManualResetEventSlim();

        var thread = new Thread(() =>
        {
            try
            {
                var application = new App();
                application.InitializeComponent();

                var window = new FeedbackWindow();
                try
                {
                    var categories = window.FindName("CategoryComboBox") as ComboBox
                        ?? throw new InvalidOperationException("CategoryComboBox was not found.");
                    var message = window.FindName("FeedbackMessageTextBox") as TextBox
                        ?? throw new InvalidOperationException("FeedbackMessageTextBox was not found.");
                    var submit = window.FindName("SubmitButton") as Button
                        ?? throw new InvalidOperationException("SubmitButton was not found.");

                    Assert.Equal(3, categories.Items.Count);
                    Assert.Equal(1500, message.MaxLength);
                    Assert.NotNull(submit.Content);

                    window.Measure(new Size(560, 540));
                    window.Arrange(new Rect(0, 0, 560, 540));
                    window.UpdateLayout();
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

        Assert.True(completed.Wait(TimeSpan.FromSeconds(15)), "Feedback UI smoke test timed out.");
        thread.Join();
        Assert.Null(failure);
    }
}
