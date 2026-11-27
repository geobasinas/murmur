using System.Windows;
using System.Windows.Controls;

namespace Murmur.Views;

public partial class SettingRow : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(SettingRow), new PropertyMetadata(""));
    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(SettingRow),
        new PropertyMetadata("", (d, _) => ((SettingRow)d).HasDescription =
            string.IsNullOrEmpty((string)((SettingRow)d).Description)
                ? Visibility.Collapsed : Visibility.Visible));
    public static readonly DependencyProperty RowContentProperty = DependencyProperty.Register(
        nameof(RowContent), typeof(object), typeof(SettingRow), new PropertyMetadata(null));
    public static readonly DependencyProperty HasDescriptionProperty = DependencyProperty.Register(
        nameof(HasDescription), typeof(Visibility), typeof(SettingRow),
        new PropertyMetadata(Visibility.Collapsed));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }
    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }
    public object? RowContent
    {
        get => GetValue(RowContentProperty);
        set => SetValue(RowContentProperty, value);
    }
    public Visibility HasDescription
    {
        get => (Visibility)GetValue(HasDescriptionProperty);
        set => SetValue(HasDescriptionProperty, value);
    }

    public SettingRow() => InitializeComponent();
}
