using System.Security.Cryptography;
using System.Text;

namespace FinLedger.Desktop.Services;

/// <summary>
/// Stores the MonsterASP cloud connection string outside of source control.
/// The value is protected with Windows DPAPI (CurrentUser scope) and written to
/// %LocalAppData%\FinLedger\cloud.dpapi. A non-empty FINLEDGER_CLOUD_CONN
/// environment variable always takes precedence, which is useful for CI and
/// locked-down deployment machines.
/// </summary>
public static class CloudSecretStore
{
    public const string EnvironmentVariable = "FINLEDGER_CLOUD_CONN";

    public static string StorePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FinLedger",
            "cloud.dpapi");

    public static bool HasStoredSecret => File.Exists(StorePath);

    /// <summary>Returns the configured connection string, or an empty string.</summary>
    public static string Read()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            return fromEnvironment.Trim();

        try
        {
            if (!File.Exists(StorePath))
                return string.Empty;

            var protectedBytes = File.ReadAllBytes(StorePath);
            var plainBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException)
        {
            return string.Empty;
        }
        catch (IOException)
        {
            return string.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Saves the connection string with DPAPI. Saving an empty value removes the
    /// stored secret. If an environment override is active the environment value
    /// remains authoritative; the stored copy is still updated for future runs.
    /// </summary>
    public static void Save(string? connectionString)
    {
        var trimmed = connectionString?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            Delete();
            return;
        }

        var directory = Path.GetDirectoryName(StorePath)!;
        Directory.CreateDirectory(directory);

        var plainBytes = Encoding.UTF8.GetBytes(trimmed);
        var protectedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(StorePath, protectedBytes);
    }

    public static void Delete()
    {
        try
        {
            if (File.Exists(StorePath))
                File.Delete(StorePath);
        }
        catch (IOException)
        {
            // Best-effort cleanup; a locked file will be replaced on the next save.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup.
        }
    }
}
