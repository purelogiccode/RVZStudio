param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Rid
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $root "RVZStudio\RVZStudio.csproj"
$publishDir = Join-Path $root "publish\$Rid"
$outputDir = Join-Path $root "RVZStudio\bin\Release"
$iss = Join-Path $root "packaging\windows\RVZStudio.iss"

[xml]$projectXml = Get-Content $project
$version = @($projectXml.Project.PropertyGroup.FileVersion) |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
    Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Could not read FileVersion from $project"
}

if (-not (Test-Path (Join-Path $publishDir "RVZStudio.exe"))) {
    throw "Publish output not found at $publishDir. Run publish.ps1 first."
}

$isccCommand = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
if ($isccCommand) {
    $isccPath = $isccCommand.Source
}
else {
    $programFilesX86 = [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFilesX86)
    $localAppData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    $candidates = @(
        (Join-Path $programFilesX86 "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe"),
        (Join-Path $localAppData "Programs\Inno Setup 6\ISCC.exe")
    )
    $isccPath = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($isccPath)) {
    throw "Inno Setup ISCC.exe was not found. Install Inno Setup 6 or add ISCC.exe to PATH."
}

New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$arch = if ($Rid -eq "win-arm64") { "arm64" } else { "x64compatible" }
$outputBase = "RVZStudio_${version}_${Rid}_Setup"

Write-Host "Building Windows Setup for $Rid (version $version)..." -ForegroundColor Cyan
& $isccPath `
    "/DMyAppVersion=$version" `
    "/DSourceDir=$publishDir" `
    "/DOutputDir=$outputDir" `
    "/DMyArch=$arch" `
    "/DOutputBaseFilename=$outputBase" `
    $iss

if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup failed with exit code $LASTEXITCODE."
}

$setupPath = Join-Path $outputDir "$outputBase.exe"
if (-not (Test-Path $setupPath)) {
    throw "Expected installer was not created: $setupPath"
}

Write-Host "Created $setupPath" -ForegroundColor Green
