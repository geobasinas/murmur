using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Murmur.ViewModels;

namespace Murmur.Views;

public partial class HistoryPage : UserControl
{
    public HistoryPage()
    {
        InitializeComponent();
        DataContext = new HistoryViewModel(App.History, App.Settings, App.Controller.Connection);
    }

    void Row_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is EntryViewModel vm)
            vm.ToggleExpandCommand.Execute(null);
    }

    void Row_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is EntryViewModel vm) vm.MouseOver = true;
    }

    void Row_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is EntryViewModel vm) vm.MouseOver = false;
    }

    DateTime _menuClosedAt;
    ContextMenu? _openMenu;

    static FrameworkElement? RowOf(DependencyObject d)
    {
        while (d != null && !(d is FrameworkElement { Name: "Row" })) d = VisualTreeHelper.GetParent(d);
        return d as FrameworkElement;
    }

    void More_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.DataContext is not EntryViewModel vm) return;
        // the click that dismissed the menu shouldn't reopen it
        if (_openMenu != null) { _openMenu.IsOpen = false; return; }
        if ((DateTime.UtcNow - _menuClosedAt).TotalMilliseconds < 250) return;
        var row = RowOf(b);
        var res = Application.Current.Resources;
        var menu = new ContextMenu { Style = (Style)res["TrayContextMenu"], MinWidth = 150 };
        void Add(string header, string icon, System.Windows.Input.ICommand cmd, bool danger = false)
        {
            var path = new System.Windows.Shapes.Path
            {
                Style = (Style)res["Icon14"],
                Data = (Geometry)res[icon],
                Width = 13, Height = 13,
                Margin = new Thickness(0, 0, 10, 0),
            };
            var text = new TextBlock { Text = header, VerticalAlignment = VerticalAlignment.Center };
            if (danger)
            {
                path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Danger");
                text.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            }
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(path);
            panel.Children.Add(text);
            menu.Items.Add(new MenuItem { Header = panel, Style = (Style)res["TrayMenuItem"], Command = cmd });
        }
        Add("Copy", "IcoCopy", vm.CopyCommand);
        if (vm.HasClip) Add("Play clip", "IcoPlay", vm.PlayClipCommand);
        Add("Delete", "IcoTrash", vm.DeleteCommand, danger: true);

        menu.PlacementTarget = b;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = (popup, target, _) => new[]
        {
            new System.Windows.Controls.Primitives.CustomPopupPlacement(
                new Point(target.Width - popup.Width + 8, target.Height - 4),
                System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),
        };
        var slide = new TranslateTransform(0, -4);
        menu.RenderTransform = slide;
        menu.Opened += (_, _) =>
        {
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(140);
            menu.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, d) { EasingFunction = ease });
            slide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(-4, 0, d) { EasingFunction = ease });
        };
        menu.Closed += (_, _) =>
        {
            if (_openMenu != menu) return;
            _openMenu = null;
            _menuClosedAt = DateTime.UtcNow;
            if (row != null)
            {
                var p = System.Windows.Input.Mouse.GetPosition(row);
                vm.MouseOver = p.X >= 0 && p.Y >= 0 && p.X < row.ActualWidth && p.Y < row.ActualHeight;
            }
            vm.MenuOpen = false;
        };
        _openMenu = menu;
        vm.MenuOpen = true;
        menu.IsOpen = true;
        e.Handled = true;
    }
}
