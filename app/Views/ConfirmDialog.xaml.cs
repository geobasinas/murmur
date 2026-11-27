using System.Windows;

namespace Murmur.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string body, string confirmText)
    {
        InitializeComponent();
        TitleText.Text = title;
        BodyText.Text = body;
        ConfirmBtn.Content = confirmText;
    }

    void OnConfirm(object s, RoutedEventArgs e) { DialogResult = true; Close(); }
    void OnCancel(object s, RoutedEventArgs e) { DialogResult = false; Close(); }
}
