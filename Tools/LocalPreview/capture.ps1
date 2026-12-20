# Recovery Tide - windowed capture helper (one player invocation per capture; never chained).
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File recovery-unity\Tools\LocalPreview\capture.ps1 -Name mvp_01_closeup.png -Demo closeup
#   ... -Name x.png -Demo tactical -Cam "0,52,60,48,48" -Frames 24 -Seed 20261218 -Extra @("--speed=1") -TimeoutSec 120 -KeepLog
# Runs Build\RecoveryTide.exe with D3D11, 1400x900 windowed and "-- --shot=<abs png> --shot-frames=N [--demo=..] [--cam=..] [--seed=..]".
# Verifies the PNG exists, the log has "screenshot saved" and no "Exception". Exit code 0/1.
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [string]$Demo = '',
    [string]$Cam = '',
    [int]$Frames = 24,
    [int]$Seed = 20261218,
    [string[]]$Extra = @(),
    [int]$TimeoutSec = 120,
    [switch]$KeepExisting
)
$ErrorActionPreference = 'Stop'
function Q([string]$s) { if ($s -match '\s') { return '"' + $s + '"' } else { return $s } }
$tools = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $tools)
$exe = Join-Path $root 'Build\RecoveryTide.exe'
if (!(Test-Path $exe)) { Write-Host "[capture] missing player: $exe"; exit 1 }
$outDir = Join-Path $root 'Docs\previews'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
if ([System.IO.Path]::IsPathRooted($Name)) { $shot = $Name } else { $shot = Join-Path $outDir $Name }
$base = [System.IO.Path]::GetFileNameWithoutExtension($shot)
$log = Join-Path $root ("Build\capture_" + $base + ".log")
if ((Test-Path $log) -and (-not $KeepExisting)) { Remove-Item $log -Force }
if ((Test-Path $shot) -and (-not $KeepExisting)) { Remove-Item $shot -Force }
$gameArgs = @('--shot=' + $shot, '--shot-frames=' + $Frames, '--seed=' + $Seed)
if ($Demo) { $gameArgs += ('--demo=' + $Demo) }
if ($Cam) { $gameArgs += ('--cam=' + $Cam) }
if ($Extra) { $gameArgs += $Extra }
$raw = @('-force-d3d11', '-screen-width', '1400', '-screen-height', '900', '-screen-fullscreen', '0', '-logFile', $log, '--') + $gameArgs
$quoted = ($raw | ForEach-Object { Q $_ }) -join ' '
$p = Start-Process -FilePath $exe -ArgumentList $quoted -PassThru
$exited = $p.WaitForExit($TimeoutSec * 1000)
if (-not $exited) { try { $p.Kill() } catch { }; Write-Host "[capture] TIMEOUT after $TimeoutSec s - player killed: $shot"; exit 1 }
$txt = ''
if (Test-Path $log) { $txt = (Get-Content $log -Raw) -join "`n" }
$hasSaved = $txt -match 'screenshot saved'
$hasEx = $txt -match 'Exception'
$hasBoot = $txt -match '\[RecoveryTide\] boot ok'
if ((Test-Path $shot) -and $hasSaved -and (-not $hasEx) -and $hasBoot) {
    $size = (Get-Item $shot).Length
    Write-Host "[capture] OK $shot ($size bytes) log=$log"
    exit 0
}
Write-Host "[capture] FAIL $shot exists=$(Test-Path $shot) savedMarker=$hasSaved bootMarker=$hasBoot exception=$hasEx log=$log"
if (Test-Path $log) { Get-Content $log -Tail 25 | ForEach-Object { Write-Host "  | $_" } }
exit 1
