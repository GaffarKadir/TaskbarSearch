<#
.SYNOPSIS
    Builds TaskbarSearch.exe from "Source Code" and compiles "Install\TaskbarSearch-Setup.exe" using Inno Setup 6.
#>
$ErrorActionPreference = "Stop"
Set-Location -Path $PSScriptRoot

Write-Host "=== 1. Checking .NET SDK ===" -ForegroundColor Cyan
$sdks = & dotnet --list-sdks 2>$null
if ($LASTEXITCODE -ne 0 -or -not $sdks) {
    Write-Error "No .NET SDK found. Install the .NET SDK from https://dotnet.microsoft.com/download and re-run this script."
    exit 1
}

Write-Host "=== 2. Publishing Release Build ===" -ForegroundColor Cyan
& dotnet publish "TaskbarSearch.csproj" -c Release
if ($LASTEXITCODE -ne 0) {
    Write-Error "dotnet publish failed."
    exit 1
}

$exePath = Join-Path $PSScriptRoot "bin\Release\net48\publish\TaskbarSearch.exe"
if (-not (Test-Path $exePath)) {
    Write-Error "Expected build output not found at: $exePath"
    exit 1
}
Write-Host "Built app executable: $exePath" -ForegroundColor Green

Write-Host "=== 3. Locating Inno Setup Compiler (ISCC.exe) ===" -ForegroundColor Cyan
$iscc = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
if (-not $iscc) {
    $candidates = @(
        "${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
    )
    $iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if (-not $iscc) {
    Write-Warning "Inno Setup 6 (ISCC.exe) was not found."
    Write-Host "Download Inno Setup 6 from https://jrsoftware.org/isinfo.php and re-run this script."
    exit 0
}

Write-Host "=== 4. Compiling Setup Installer ===" -ForegroundColor Cyan
$issPath = Join-Path (Split-Path $PSScriptRoot -Parent) "Install\Installer Resources\installer.iss"
& $iscc $issPath
if ($LASTEXITCODE -ne 0) {
    Write-Error "Inno Setup compilation failed."
    exit 1
}

$installerPath = Join-Path (Split-Path $PSScriptRoot -Parent) "Install\TaskbarSearch-Setup.exe"
Write-Host "Done! Installer created at: $installerPath" -ForegroundColor Green
