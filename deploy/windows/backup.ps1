<#
.SYNOPSIS
    Backs up the AMS database and uploaded documents, and deletes backups older than -KeepDays.

.DESCRIPTION
    Works on SQL Server Express (no SQL Agent): schedule it with Task Scheduler, for example nightly at 01:00:
      schtasks /Create /TN "AMS backup" /SC DAILY /ST 01:00 /RU SYSTEM /TR "powershell -NoProfile -ExecutionPolicy Bypass -File C:\AMSRelease\backup.ps1 -SqlServer localhost\SQLEXPRESS"
    The account that runs it needs db_backupoperator on the database, and SQL Server's service account needs write access to -BackupPath.
    Copy -BackupPath to another machine or cloud storage; a backup on the same disk does not survive a disk failure.
#>
[CmdletBinding()]
param(
    [string] $SqlServer = 'localhost',
    [string] $Database = 'AMS',
    [string] $BackupPath = 'C:\AMSData\backup',
    [string] $DocumentsPath = 'C:\AMSData\documents',
    [int] $KeepDays = 14
)

$ErrorActionPreference = 'Stop'
if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) { throw 'sqlcmd is not installed (it comes with SQL Server tools: winget install Microsoft.Sqlcmd).' }
New-Item -ItemType Directory -Force -Path $BackupPath | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmm'

$bak = Join-Path $BackupPath "$Database-$stamp.bak"
$query = "BACKUP DATABASE [$Database] TO DISK = N'$($bak -replace "'", "''")' WITH INIT, CHECKSUM, NAME = N'AMS $stamp'; RESTORE VERIFYONLY FROM DISK = N'$($bak -replace "'", "''")' WITH CHECKSUM;"
sqlcmd -S $SqlServer -E -C -b -Q $query
if ($LASTEXITCODE -ne 0) { throw "Database backup failed (sqlcmd exit code $LASTEXITCODE)." }

if ((Test-Path $DocumentsPath) -and (Get-ChildItem $DocumentsPath -Force | Select-Object -First 1)) {
    Compress-Archive -Path (Join-Path $DocumentsPath '*') -DestinationPath (Join-Path $BackupPath "documents-$stamp.zip") -CompressionLevel Optimal -Force
}

Get-ChildItem $BackupPath -File | Where-Object { $_.Name -match '^(.+-\d{8}-\d{4}\.bak|documents-\d{8}-\d{4}\.zip)$' -and $_.LastWriteTime -lt (Get-Date).AddDays(-$KeepDays) } | Remove-Item
Write-Host "Backup written to $BackupPath ($stamp)." -ForegroundColor Green
