using System.Windows;
using Murmur.Core;
using Murmur.ViewModels;

namespace Murmur.Views;

public partial class MainWindow : Window
{
    readonly MainViewModel _vm;
    readonly HistoryPage _historyPage;
    readonly SettingsPage _settingsPage;

    public MainWindow()
    {
        _vm = new MainViewModel(App.Settings, App.History, App.Controller.Connection);
        _historyPage = new HistoryPage();
        _settingsPage = new SettingsPage();

        InitializeComponent();
        DataContext = _vm;
        PageHost.Content = _historyPage;
        PageTitle.Text = "History";

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.NavIndex))
                SyncNav();
        };
        SyncNav();
        _vm.UpdateOnboarding();

        SearchBox.DataContext = _historyPage.DataContext;
        SearchBox.SetBinding(System.Windows.Controls.TextBox.TextProperty,
            new System.Windows.Data.Binding("Search")
            { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged });

        Onboarding.Connected += OnOnboarded;
        Onboarding.Skipped += OnOnboarded;

        SourceInitialized += (_, _) =>
            ThemeManager.ApplyWindowChrome(this, App.Themes.IsDark);
        App.Themes.Changed += dark => ThemeManager.ApplyWindowChrome(this, dark);

        StateChanged += (_, _) =>
        {
            // pad content by the frame thickness when maximized
            Root.Padding = WindowState == WindowState.Maximized
                ? new Thickness(7) : new Thickness(0);
        };
    }

    bool _syncingNav;

    void SyncNav()
    {
        _syncingNav = true;
        NavTop.SelectedIndex = _vm.NavIndex == 0 ? 0 : -1;
        NavBottom.SelectedIndex = _vm.NavIndex == 1 ? 0 : -1;
        _syncingNav = false;
        var settings = _vm.NavIndex == 1;
        PageHost.Content = settings ? _settingsPage : _historyPage;
        PageTitle.Text = settings ? "Settings" : "History";
    }

    void OnNavSelect(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_syncingNav) return;
        if (sender == NavTop && NavTop.SelectedIndex >= 0)
            _vm.NavIndex = 0;
        else if (sender == NavBottom && NavBottom.SelectedIndex >= 0)
            _vm.NavIndex = 1;
    }

    void OnOnboarded() => _vm.UpdateOnboarding();

    public OnboardingPage Onboard => Onboarding;

    public void ShowPage(MainPage page, int settingsTab = 0)
    {
        _vm.UpdateOnboarding();
        _vm.NavIndex = page == MainPage.Settings ? 1 : 0;
        if (page == MainPage.Settings && settingsTab > 0)
        {
            // ensure the settings page is current before selecting the tab
            PageHost.Content = _settingsPage;
            PageTitle.Text = "Settings";
            ((SettingsViewModel)_settingsPage.DataContext).TabIndex = settingsTab;
        }
        else if (page == MainPage.Settings)
        {
            PageHost.Content = _settingsPage;
            PageTitle.Text = "Settings";
        }
        else
        {
            PageHost.Content = _historyPage;
            PageTitle.Text = "History";
        }
    }

    void OnMinimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void OnMaximize(object s, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal : WindowState.Maximized;
    void OnClose(object s, RoutedEventArgs e) => Close();
}
