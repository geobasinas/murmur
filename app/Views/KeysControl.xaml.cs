using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace Murmur.Views;

public partial class KeysControl : UserControl
{
    public static readonly DependencyProperty PartsProperty = DependencyProperty.Register(
        nameof(Parts), typeof(IEnumerable), typeof(KeysControl),
        new PropertyMetadata(null, (d, _) =>
            ((KeysControl)d).Items.ItemsSource = d.GetValue(PartsProperty) as IEnumerable));

    public IEnumerable? Parts
    {
        get => (IEnumerable?)GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    public KeysControl() => InitializeComponent();
}
