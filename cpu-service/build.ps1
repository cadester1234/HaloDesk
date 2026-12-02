[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$OutDir)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$vendor = Join-Path $repo 'third_party\CpuSensor'
$destination = [IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)).FullName
if ([IO.Directory]::GetFileSystemEntries($destination).Length) { throw 'Use an empty CPU service payload directory.' }

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The x64 Windows .NET Framework compiler is required.' }

$libraries = [ordered]@{
    'LibreHardwareMonitorLib.dll'               = '6EBC194316536BA61AF5BE24508AD9FCBB2ECC685E716C12E787C79530F66BF0'
    'System.Memory.dll'                         = 'D5E8E4866F9CFA66F7765660F84B210198893E55335487AFE5EBDA342C0E913D'
    'System.Buffers.dll'                        = '2D78D770C9CB997199154AE8C018B9F1D1EFBC86729F7264DDE6DBAD2A12CAC3'
    'System.Numerics.Vectors.dll'               = '20C2FA81B8C70D651099D762954F285FD4F942E63B2D7217C145DAB8D4B2F4C9'
    'System.Runtime.CompilerServices.Unsafe.dll' = '08CBD7278B66F1E68425A82D4B97181A4130D93E3DD91831407ABA7212CCDACF'
}
foreach ($name in $libraries.Keys) {
    $path = Join-Path $vendor $name
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash -ne $libraries[$name]) {
        throw "Unexpected CPU service dependency digest for $name."
    }
}

$arguments = @(
    '/nologo', '/target:exe', '/platform:x64', '/optimize+', '/debug-', '/codepage:65001'
    '/main:HaloDesk.Sensors.DirectCpuService'
    "/out:$(Join-Path $destination 'HaloDeskCpuSensor.exe')"
    "/reference:$(Join-Path $framework 'System.ServiceProcess.dll')"
    "/reference:$(Join-Path $vendor 'LibreHardwareMonitorLib.dll')"
    (Join-Path $PSScriptRoot 'DirectCpuReader.cs')
    (Join-Path $PSScriptRoot 'DirectCpuService.cs')
    (Join-Path $repo 'src\DirectCpuProtocol.cs')
)
& $compiler @arguments
if ($LASTEXITCODE) { throw "CPU service compilation failed ($LASTEXITCODE)." }

$notices = @('NOTICE.txt', 'DotNet-LICENSE.txt', 'LibreHardwareMonitor-LICENSE.txt', 'LibreHardwareMonitor-NOTICES.txt',
             'LibreHardwareMonitor-0.9.6-source.zip', 'PawnIO.Modules-0.2.2-source.zip')
foreach ($name in @($libraries.Keys) + $notices) {
    Copy-Item -LiteralPath (Join-Path $vendor $name) -Destination $destination
}
Write-Output "Built CPU service payload in $destination"
