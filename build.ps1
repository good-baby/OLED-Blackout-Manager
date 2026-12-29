param([string]$Output = (Join-Path $PSScriptRoot 'OLED Blackout Manager.exe'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$files = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | Select-Object -ExpandProperty FullName
$refs=@('Foundation','UI','Graphics','System') | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" }
$refs+= @('/r:System.Numerics.dll','/r:System.Numerics.Vectors.dll','/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.WindowsRuntime.UI.Xaml.dll','/r:System.Runtime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll')
& $compiler /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 /warn:4 "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$PSScriptRoot\blackout.ico" "/out:$Output" $refs $files
if ($LASTEXITCODE -ne 0) { throw "Compilation failed." }
