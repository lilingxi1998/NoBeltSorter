$ErrorActionPreference = "Stop"

$moduleDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectPath = Join-Path $moduleDir "NoBeltSorter.csproj"
$packageDir = Join-Path $moduleDir "Package"
$manifestPath = Join-Path $packageDir "manifest.json"

if (!(Test-Path -LiteralPath $projectPath)) {
    throw "NoBeltSorter.csproj is missing: $projectPath"
}

if (!(Test-Path -LiteralPath $manifestPath)) {
    throw "Package manifest is missing: $manifestPath"
}

$manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath $manifestPath | ConvertFrom-Json
$version = [string] $manifest.version_number
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Package manifest version_number is empty."
}

$requiredPackageFiles = @("manifest.json", "README.md", "icon.png")
foreach ($file in $requiredPackageFiles) {
    $path = Join-Path $packageDir $file
    if (!(Test-Path -LiteralPath $path)) {
        throw "Required package file is missing: $path"
    }
}

dotnet build $projectPath -c Release -t:Rebuild
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build NoBeltSorter.csproj -c Release -t:Rebuild failed."
}

$releaseDir = Join-Path $moduleDir "bin\Release\netstandard2.1"
$dllPath = Join-Path $releaseDir "NoBeltSorter.dll"
if (!(Test-Path -LiteralPath $dllPath)) {
    throw "Release build did not produce NoBeltSorter.dll: $dllPath"
}

$artifactName = "lilingxi1998-NoBeltSorter-$version"
$packageOutputDir = Join-Path $moduleDir "bin\Release\package"
$stagingDir = Join-Path $packageOutputDir $artifactName
$zipPath = Join-Path $packageOutputDir "$artifactName.zip"

if (Test-Path -LiteralPath $stagingDir) {
    Remove-Item -LiteralPath $stagingDir -Recurse -Force
}

if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}

New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
Copy-Item -LiteralPath $dllPath -Destination $stagingDir -Force
Copy-Item -Path (Join-Path $packageDir "*") -Destination $stagingDir -Recurse -Force

Compress-Archive -Path (Join-Path $stagingDir "*") -DestinationPath $zipPath -Force
Write-Host "Package created: $zipPath"
