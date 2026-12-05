
using System.Windows;

namespace RestaurantOS.Controls;

public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog(
        string title,
        string context,
        string message,
        string confirmText,
        string cancelText,
        string warning = "This action cannot be undone.")
    {
        InitializeComponent();

        Title = title;

        DialogTitleText.Text = title;

        DialogContextText.Text = context;

        DialogMessageText.Text = message;

        DialogWarningText.Text = warning;

        ConfirmButton.Content = confirmText;

        KeepButton.Content = cancelText;

        DialogContextText.Visibility =
            string.IsNullOrWhiteSpace(context)
                ? Visibility.Collapsed
                : Visibility.Visible;

        DialogWarningText.Visibility =
            string.IsNullOrWhiteSpace(warning)
                ? Visibility.Collapsed
                : Visibility.Visible;

        Loaded += (_, _) => KeepButton.Focus();
    }

    private void ConfirmButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        DialogResult = true;
    }

    public static bool Confirm(
        Window? owner,
        string title,
        string context,
        string message,
        string confirmText,
        string cancelText,
        string warning = "This action cannot be undone.")
    {
        var dialog = new ConfirmationDialog(
            title,
            context,
            message,
            confirmText,
            cancelText,
            warning
        );

        if (owner != null)
        {
            dialog.Owner = owner;
            dialog.Topmost = owner.Topmost;
        }
        else
        {
            dialog.WindowStartupLocation =
                WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true;
    }
}
