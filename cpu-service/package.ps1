param([Parameter(Mandatory=$true)][string]$OutFile)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$obj = [IO.Directory]::CreateDirectory((Join-Path $repo 'obj')).FullName
$cache = [IO.Directory]::CreateDirectory((Join-Path $obj 'wix-3.14.1')).FullName
$archive = Join-Path $cache 'wix314-binaries.zip'
$expected = '6AC824E1642D6F7277D0ED7EA09411A508F6116BA6FAE0AA5F2C7DAA2FF43D31'
$stage = [IO.Directory]::CreateDirectory((Join-Path $obj ('cpu-package-' + [guid]::NewGuid().ToString('N')))).FullName
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
try {
    if (!(Test-Path -LiteralPath $archive)) {
        $download = Join-Path $stage 'wix.zip'
        Invoke-WebRequest -UseBasicParsing 'https://github.com/wixtoolset/wix3/releases/download/wix3141rtm/wix314-binaries.zip' -OutFile $download
        if ((Get-FileHash $download).Hash -ne $expected) { throw 'Unexpected WiX archive digest.' }
        try { [IO.File]::Move($download, $archive) } catch [IO.IOException] { if (!(Test-Path $archive)) { throw } }
    }
    if ((Get-FileHash $archive).Hash -ne $expected) { throw 'Unexpected cached WiX archive digest.' }
    $wix = Join-Path $stage 'wix'
    Expand-Archive -LiteralPath $archive -DestinationPath $wix
    $payload = Join-Path $stage 'files'
    & (Join-Path $PSScriptRoot 'build.ps1') -OutDir $payload
    if (!(Test-Path (Join-Path $payload 'HaloDeskCpuSensor.exe'))) { throw 'Missing CPU service executable.' }

    # Every DLL and license has its own installer component and stable key path.
    $deps = Join-Path $stage 'Dependencies.wxs'
    $ns = 'http://schemas.microsoft.com/wix/2006/wi'
    $writer = [Xml.XmlWriter]::Create($deps)
    try {
        $writer.WriteStartElement('Wix', $ns)
        $writer.WriteStartElement('Fragment', $ns)
        $writer.WriteStartElement('ComponentGroup', $ns)
        $writer.WriteAttributeString('Id','SensorDependencies')
        $writer.WriteAttributeString('Directory','SensorDirectory')
        foreach ($file in Get-ChildItem -LiteralPath $payload -File | Where-Object Name -ne 'HaloDeskCpuSensor.exe' | Sort-Object Name) {
            $id = 'File_' + ($file.Name -replace '[^A-Za-z0-9_.]', '_')
            $writer.WriteStartElement('Component', $ns)
            $writer.WriteAttributeString('Id',$id)
            $writer.WriteAttributeString('Guid','*')
            $writer.WriteAttributeString('Win64','yes')
            $writer.WriteStartElement('File', $ns)
            $writer.WriteAttributeString('Id',$id)
            $writer.WriteAttributeString('KeyPath','yes')
            $writer.WriteAttributeString('Source',$file.FullName)
            $writer.WriteEndElement()
            $writer.WriteEndElement()
        }
        $writer.WriteEndElement()
        $writer.WriteEndElement()
        $writer.WriteEndElement()
    } finally { $writer.Dispose() }

    $directoryArg = $stage + [IO.Path]::DirectorySeparatorChar
    & (Join-Path $wix 'candle.exe') -nologo -arch x64 "-dPayload=$payload" -out $directoryArg (Join-Path $PSScriptRoot 'SensorInstaller.wxs') $deps
    if ($LASTEXITCODE) { throw 'CPU installer compilation failed.' }
    & (Join-Path $wix 'light.exe') -nologo -sval -spdb -out $destination (Join-Path $stage 'SensorInstaller.wixobj') (Join-Path $stage 'Dependencies.wixobj')
    if ($LASTEXITCODE) { throw 'CPU installer linking failed.' }
} finally {
    if ([IO.Path]::GetDirectoryName($stage) -eq $obj -and [IO.Path]::GetFileName($stage) -match '^cpu-package-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
