[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SignedOutputDirectory,
    [Parameter(Mandatory = $true)][string]$CertificateThumbprint
)

. (Join-Path (Split-Path $PSScriptRoot -Parent) 'packaging\Signing.ps1')
$directory = (Resolve-Path $SignedOutputDirectory).Path
foreach ($architecture in @('x64', 'arm64', 'x86')) {
    foreach ($name in @('CnbcTv.exe', 'CnbcTv.dll',
        'UpdateHelper\CnbcTv.Updater.exe', 'UpdateHelper\CnbcTv.Updater.dll')) {
        Assert-FileSignature (Join-Path $directory "payload\$architecture\$name") $CertificateThumbprint
    }
}
$installer = @(Get-ChildItem $directory -Filter 'cnbc-tv-*-setup.exe')
if ($installer.Count -ne 1) { throw 'Expected exactly one universal installer.' }
Assert-FileSignature $installer[0].FullName $CertificateThumbprint

$probe = Join-Path $directory ('tampered-' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $directory 'payload\arm64\CnbcTv.exe'))
    $pe = [BitConverter]::ToInt32($bytes, 0x3c)
    $optionalHeaderSize = [BitConverter]::ToUInt16($bytes, $pe + 20)
    $firstSection = $pe + 24 + $optionalHeaderSize
    $rawDataOffset = [BitConverter]::ToInt32($bytes, $firstSection + 20)
    $bytes[$rawDataOffset] = $bytes[$rawDataOffset] -bxor 1
    [IO.File]::WriteAllBytes($probe, $bytes)
    try {
        Assert-FileSignature $probe $CertificateThumbprint
        throw 'Tampered executable was accepted.'
    }
    catch {
        if ($_.Exception.Message -notlike '*integrity verification failed*') { throw }
    }
    try {
        Assert-FileSignature $installer[0].FullName ('0' * 40)
        throw 'Incorrect signing identity was accepted.'
    }
    catch {
        if ($_.Exception.Message -notlike '*Expected publisher and timestamp*') { throw }
    }
}
finally {
    if (Test-Path $probe) { Remove-Item -LiteralPath $probe }
}
Write-Output 'Signing checks passed for all three app payloads and Setup; tampered files and unexpected signing identities were rejected.'
