$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exePath = Join-Path $root "Vortex Downloader.exe"
$toolsDir = Join-Path $root "tools"

if (-not (Test-Path $exePath)) {
    throw "Vortex Downloader.exe not found. Run Build.ps1 first."
}

[System.Reflection.Assembly]::LoadFrom($exePath) | Out-Null
$installer = New-Object VortexDownloader.Services.EngineInstaller
$cts = New-Object System.Threading.CancellationTokenSource

Write-Host "Installing/updating yt-dlp, FFmpeg, and Deno into $toolsDir ..."
$task = $installer.InstallOrUpdateAllAsync($toolsDir, $false, $null, $cts.Token)

while (-not $task.IsCompleted) {
    Start-Sleep -Seconds 2
    $files = Get-ChildItem $toolsDir -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name):$([Math]::Round($_.Length / 1MB, 1))MB" }
    if ($files) {
        Write-Host ("Progress files: " + ($files -join ", "))
    }
}

$task.GetAwaiter().GetResult()

Write-Host "Verifying installed binaries:"
& (Join-Path $toolsDir "yt-dlp.exe") --version
& (Join-Path $toolsDir "deno.exe") --version | Select-Object -First 1
& (Join-Path $toolsDir "ffmpeg.exe") -version | Select-Object -First 1
