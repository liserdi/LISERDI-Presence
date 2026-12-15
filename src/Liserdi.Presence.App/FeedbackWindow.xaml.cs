using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using MessageBox = System.Windows.MessageBox;

namespace Liserdi.Presence.App;

public partial class FeedbackWindow : Window
{
    private readonly FeedbackSubmissionService _submissionService = new();
    private bool _isSubmitting;

    public FeedbackWindow()
    {
        InitializeComponent();

        if (!_submissionService.IsConfigured)
        {
            FeedbackStatusText.Text =
                "Надсилання буде доступне після налаштування каналу та наступного оновлення програми.";
            SubmitButton.IsEnabled = false;
        }
        else
        {
            FeedbackStatusText.Text =
                "Додаються лише категорія, текст повідомлення та версія програми. Ігрові й особисті дані не надсилаються.";
        }
    }

    private async void Submit_Click(object sender, RoutedEventArgs e)
    {
        if (_isSubmitting)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(FeedbackMessageTextBox.Text))
        {
            FeedbackStatusText.Text = "Напиши коротко, що саме хочеш повідомити.";
            FeedbackMessageTextBox.Focus();
            return;
        }

        var selected = CategoryComboBox.SelectedItem as ComboBoxItem;
        var category = selected?.Tag?.ToString() switch
        {
            "Bug" => FeedbackCategory.Bug,
            "Suggestion" => FeedbackCategory.Suggestion,
            "Other" => FeedbackCategory.Other,
            _ => (FeedbackCategory?)null
        };

        if (category is null)
        {
            FeedbackStatusText.Text = "Обери тип повідомлення.";
            return;
        }

        _isSubmitting = true;
        SubmitButton.IsEnabled = false;
        SubmitButton.Content = "Надсилаю…";

        try
        {
            await _submissionService.SendAsync(
                category.Value,
                FeedbackMessageTextBox.Text,
                AppUpdateService.CurrentVersionLabel,
                CancellationToken.None);

            MessageBox.Show(
                this,
                "Дякуємо! Повідомлення надіслано.",
                "LISERDI Presence",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            DialogResult = true;
        }
        catch (InvalidOperationException exception)
        {
            FeedbackStatusText.Text = exception.Message;
        }
        catch (HttpRequestException)
        {
            FeedbackStatusText.Text = "Не вдалося з’єднатися з Discord. Перевір підключення до інтернету.";
        }
        catch (OperationCanceledException)
        {
            FeedbackStatusText.Text = "Час очікування відповіді Discord вичерпано. Спробуй ще раз.";
        }
        catch (Exception)
        {
            FeedbackStatusText.Text = "Не вдалося надіслати повідомлення. Спробуй ще раз пізніше.";
        }
        finally
        {
            _isSubmitting = false;
            if (IsVisible)
            {
                SubmitButton.IsEnabled = true;
                SubmitButton.Content = "Надіслати";
            }
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
