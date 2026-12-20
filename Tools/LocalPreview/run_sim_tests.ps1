# Recovery Tide - fast Sim tests + headless bots (no Unity Editor required).
# Compiles Assets/Scripts/Core/*.cs + Assets/Scripts/Sim/*.cs + Tools/LocalPreview/SimTests.cs + SimBot.cs
# with the local .NET Framework csc.exe and runs SimTests.exe. Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File recovery-unity\Tools\LocalPreview\run_sim_tests.ps1 [args]
# Args: --no-bot, --only=<substr>, --bot=mvp|idle, --keep (keep temp save dir)
$ErrorActionPreference = 'Stop'
$tools = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $tools)
$core = Join-Path $root 'Assets\Scripts\Core'
$sim = Join-Path $root 'Assets\Scripts\Sim'
$bin = Join-Path $tools 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$refs = @('System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $fw $_ }
$sources = @()
$sources += @(Get-ChildItem $core -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += @(Get-ChildItem $sim -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += @(Get-ChildItem $tools -Filter 'Sim*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$exe = Join-Path $bin 'SimTests.exe'
if (Test-Path $exe) { Remove-Item $exe -Force }
$cargs = @('/nologo', '/optimize+', '/target:exe', '/platform:x64', "/out:$exe") + ($refs | ForEach-Object { "/r:$_" }) + $sources
$cc = & $csc $cargs 2>&1
if ($LASTEXITCODE -ne 0) { $cc | ForEach-Object { Write-Host $_ }; exit 1 }
if ($cc) { $cc | ForEach-Object { Write-Host $_ } }
& $exe @args
exit $LASTEXITCODE
