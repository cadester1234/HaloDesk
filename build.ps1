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
$pawnSetup = Join-Path $PSScriptRoot 'third_party\PawnIO\PawnIO_setup.exe'
if ((Get-FileHash -LiteralPath $pawnSetup).Hash -ne '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032') {
    throw 'The PawnIO installer does not match the pinned vendor release.'
}
$obj = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'obj')).FullName
$sensorMsi = Join-Path $obj ('HaloDeskCpuSensor-' + [Guid]::NewGuid().ToString('N') + '.msi')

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
    "/resource:$sensorMsi,HaloDesk.CpuSensor.msi"
    "/resource:$pawnSetup,HaloDesk.PawnIOSetup.exe"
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
try {
    & (Join-Path $PSScriptRoot 'cpu-service\package.ps1') -OutFile $sensorMsi
    & $compiler @compilerArguments
    if ($LASTEXITCODE -ne 0) { throw "The C# compiler returned exit code $LASTEXITCODE." }
    Write-Output "Built $executable"
} finally {
    if (Test-Path -LiteralPath $sensorMsi) { Remove-Item -LiteralPath $sensorMsi }
}
