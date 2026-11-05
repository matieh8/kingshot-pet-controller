<#
.SYNOPSIS
  Builds both apps as single-file executables into .\dist.

.DESCRIPTION
  Default output is framework-dependent (needs the .NET 7 Desktop Runtime, which the .NET 7 SDK
  already includes): two small exes instead of ~470 files. Pass -SelfContained to bundle the
  runtime for a machine without .NET installed.
#>
param(
    [switch] $SelfContained,
    [switch] $Installer,
    [string] $Output = (Join-Path $PSScriptRoot "dist")
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$selfContainedFlag = if ($SelfContained) { "true" } else { "false" }

Write-Host "Running detection tests..." -ForegroundColor Cyan
dotnet test (Join-Path $root "tests\Detection.Tests\Detection.Tests.csproj") -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Tests failed; not publishing." }

if (Test-Path $Output) {
    # A running app locks its exes; check before deleting anything so the folder is never half-wiped.
    foreach ($exe in Get-ChildItem $Output -Filter "*.exe") {
        try { $stream = [System.IO.File]::Open($exe.FullName, 'Open', 'ReadWrite', 'None'); $stream.Close() }
        catch { throw "$($exe.Name) in $Output is in use (is the app running from there?). Close it, or pass -Output <another folder>." }
    }
    Remove-Item $Output -Recurse -Force
}
New-Item -ItemType Directory -Force $Output | Out-Null

foreach ($project in @("src\Controller\Controller.csproj", "src\Ui\Ui.csproj")) {
    Write-Host "Publishing $project..." -ForegroundColor Cyan
    dotnet publish (Join-Path $root $project) -c Release -r win-x64 --self-contained $selfContainedFlag `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded `
        -o $Output --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $project." }
}

Get-ChildItem $Output -Filter "*.pdb" | Remove-Item -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $root "docs\Setup Guide.html") $Output -Force

if ($Installer) {
    # Self-contained copies of both apps in ONE folder (they share the runtime files), zipped and
    # embedded into a self-contained setup exe, so the teammate's PC needs nothing installed.
    $staging = Join-Path $root "obj\installer-staging"
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    New-Item -ItemType Directory -Force $staging | Out-Null
    foreach ($project in @("src\Controller\Controller.csproj", "src\Ui\Ui.csproj")) {
        Write-Host "Publishing $project (self-contained, for the installer)..." -ForegroundColor Cyan
        dotnet publish (Join-Path $root $project) -c Release -r win-x64 --self-contained true -p:DebugType=none -o $staging --nologo -v q
        if ($LASTEXITCODE -ne 0) { throw "Publish failed for $project." }
    }
    Get-ChildItem $staging -Filter "*.pdb" | Remove-Item -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $root "docs\Setup Guide.html") $staging -Force
    $payload = Join-Path $root "src\Setup\payload.zip"
    if (Test-Path $payload) { Remove-Item $payload -Force }
    Write-Host "Compressing payload..." -ForegroundColor Cyan
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($staging, $payload, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Write-Host "Publishing the setup exe..." -ForegroundColor Cyan
    dotnet publish (Join-Path $root "src\Setup\Setup.csproj") -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $Output --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for the setup exe." }
    Remove-Item $payload -Force -ErrorAction SilentlyContinue
    Get-ChildItem $Output -Filter "*.pdb" | Remove-Item -Force -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "Done. Output in $Output" -ForegroundColor Green
Get-ChildItem $Output | Select-Object Name, @{ n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize
