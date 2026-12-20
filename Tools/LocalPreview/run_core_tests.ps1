# Recovery Tide - fast Core tests (no Unity Editor required).
# Compiles Assets/Scripts/Core/*.cs + Tools/LocalPreview/CoreTests.cs with the local .NET Framework
# csc.exe and runs CoreTests.exe. Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File recovery-unity\Tools\LocalPreview\run_core_tests.ps1 [args]
$ErrorActionPreference = 'Stop'
$tools = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $tools)
$core = Join-Path $root 'Assets\Scripts\Core'
$bin = Join-Path $tools 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$refs = @('System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $fw $_ }
$sources = @(Get-ChildItem $core -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += @((Join-Path $tools 'CoreTests.cs'))
$exe = Join-Path $bin 'CoreTests.exe'
if (Test-Path $exe) { Remove-Item $exe -Force }
$cargs = @('/nologo', '/optimize+', '/target:exe', '/platform:x64', "/out:$exe") + ($refs | ForEach-Object { "/r:$_" }) + $sources
$cc = & $csc $cargs 2>&1
if ($LASTEXITCODE -ne 0) { $cc | ForEach-Object { Write-Host $_ }; exit 1 }
if ($cc) { $cc | ForEach-Object { Write-Host $_ } }
& $exe @args
exit $LASTEXITCODE
