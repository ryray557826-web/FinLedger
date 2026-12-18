using System.Text;

namespace FinLedger.Application.Services;

/// <summary>
/// Lightweight file logger used by the desktop bootstrapper and the persistence
/// helpers. Logs are written to a <c>logs</c> folder beside the executable and
/// automatically fall back to the per-user application data directory when the
/// install location is read-only.
/// </summary>
public static class AppLogger
{
    private static readonly object Gate = new();
    private static string? _resolvedDirectory;

    public static string LogDirectory => _resolvedDirectory ??= ResolveDirectory();

    public static string CurrentLogFile =>
        Path.Combine(LogDirectory, $"finledger-{DateTime.Now:yyyy-MM-dd}.log");

    public static string LogError(Exception exception, string context = "Application")
    {
        var builder = new StringBuilder();
        builder.AppendLine($"[{DateTime.Now:O}] ERROR [{context}] {exception.GetType().FullName}: {exception.Message}");
        builder.AppendLine(exception.ToString());
        builder.AppendLine(new string('-', 100));
        return Write(builder.ToString());
    }

    public static string LogWarning(string message, string context = "Application")
        => Write($"[{DateTime.Now:O}] WARN  [{context}] {message}{Environment.NewLine}");

    public static string LogInfo(string message, string context = "Application")
        => Write($"[{DateTime.Now:O}] INFO  [{context}] {message}{Environment.NewLine}");

    private static string Write(string content)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                var path = CurrentLogFile;
                File.AppendAllText(path, content);
                return path;
            }
            catch
            {
                // Logging must never break the calling workflow.
                return string.Empty;
            }
        }
    }

    private static string ResolveDirectory()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "logs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FinLedger", "logs")
        };

        foreach (var candidate in candidates)
        {
            try
            {
                Directory.CreateDirectory(candidate);
                var probe = Path.Combine(candidate, ".write-test");
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                return candidate;
            }
            catch
            {
                // Try the next location.
            }
        }

        return candidates[^1];
    }
}
