/*
==============================================================================
 FinLedgerDB - Verified Restore Script
 Required SQLCMD variable:
   BackupPath  Full path to .bak file accessible by SQL Server service account
==============================================================================
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF LTRIM(RTRIM(N'$(BackupPath)')) = N''
    THROW 50005, N'BackupPath SQLCMD variable is required.', 1;

USE [master];

DECLARE @path nvarchar(4000) = N'$(BackupPath)';
RESTORE VERIFYONLY FROM DISK = @path WITH CHECKSUM;

IF DB_ID(N'FinLedgerDB') IS NOT NULL
BEGIN
    ALTER DATABASE [FinLedgerDB] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
END

RESTORE DATABASE [FinLedgerDB] FROM DISK = @path WITH REPLACE, RECOVERY, STATS = 10;
ALTER DATABASE [FinLedgerDB] SET MULTI_USER;
PRINT N'FinLedgerDB restored successfully from: ' + @path;
