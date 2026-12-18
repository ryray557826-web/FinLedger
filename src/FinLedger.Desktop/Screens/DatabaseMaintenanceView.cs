using System.Drawing;
using System.Windows.Forms;
using FinLedger.Application.Services;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;

namespace FinLedger.Desktop.Screens;

/// <summary>
/// SuperAdmin maintenance console for SQL Server backup/restore and full-ledger
/// JSON/Excel archives. Every backup, restore and archive action is audited.
/// </summary>
public class DatabaseMaintenanceView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly Label _lblEngine;
    private readonly Label _lblDatabase;
    private readonly Label _lblServer;
    private readonly Label _lblLogs;
    private readonly Label _lblStatus;

    public DatabaseMaintenanceView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory;
        _actor = actor;
        _p = p;

        Dock = DockStyle.Fill;
        BackColor = p.Canvas;

        var bar = new FlowLayoutPanel
        {
            BackColor = Color.Transparent,
            Padding = new Padding(0, 4, 0, 0),
            WrapContents = false
        };

        var btnBackup = UiFactory.Button("Backup Database", Theme.ElectricBlue, Color.White, 150);
        btnBackup.IconKind = VectorIconKind.Shield;
        var btnRestore = UiFactory.Button("Restore Database", Theme.StatusWarning, Color.Black, 150);
        btnRestore.IconKind = VectorIconKind.Refresh;
        var btnJson = UiFactory.OutlineButton("Export Ledger JSON", p, 160);
        btnJson.IconKind = VectorIconKind.Document;
        var btnExcel = UiFactory.OutlineButton("Export Ledger Excel", p, 160);
        btnExcel.IconKind = VectorIconKind.Chart;
        var btnLogs = UiFactory.OutlineButton("Open Log Folder", p, 140);
        btnLogs.IconKind = VectorIconKind.Book;
        bar.Controls.AddRange(new Control[] { btnBackup, btnRestore, btnJson, btnExcel, btnLogs });

        _lblEngine = InfoLabel(p, new Point(4, 18), 12f, true);
        _lblDatabase = InfoLabel(p, new Point(4, 48), 10f, false);
        _lblServer = InfoLabel(p, new Point(4, 74), 10f, false);
        _lblLogs = InfoLabel(p, new Point(4, 100), 10f, false);
        _lblStatus = InfoLabel(p, new Point(4, 142), 9.5f, false);
        _lblStatus.ForeColor = p.TextSecondary;

        var infoPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        infoPanel.Controls.AddRange(new Control[]
        {
            _lblEngine, _lblDatabase, _lblServer, _lblLogs, _lblStatus
        });

        btnBackup.Click += async (_, _) => await BackupAsync();
        btnRestore.Click += async (_, _) => await RestoreAsync();
        btnJson.Click += async (_, _) => await ExportJsonAsync();
        btnExcel.Click += async (_, _) => await ExportExcelAsync();
        btnLogs.Click += (_, _) => OpenLogFolder();

        Controls.Add(UiFactory.WrapInContentCard(
            p,
            "Database Backup, Restore & Full-Ledger Archive",
            VectorIconKind.Sliders,
            bar,
            infoPanel));

        Load += async (_, _) => await LoadInfoAsync();
    }

    private async Task LoadInfoAsync()
    {
        try
        {
            await using var db = _dbFactory();
            var info = new DatabaseMaintenanceService(db).GetInfo();
            _lblEngine.Text = $"Engine: {info.Engine}   •   Provider: {info.Provider}";
            _lblDatabase.Text = $"Database: {info.DatabaseName}";
            _lblServer.Text = $"Server / File: {info.ServerOrFile}";
            _lblLogs.Text = $"Error logs: {AppLogger.LogDirectory}";
            _lblStatus.Text = "Use Backup before upgrades, and Restore only from a verified .bak file. The application must be restarted after a restore.";
        }
        catch (Exception ex)
        {
            AppLogger.LogError(ex, "DatabaseMaintenance.LoadInfo");
            _lblStatus.Text = "Unable to read database information. See logs for details.";
        }
    }

    private async Task BackupAsync()
    {
        await using var db = _dbFactory();
        var service = new DatabaseMaintenanceService(db);
        var info = service.GetInfo();
        var backupDirectory = Path.Combine(AppContext.BaseDirectory, "backups");
        Directory.CreateDirectory(backupDirectory);

        using var dialog = new SaveFileDialog
        {
            Title = "Save Database Backup",
            Filter = info.Engine == "SQLite" ? "SQLite database|*.db" : "SQL Server backup|*.bak",
            InitialDirectory = backupDirectory,
            FileName = service.GetDefaultBackupFileName(),
            OverwritePrompt = true
        };
        if (dialog.ShowDialog() != DialogResult.OK)
            return;

        if (!UiFactory.Confirm(
                "Confirm Database Backup",
                $"Create a backup of {info.DatabaseName} at:\n{dialog.FileName}?"))
            return;

        try
        {
            await service.BackupAsync(_actor.UserID, dialog.FileName);
            _lblStatus.Text = $"Backup completed: {dialog.FileName}";
            UiFactory.Info($"Database backup saved to:\n{dialog.FileName}");
        }
        catch (Exception ex)
        {
            HandleFailure(ex, "Database backup failed");
        }
    }

    private async Task RestoreAsync()
    {
        await using var db = _dbFactory();
        var service = new DatabaseMaintenanceService(db);
        var info = service.GetInfo();

        using var dialog = new OpenFileDialog
        {
            Title = "Select Database Backup",
            Filter = info.Engine == "SQLite" ? "SQLite database|*.db|All files|*.*" : "SQL Server backup|*.bak|All files|*.*",
            InitialDirectory = Path.Combine(AppContext.BaseDirectory, "backups"),
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != DialogResult.OK)
            return;

        if (!UiFactory.Confirm(
                "Confirm Database Restore",
                $"Restoring will replace the current {info.DatabaseName} database with:\n{dialog.FileName}\n\nContinue?"))
            return;

        if (!UiFactory.Confirm(
                "Final Restore Warning",
                "This operation cannot be undone. Close other FinLedger windows before continuing. Restore now?"))
            return;

        try
        {
            await service.RestoreAsync(_actor.UserID, dialog.FileName);
            _lblStatus.Text = $"Restore completed: {dialog.FileName}. Restart FinLedger now.";
            UiFactory.Info("Database restore completed successfully.\n\nRestart FinLedger before signing in again.");
        }
        catch (Exception ex)
        {
            HandleFailure(ex, "Database restore failed");
        }
    }

    private async Task ExportJsonAsync()
    {
        await using var db = _dbFactory();
        var service = new DatabaseMaintenanceService(db);
        using var dialog = new SaveFileDialog
        {
            Title = "Export Full Ledger Archive (JSON)",
            Filter = "JSON archive|*.json",
            FileName = $"FinLedger_FullLedger_{DateTime.Now:yyyyMMdd_HHmmss}.json",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog() != DialogResult.OK)
            return;

        try
        {
            await service.ExportArchiveAsync(
                _actor.UserID, _actor.FullName, "JSON", dialog.FileName,
                ArchiveExportService.ExportJson);
            _lblStatus.Text = $"Full ledger JSON exported: {dialog.FileName}";
            UiFactory.Info($"Full ledger JSON archive saved to:\n{dialog.FileName}");
        }
        catch (Exception ex)
        {
            HandleFailure(ex, "JSON archive export failed");
        }
    }

    private async Task ExportExcelAsync()
    {
        await using var db = _dbFactory();
        var service = new DatabaseMaintenanceService(db);
        using var dialog = new SaveFileDialog
        {
            Title = "Export Full Ledger Archive (Excel)",
            Filter = "Excel workbook|*.xlsx",
            FileName = $"FinLedger_FullLedger_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog() != DialogResult.OK)
            return;

        try
        {
            await service.ExportArchiveAsync(
                _actor.UserID, _actor.FullName, "Excel", dialog.FileName,
                ArchiveExportService.ExportExcel);
            _lblStatus.Text = $"Full ledger Excel exported: {dialog.FileName}";
            UiFactory.Info($"Full ledger Excel archive saved to:\n{dialog.FileName}");
        }
        catch (Exception ex)
        {
            HandleFailure(ex, "Excel archive export failed");
        }
    }

    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(AppLogger.LogDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = AppLogger.LogDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppLogger.LogError(ex, "DatabaseMaintenance.OpenLogFolder");
            UiFactory.Error($"Could not open the log folder:\n{AppLogger.LogDirectory}");
        }
    }

    private void HandleFailure(Exception ex, string friendlyAction)
    {
        AppLogger.LogError(ex, "DatabaseMaintenance");
        var message = ex switch
        {
            DomainException domain => domain.Message,
            UnauthorizedAccessException => "Access was denied. Check file and SQL Server permissions.",
            IOException => "The backup file could not be read or written. Close any program using it and try again.",
            _ => ex.Message
        };

        _lblStatus.Text = $"{friendlyAction}: {message}";
        UiFactory.Error($"{friendlyAction}.\n\n{message}\n\nDetails were written to:\n{AppLogger.LogDirectory}");
    }

    private static Label InfoLabel(Palette p, Point location, float size, bool bold) => new()
    {
        Text = string.Empty,
        UseMnemonic = false,
        AutoSize = true,
        Location = location,
        ForeColor = p.TextPrimary,
        BackColor = Color.Transparent,
        Font = Theme.UiFont(size, bold)
    };
}
