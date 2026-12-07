[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$CompilerPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$fixture = Join-Path $root ('artifacts\installer-input-tests-' + [guid]::NewGuid().ToString('N'))
[void](New-Item $fixture -ItemType Directory)
$checksums = Join-Path $fixture 'SHA256SUMS-4.txt'
$output = Join-Path $fixture 'output'
$parameters = @{
    ReleaseNumber = 4
    ArchiveDirectory = $fixture
    OutputDirectory = $output
    CompilerPath = $CompilerPath
}

function Assert-Rejected([string]$Expected) {
    try {
        & (Join-Path $root 'packaging\Build-Installer.ps1') @parameters
        throw 'Invalid installer input was accepted.'
    }
    catch {
        if (-not $_.Exception.Message.Contains($Expected)) { throw }
    }
    if (Test-Path $output) { throw 'Rejected input created installer output.' }
}

$hash = '0' * 64
Set-Content $checksums "$hash  ..\outside.zip" -Encoding ASCII
Assert-Rejected 'Invalid or duplicate release checksum entry'
Set-Content $checksums @("$hash  duplicate.zip", "$hash  duplicate.zip") -Encoding ASCII
Assert-Rejected 'Invalid or duplicate release checksum entry'
Set-Content $checksums "$hash  unrelated.zip" -Encoding ASCII
Assert-Rejected 'checksum mismatch or missing checksum'
[IO.File]::WriteAllText((Join-Path $fixture 'favorite-channel-tv-4-win-x64.zip'), 'modified archive')
Set-Content $checksums "$hash  favorite-channel-tv-4-win-x64.zip" -Encoding ASCII
Assert-Rejected 'checksum mismatch or missing checksum'

Write-Output 'Installer input tests passed: unsafe names, duplicate/missing checksums and modified archives are rejected before creating output.'
