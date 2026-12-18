$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$msbuild = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\msbuild.exe"
$frameworkDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"

if (-not (Test-Path $msbuild)) {
    throw "MSBuild not found at $msbuild"
}

Write-Host "Building Vortex Downloader..." -ForegroundColor Cyan
& $msbuild (Join-Path $root "VortexDownloader.csproj") `
    /t:Clean,Build `
    /p:Configuration=Release `
    /p:Platform=AnyCPU `
    /p:FrameworkPathOverride="$frameworkDir" `
    /v:minimal

if ($LASTEXITCODE -ne 0) {
    throw "MSBuild failed with exit code $LASTEXITCODE"
}

$builtExe = Join-Path $root "bin\Release\Vortex Downloader.exe"
$targetExe = Join-Path $root "Vortex Downloader.exe"
Copy-Item -Path $builtExe -Destination $targetExe -Force

Write-Host "Build succeeded: $targetExe" -ForegroundColor Green
