/*
==============================================================================
 FinLedgerDB - Backup with Verification (SQL Server Express & Standard/Azure)
 Required SQLCMD variables (pass with -v, or use deploy\sql\backup.ps1):
   BackupDirectory  Folder accessible to the SQL Server service account
   BackupFileName   File name for the .bak file
==============================================================================
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF LTRIM(RTRIM(N'$(BackupDirectory)')) = N''
    THROW 50003, N'BackupDirectory SQLCMD variable is required.', 1;

IF LTRIM(RTRIM(N'$(BackupFileName)')) = N''
    THROW 50004, N'BackupFileName SQLCMD variable is required.', 1;

IF DB_ID(N'FinLedgerDB') IS NULL
    THROW 50001, N'FinLedgerDB does not exist on this server.', 1;

DECLARE @dir nvarchar(4000) = N'$(BackupDirectory)';
IF RIGHT(@dir, 1) IN (N'\', N'/')
    SET @dir = LEFT(@dir, LEN(@dir) - 1);

DECLARE @path nvarchar(4000) = @dir + N'\' + N'$(BackupFileName)';
DECLARE @isExpress bit = CASE WHEN CAST(SERVERPROPERTY('EngineEdition') AS int) = 4 THEN 1 ELSE 0 END;

DECLARE @sql nvarchar(max) = N'BACKUP DATABASE [FinLedgerDB] TO DISK = @p WITH INIT, CHECKSUM, STATS = 10'
    + CASE WHEN @isExpress = 0 THEN N', COMPRESSION;' ELSE N';' END;

EXEC sys.sp_executesql @sql, N'@p nvarchar(4000)', @p = @path;
RESTORE VERIFYONLY FROM DISK = @path WITH CHECKSUM;
PRINT N'Backup verified successfully: ' + @path;
