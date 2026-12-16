<#
.SYNOPSIS
    Creates or upgrades the AMS database. Safe to run on every release: run-once scripts are tracked, procedures are re-applied.

.DESCRIPTION
    Signs in to SQL Server with your Windows account (it needs permission to create databases and logins on first install).
    On first install, pass -CreateAppLogin to create the least-privileged login the API uses, and -SeedTenant for a first organisation.

.EXAMPLE
    .\migrate.ps1 -SqlServer 'localhost\SQLEXPRESS' -CreateAppLogin -SeedTenant -TenantCode ACME -TenantName 'Acme Ltd'   # first install: asks for passwords
    .\migrate.ps1 -SqlServer 'localhost\SQLEXPRESS'                                  # upgrade
#>
[CmdletBinding()]
param(
    [string] $SqlServer = 'localhost',
    [string] $Database = 'AMS',
    [switch] $CreateAppLogin,
    [string] $AppLoginName = 'ams_app',
    [switch] $SeedTenant,
    [string] $TenantCode = 'DEMO',
    [string] $TenantName = 'Demo Company'
)

$ErrorActionPreference = 'Stop'
$migrator = Join-Path $PSScriptRoot 'migrator\Ams.DbMigrator.dll'
if (-not (Test-Path $migrator)) { throw "Run this from a release package made by publish.ps1 ($migrator not found)." }

function Plain([securestring] $secure) { [Net.NetworkCredential]::new('', $secure).Password }

$owner = "Server=$SqlServer;Database=$Database;Integrated Security=true;TrustServerCertificate=true"
$arguments = @($migrator, '--ensure-database', '--ConnectionStrings:Owner', $owner)

# Secrets go to the migrator through environment variables for this process only, never on the command line.
try {
    if ($CreateAppLogin) {
        $env:AMS_AppLogin__Name = $AppLoginName
        $env:AMS_AppLogin__Password = Plain (Read-Host "Password for SQL login $AppLoginName (the API uses it; keep it for install-iis.ps1)" -AsSecureString)
        $arguments += '--create-app-login'
    }
    if ($SeedTenant) {
        $env:AMS_Seed__TenantCode = $TenantCode
        $env:AMS_Seed__TenantName = $TenantName
        $env:AMS_Seed__AdminPassword = Plain (Read-Host "Password for the first administrator (user admin, organisation $TenantCode, at least 10 characters)" -AsSecureString)
        $arguments += '--seed-tenant'
    }

    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw "The database migration failed (exit code $LASTEXITCODE). Nothing after the failing script was applied." }
    Write-Host "Database $Database on $SqlServer is up to date." -ForegroundColor Green
}
finally {
    Remove-Item Env:AMS_AppLogin__Password, Env:AMS_Seed__AdminPassword, Env:AMS_AppLogin__Name, Env:AMS_Seed__TenantCode, Env:AMS_Seed__TenantName -ErrorAction SilentlyContinue
}
