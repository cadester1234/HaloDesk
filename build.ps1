[CmdletBinding()]
param(
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $PSScriptRoot 'dist'
}
$framework = @('Framework64', 'Framework') | ForEach-Object {
    Join-Path $env:WINDIR "Microsoft.NET\$_\v4.0.30319"
} | Where-Object {
    Test-Path -LiteralPath (Join-Path $_ 'csc.exe')
} | Select-Object -First 1

if (!$framework) {
    throw 'HaloDesk requires the Windows .NET Framework compiler. Install .NET Framework 4.7.2 or later.'
}

$src = Join-Path $PSScriptRoot 'src'
$destination = [System.IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir))
$executable = Join-Path $destination.FullName 'HaloDesk.exe'
$compiler = Join-Path $framework 'csc.exe'
$presentMon = Join-Path $PSScriptRoot 'third_party\PresentMon\PresentMon-2.6.0-x64.exe'
if ((Get-FileHash -LiteralPath $presentMon -Algorithm SHA256).Hash -ne 'B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF') {
    throw 'The PresentMon binary does not match the pinned Intel release.'
}
$presentMonLicense = Join-Path $PSScriptRoot 'third_party\PresentMon\LICENSE.txt'

$compilerArguments = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/debug-'
    '/codepage:65001'
    "/out:$executable"
    "/win32manifest:$(Join-Path $src 'app.manifest')"
    "/win32icon:$(Join-Path $src 'HaloDesk.ico')"
    "/resource:$(Join-Path $src 'HaloDesk.ico'),HaloDesk.ico"
    "/resource:$presentMon,HaloDesk.PresentMon.exe"
    "/resource:$presentMonLicense,HaloDesk.PresentMon.LICENSE.txt"
)

$references = @(
    'System.Core.dll'
    'System.Drawing.dll'
    'System.Management.dll'
    'System.Web.Extensions.dll'
    'System.Windows.Forms.dll'
    'System.Xaml.dll'
    'WPF\PresentationCore.dll'
    'WPF\PresentationFramework.dll'
    'WPF\WindowsBase.dll'
)
foreach ($reference in $references) {
    $compilerArguments += "/reference:$(Join-Path $framework $reference)"
}

$sourceFiles = Get-ChildItem -LiteralPath $src -Filter '*.cs' -File | Sort-Object Name
$compilerArguments += $sourceFiles.FullName
& $compiler @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "The C# compiler returned exit code $LASTEXITCODE."
}
Write-Output "Built $executable"
