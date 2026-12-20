param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\..\Build\release'),
    [string]$Name = 'recovery-tide-win64'
)
# Packages the Windows x64 player (Build/RecoveryTide.exe) into a portable zip for GitHub Releases.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File Tools\LocalPreview\package_release.ps1
$ErrorActionPreference = 'Stop'
$proj = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$build = Join-Path $proj 'Build'
if (-not (Test-Path (Join-Path $build 'RecoveryTide.exe'))) { throw "Build/RecoveryTide.exe not found - run RecoveryProjectBuilder.BuildWindows first." }
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$stage = Join-Path $OutDir $Name
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path $stage | Out-Null
$items = @('RecoveryTide.exe', 'RecoveryTide_Data', 'UnityPlayer.dll', 'UnityCrashHandler64.exe', 'MonoBleedingEdge', 'D3D12')
foreach ($it in $items) {
    $src = Join-Path $build $it
    if (Test-Path $src) { Copy-Item $src -Destination $stage -Recurse -Force }
}
Get-ChildItem $build -Filter '*.dll' | ForEach-Object { Copy-Item $_.FullName -Destination $stage -Force }
Copy-Item (Join-Path $proj 'README.md') $stage -Force
Copy-Item (Join-Path $proj 'LICENSE') $stage -Force
Copy-Item (Join-Path $proj 'Docs\SCENARIOS.md') $stage -Force
$zip = Join-Path $OutDir ($Name + '.zip')
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
$size = (Get-Item $zip).Length
Set-Content -Path ($zip + '.sha256') -Value ($hash + '  ' + $Name + '.zip') -Encoding ASCII
Write-Output ("[package] {0} bytes={1} sha256={2}" -f $zip, $size, $hash)
