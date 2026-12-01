param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
$framework = @('Framework64','Framework') |
    ForEach-Object { Join-Path $env:WINDIR "Microsoft.NET\$_\v4.0.30319" } |
    Where-Object { Test-Path -LiteralPath (Join-Path $_ 'csc.exe') } | Select-Object -First 1
if (!$framework) { throw 'The .NET Framework compiler is required.' }
$testExe = Join-Path ([IO.Path]::GetTempPath()) ('HaloDesk-Smoke-' + [Guid]::NewGuid().ToString('N') + '.exe')
$refs = 'System.Core','System.Drawing','System.Management','System.Web.Extensions','System.Windows.Forms','System.Xaml',
        'WPF\PresentationCore','WPF\PresentationFramework','WPF\WindowsBase'
$arguments = @('/nologo','/target:exe','/platform:anycpu','/codepage:65001','/main:HaloDesk.SmokeTest',
               "/out:$testExe", "/win32manifest:$(Join-Path $src 'app.manifest')")
$arguments += $refs | ForEach-Object { "/reference:$(Join-Path $framework ($_ + '.dll'))" }
$icon = Join-Path $src 'HaloDesk.ico'
if (Test-Path -LiteralPath $icon) { $arguments += "/resource:$icon,HaloDesk.ico" }
$arguments += (Get-ChildItem $src -Filter '*.cs' -File).FullName
$arguments += Join-Path $PSScriptRoot 'SmokeTest.cs'
$arguments += Join-Path $PSScriptRoot 'CpuSensorTests.cs'
try {
    & (Join-Path $framework 'csc.exe') @arguments
    if ($LASTEXITCODE) { throw "Test compilation failed ($LASTEXITCODE)." }
    & $testExe
    if ($LASTEXITCODE) { throw "Desktop smoke tests failed ($LASTEXITCODE)." }
} finally {
    if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe }
}
