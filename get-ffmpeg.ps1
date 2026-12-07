# Downloads a Windows ffmpeg build (GPL, includes libx264) next to RetardedRecorder.exe.
# Source: https://www.gyan.dev/ffmpeg/builds/  (FFmpeg source: https://ffmpeg.org/download.html)
# Usage: powershell -ExecutionPolicy Bypass -File get-ffmpeg.ps1 [-Dest <folder>]
param([string]$Dest = $PSScriptRoot)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$url  = 'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip'
$work = Join-Path $PSScriptRoot '.ffmpeg-download'
$zip  = Join-Path $work 'ffmpeg.zip'

New-Item -ItemType Directory -Force $work | Out-Null
Write-Host "Downloading $url"
Invoke-WebRequest $url -OutFile $zip -UseBasicParsing
Expand-Archive $zip -DestinationPath $work -Force

$root = Get-ChildItem $work -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'bin\ffmpeg.exe') } | Select-Object -First 1
if (-not $root) { throw 'ffmpeg.exe not found in archive' }
Copy-Item (Join-Path $root.FullName 'bin\ffmpeg.exe') $Dest -Force
Copy-Item (Join-Path $root.FullName 'LICENSE') (Join-Path $Dest 'FFMPEG_LICENSE.txt') -Force
Remove-Item $work -Recurse -Force

& (Join-Path $Dest 'ffmpeg.exe') -hide_banner -version | Select-Object -First 1
Write-Host "ffmpeg.exe -> $Dest"
