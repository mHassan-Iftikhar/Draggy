# Builds Draggy.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No SDK or Visual Studio needed.  Usage:  powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$lib = Join-Path $PSScriptRoot 'lib'
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

$refs = @(
  "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll",
  "$fw\System.Xaml.dll", "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll",
  "$fw\System.Core.dll", "$fw\Microsoft.CSharp.dll", "$fw\System.dll", "$fw\netstandard.dll",
  "$lib\Microsoft.ML.OnnxRuntime.dll", "$lib\System.Memory.dll"
) | ForEach-Object { "/r:$_" }

$src = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object { $_.FullName }

& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:"$out\Draggy.exe" $refs $src
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

# Uninstall.exe: closes Draggy, turns off Start with Windows and removes the files listed in uninstall.txt
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /out:"$out\Uninstall.exe" `
  "/r:$fw\System.Windows.Forms.dll" "/r:$fw\System.Core.dll" "/r:$fw\System.dll" (Join-Path $PSScriptRoot 'uninstall\Uninstall.cs')
if ($LASTEXITCODE -ne 0) { throw "Uninstall build failed" }

# Runtime files: ONNX Runtime (managed + native) and its helper assemblies
Copy-Item "$lib\*.dll" $out -Force

# AI model (170 MB) — copied only when missing or changed
$models = Join-Path $PSScriptRoot 'models'
if (Test-Path $models) {
  New-Item -ItemType Directory -Force "$out\models" | Out-Null
  Get-ChildItem $models -Filter *.onnx | ForEach-Object {
    $dst = Join-Path "$out\models" $_.Name
    if (-not (Test-Path $dst) -or (Get-Item $dst).Length -ne $_.Length) { Copy-Item $_.FullName $dst -Force }
  }
}

# Binding redirects: ONNX Runtime was built against an older System.Memory
@'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup>
  <runtime>
    <assemblyBinding xmlns="urn:schemas-microsoft-com:asm.v1">
      <dependentAssembly><assemblyIdentity name="System.Memory" publicKeyToken="cc7b13ffcd2ddd51" culture="neutral" /><bindingRedirect oldVersion="0.0.0.0-4.0.5.0" newVersion="4.0.5.0" /></dependentAssembly>
      <dependentAssembly><assemblyIdentity name="System.Buffers" publicKeyToken="cc7b13ffcd2ddd51" culture="neutral" /><bindingRedirect oldVersion="0.0.0.0-4.0.5.0" newVersion="4.0.5.0" /></dependentAssembly>
      <dependentAssembly><assemblyIdentity name="System.Runtime.CompilerServices.Unsafe" publicKeyToken="b03f5f7f11d50a3a" culture="neutral" /><bindingRedirect oldVersion="0.0.0.0-6.0.3.0" newVersion="6.0.3.0" /></dependentAssembly>
      <dependentAssembly><assemblyIdentity name="System.Numerics.Vectors" publicKeyToken="b03f5f7f11d50a3a" culture="neutral" /><bindingRedirect oldVersion="0.0.0.0-4.1.6.0" newVersion="4.1.6.0" /></dependentAssembly>
    </assemblyBinding>
  </runtime>
</configuration>
'@ | Set-Content -Encoding UTF8 "$out\Draggy.exe.config"

Write-Host "Built $out\Draggy.exe"
