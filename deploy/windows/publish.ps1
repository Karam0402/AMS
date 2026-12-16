<#
.SYNOPSIS
    Builds a release package of AMS: the API with the web app inside it, and the database migrator.

.EXAMPLE
    .\deploy\windows\publish.ps1                     # writes .\publish\AMS-<date>-<commit>
    .\deploy\windows\publish.ps1 -Output D:\Releases\AMS -RunTests
#>
[CmdletBinding()]
param(
    [string] $Output,
    [switch] $RunTests
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repo

function Step([string] $text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Run([string] $exe, [string[]] $arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe $($arguments -join ' ') failed with exit code $LASTEXITCODE." }
}

foreach ($tool in 'dotnet', 'node', 'npm') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is not installed or not on PATH." }
}

$commit = (git rev-parse --short HEAD 2>$null)
if (-not $commit) { $commit = 'nogit' }
if (-not $Output) { $Output = Join-Path $repo ("publish\AMS-{0:yyyyMMdd-HHmm}-{1}" -f (Get-Date), $commit) }
if (Test-Path $Output) { throw "$Output already exists. Choose another -Output." }

if ($RunTests) {
    Step 'Unit and architecture tests'
    Run dotnet @('test', 'tests/Ams.UnitTests', '-c', 'Release')
    Run dotnet @('test', 'tests/Ams.ArchitectureTests', '-c', 'Release')
}

# npm ci replaces web\node_modules, which fails (EPERM) while the Vite dev server has files there open.
if (Get-NetTCPConnection -LocalPort 5173 -State Listen -ErrorAction SilentlyContinue) {
    throw 'The web dev server is running (port 5173). Stop it (close the "AMS web" window), run this script, then start it again.'
}

Step 'Web app'
Push-Location web
try {
    Run npm @('ci', '--no-audit', '--no-fund')
    if ($RunTests) { Run npm @('test') }
    Run npm @('run', 'build')
} finally { Pop-Location }

Step 'API'
Run dotnet @('publish', 'src/Host/Ams.Api/Ams.Api.csproj', '-c', 'Release', '-o', (Join-Path $Output 'api'))
Copy-Item -Recurse (Join-Path $repo 'web\dist') (Join-Path $Output 'api\wwwroot')

Step 'Database migrator'
Run dotnet @('publish', 'src/Host/Ams.DbMigrator/Ams.DbMigrator.csproj', '-c', 'Release', '-o', (Join-Path $Output 'migrator'))

Copy-Item (Join-Path $PSScriptRoot '*.ps1') $Output
@"
AMS release
Commit:  $commit
Built:   $(Get-Date -Format 'yyyy-MM-dd HH:mm') on $env:COMPUTERNAME
"@ | Set-Content (Join-Path $Output 'VERSION.txt') -Encoding UTF8

Write-Host "`nRelease package ready: $Output" -ForegroundColor Green
Write-Host "Next, on the server: .\migrate.ps1, then .\install-iis.ps1 (both from the package folder, as Administrator)."
