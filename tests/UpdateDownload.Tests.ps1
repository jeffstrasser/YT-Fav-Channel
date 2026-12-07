[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SignedInstaller,
    [Parameter(Mandatory = $true)][version]$Version
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$previous = @{}
foreach ($name in @('FAVORITE_CHANNEL_TV_TEST_INSTALLER', 'FAVORITE_CHANNEL_TV_TEST_VERSION')) {
    $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}
try {
    $env:FAVORITE_CHANNEL_TV_TEST_INSTALLER = (Resolve-Path $SignedInstaller).Path
    $env:FAVORITE_CHANNEL_TV_TEST_VERSION = $Version.ToString(4)
    dotnet test (Join-Path $root 'tests\CnbcTv.Tests\CnbcTv.Tests.csproj') --configuration Release `
        --filter 'FullyQualifiedName~UpdateDownloadTests' --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'Verified manual download checks failed.' }
    Write-Output 'Verified manual download checks passed, including signature, hash, version, Internet provenance and existing-file protection. No installer or app was launched.'
}
finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
}
