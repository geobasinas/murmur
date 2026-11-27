using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Murmur.Core;

namespace Murmur.Views;

public partial class OnboardingPage : UserControl
{
    public event Action? Connected;
    public event Action? Skipped;

    public OnboardingPage()
    {
        InitializeComponent();
        EndpointBox.Text = App.Settings.Endpoint;
        SecretBox.Password = CredentialStore.Get() ?? "";
    }

    void OnHelp(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(
            "https://developers.cloudflare.com/workers/get-started/guide/")
        { UseShellExecute = true });

    void OnSkip(object sender, RoutedEventArgs e) => Skipped?.Invoke();

    void OnConnect(object sender, RoutedEventArgs e) =>
        _ = Connect(EndpointBox.Text.Trim(), SecretBox.Password);

    public async Task Connect(string endpoint, string secret)
    {
        ConnectBtn.IsEnabled = false;
        ConnectBtn.Content = "Connecting…";
        ErrorLine.Visibility = Visibility.Collapsed;

        var r = await WorkerClient.TestAsync(endpoint, secret, CancellationToken.None);
        App.Controller.Connection.Update(r);

        ConnectBtn.IsEnabled = true;
        ConnectBtn.Content = "Connect";

        if (r is TestResult.Ok)
        {
            App.Settings.Endpoint = endpoint;
            CredentialStore.Set(secret);
            Connected?.Invoke();
            return;
        }

        ErrorLine.Text = r switch
        {
            TestResult.Unauthorized => "Wrong secret",
            TestResult.Unreachable => "Unreachable",
            TestResult.Failed f => $"Error {f.StatusCode}",
            _ => "Something went wrong",
        };
        ErrorLine.Visibility = Visibility.Visible;
    }
}
