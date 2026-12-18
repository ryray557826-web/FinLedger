using System.Text;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Storage;

namespace FinLedger.Maui;

/// <summary>
/// Builds CSV report files and hands them to the platform share sheet so users
/// can save or send the current report output.
/// </summary>
public static class ReportExportHelper
{
    public static async Task ExportCsvAsync(
        string fileNameWithoutExtension,
        IReadOnlyList<string> headers,
        IEnumerable<IReadOnlyList<object?>> rows,
        string shareTitle)
    {
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(",", headers.Select(Escape)));

        foreach (var row in rows)
            builder.AppendLine(string.Join(",", row.Select(Escape)));

        var safeName = string.Concat(fileNameWithoutExtension.Select(c =>
            Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var path = Path.Combine(FileSystem.CacheDirectory, $"{safeName}.csv");
        await File.WriteAllTextAsync(path, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = shareTitle,
            File = new ShareFile(path, "text/csv")
        });
    }

    private static string Escape(object? value)
    {
        var text = value?.ToString() ?? string.Empty;
        if (text.Contains('"') || text.Contains(',') || text.Contains('\n') || text.Contains('\r'))
            return $"\"{text.Replace("\"", "\"\"")}\"";
        return text;
    }
}
