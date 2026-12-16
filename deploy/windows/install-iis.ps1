<#
.SYNOPSIS
    Installs or updates AMS as an IIS site from a release package made by publish.ps1. Run as Administrator on the server.

.DESCRIPTION
    - Needs IIS and the ASP.NET Core 10 Hosting Bundle (https://dotnet.microsoft.com/download/dotnet/10.0).
    - Creates the app pool "AMS" (no managed code, always running) and the site, or updates them in place.
    - Puts the app offline while files are copied, keeps uploaded documents, and checks /health/ready afterwards.
    - Secrets (database password, signing key) are stored as app pool environment variables in IIS's own configuration,
      which only administrators can read. They are never written into the site folder.

.EXAMPLE
    # First install, HTTPS with a certificate already in the machine store:
    .\install-iis.ps1 -SqlServer 'localhost\SQLEXPRESS' -HostName ams.company.local -CertificateThumbprint 'AB12...'

    # Update to a new release (keeps settings and secrets):
    .\install-iis.ps1 -Update
#>
[CmdletBinding()]
param(
    [string] $SiteName = 'AMS',
    [string] $InstallPath = 'C:\inetpub\AMS',
    [string] $DocumentsPath = 'C:\AMSData\documents',
    [string] $SqlServer = 'localhost',
    [string] $Database = 'AMS',
    [string] $AppLoginName = 'ams_app',
    [string] $HostName = '',
    [int] $Port = 0,
    [string] $CertificateThumbprint = '',
    [switch] $Update
)

$ErrorActionPreference = 'Stop'
$package = Join-Path $PSScriptRoot 'api'
if (-not (Test-Path (Join-Path $package 'Ams.Api.dll'))) { throw "Run this from a release package made by publish.ps1 ($package not found)." }
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run PowerShell as Administrator.'
}
if (-not (Test-Path "$env:ProgramFiles\IIS\Asp.Net Core Module\V2\aspnetcorev2.dll")) {
    throw 'The ASP.NET Core Hosting Bundle is not installed. Install it from https://dotnet.microsoft.com/download/dotnet/10.0, then run this again.'
}
Import-Module WebAdministration

function Step([string] $text) { Write-Host "== $text" -ForegroundColor Cyan }
function Plain([securestring] $secure) { [Net.NetworkCredential]::new('', $secure).Password }
$appcmd = "$env:windir\System32\inetsrv\appcmd.exe"
$poolPath = "IIS:\AppPools\$SiteName"

function Set-PoolVariable([string] $name, [string] $value) {
    # Remove then add, so the value is replaced on updates. appcmd keeps it in applicationHost.config.
    & $appcmd set config -section:system.applicationHost/applicationPools "/-[name='$SiteName'].environmentVariables.[name='$name']" /commit:apphost 2>$null | Out-Null
    & $appcmd set config -section:system.applicationHost/applicationPools "/+[name='$SiteName'].environmentVariables.[name='$name',value='$($value -replace "'", "''")']" /commit:apphost | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Could not set $name on app pool $SiteName." }
}

$exists = Test-Path "IIS:\Sites\$SiteName"
if ($Update -and -not $exists) { throw "Site $SiteName does not exist yet. Run without -Update for the first install." }

Step 'App pool'
if (-not (Test-Path $poolPath)) { New-WebAppPool -Name $SiteName | Out-Null }
Set-ItemProperty $poolPath -Name managedRuntimeVersion -Value ''
Set-ItemProperty $poolPath -Name startMode -Value 'AlwaysRunning'
Set-ItemProperty $poolPath -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
Set-ItemProperty $poolPath -Name processModel.identityType -Value 'ApplicationPoolIdentity'

if (-not $Update) {
    Step 'Settings and secrets'
    $apiPassword = Plain (Read-Host "Password of SQL login $AppLoginName (set with migrate.ps1 -CreateAppLogin)" -AsSecureString)
    $keyBytes = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($keyBytes)
    Set-PoolVariable 'ASPNETCORE_ENVIRONMENT' 'Production'
    Set-PoolVariable 'Database__ConnectionString' "Server=$SqlServer;Database=$Database;User Id=$AppLoginName;Password=$apiPassword;TrustServerCertificate=true"
    Set-PoolVariable 'Jwt__SigningKey' ([Convert]::ToBase64String($keyBytes))
    Set-PoolVariable 'Documents__RootPath' $DocumentsPath
    $apiPassword = $null
}

Step 'Files'
New-Item -ItemType Directory -Force -Path $InstallPath, $DocumentsPath | Out-Null
$offline = Join-Path $InstallPath 'app_offline.htm'
if ($exists) {
    # IIS stops the app and shows this page while files change.
    Set-Content $offline '<!doctype html><title>AMS</title><p style="font-family:sans-serif;padding:40px">AMS is being updated. Try again in a minute.</p>'
    Start-Sleep -Seconds 3
}
robocopy $package $InstallPath /MIR /XF app_offline.htm /XD App_Data /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copying files failed (robocopy exit code $LASTEXITCODE)." }
$global:LASTEXITCODE = 0

$identity = "IIS AppPool\$SiteName"
icacls $InstallPath /grant "${identity}:(OI)(CI)RX" /T /Q | Out-Null
icacls $DocumentsPath /grant "${identity}:(OI)(CI)M" /T /Q | Out-Null

Step 'Site'
if (-not $exists) {
    $useHttps = [bool] $CertificateThumbprint
    if (-not $Port) { $Port = if ($useHttps) { 443 } else { 8080 } }
    New-Website -Name $SiteName -PhysicalPath $InstallPath -ApplicationPool $SiteName -Port $Port -HostHeader $HostName -Ssl:$useHttps -Force | Out-Null
    if ($useHttps) {
        (Get-WebBinding -Name $SiteName -Protocol https).AddSslCertificate($CertificateThumbprint, 'My')
    } else {
        Write-Warning 'No certificate given: the site uses plain HTTP. Browsers keep the sign-in cookie only on HTTPS or localhost, so users on other machines will be signed out on every reload. Add an HTTPS binding before going live.'
    }
}
Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationDefaults.preloadEnabled -Value $true

Remove-Item $offline -ErrorAction SilentlyContinue
Restart-WebAppPool -Name $SiteName
Start-Website -Name $SiteName -ErrorAction SilentlyContinue

Step 'Health check'
$binding = Get-WebBinding -Name $SiteName | Select-Object -First 1
$parts = $binding.bindingInformation.Split(':')
$hostPart = if ($parts[2]) { $parts[2] } else { 'localhost' }
$url = '{0}://{1}:{2}/health/ready' -f $binding.protocol, $hostPart, $parts[1]
$ok = $false
foreach ($attempt in 1..10) {
    try {
        $response = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 10
        if ($response.StatusCode -eq 200) { $ok = $true; break }
    } catch { Start-Sleep -Seconds 3 }
}
if (-not $ok) { throw "AMS did not report healthy at $url. See the Windows Event Log (Application, source 'IIS AspNetCore Module V2')." }
Write-Host ("AMS is running: {0}" -f ($url -replace '/health/ready$', '')) -ForegroundColor Green
