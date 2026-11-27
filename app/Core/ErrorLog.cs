namespace Murmur.Core;

public static class ErrorLog
{
    static readonly object Gate = new();

    public static string Path => System.IO.Path.Combine(AppPaths.DataDir, "error.log");

    public static void Line(string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                File.AppendAllText(Path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {msg}\n");
            }
        }
        catch { }
    }

    public static void Write(Exception e)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                File.AppendAllText(Path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e}\n\n");
            }
        }
        catch { }
    }
}
