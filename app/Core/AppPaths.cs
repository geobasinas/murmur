namespace Murmur.Core;

public static class AppPaths
{
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Murmur");
    public static string ClipsDir { get; } = Path.Combine(DataDir, "clips");
    public static string SettingsFile { get; } = Path.Combine(DataDir, "settings.json");
    public static string HistoryFile { get; } = Path.Combine(DataDir, "history.json");
}
