# Builds Draggy and packs it into release\Draggy-<version>-win-x64.zip (upload it to a GitHub Release for the website's Download button).
#   powershell -ExecutionPolicy Bypass -File package.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$version = '1.0.0'

& (Join-Path $root 'build.ps1')

$stage = Join-Path $root 'dist\Draggy'
Remove-Item -Recurse -Force (Join-Path $root 'dist') -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$stage\models" | Out-Null

$bin = Join-Path $root 'bin'
Get-ChildItem $bin -File | Where-Object { $_.Name -notin @('settings.ini', 'uninstall.txt') -and $_.Extension -ne '.log' } | Copy-Item -Destination $stage
Copy-Item "$bin\models\*.onnx" "$stage\models"
Copy-Item (Join-Path $root 'README.md') $stage

# uninstall.txt: every file this package installs, so Uninstall.exe deletes exactly these (and nothing you added)
Get-ChildItem $stage -Recurse -File |
  ForEach-Object { $_.FullName.Substring($stage.Length + 1) } |
  Where-Object { $_ -notin @('Uninstall.exe', 'uninstall.txt') } |
  Set-Content -Encoding UTF8 (Join-Path $stage 'uninstall.txt')

$out = Join-Path $root 'release'
New-Item -ItemType Directory -Force $out | Out-Null
$zip = Join-Path $out "Draggy-$version-win-x64.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $root 'dist'), $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
"{0}  {1:N0} MB" -f $zip, ((Get-Item $zip).Length / 1MB)
