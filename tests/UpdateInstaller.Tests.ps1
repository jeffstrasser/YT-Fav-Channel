[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SignedInstaller,
    [Parameter(Mandatory = $true)][string]$SignedAppDirectory,
    [Parameter(Mandatory = $true)][version]$Version
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$previous = @{}
foreach ($name in @('CNBCTV_TEST_INSTALLER', 'CNBCTV_TEST_APP_DIRECTORY', 'CNBCTV_TEST_VERSION')) {
    $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}
try {
    $env:CNBCTV_TEST_INSTALLER = (Resolve-Path $SignedInstaller).Path
    $env:CNBCTV_TEST_APP_DIRECTORY = (Resolve-Path $SignedAppDirectory).Path
    $env:CNBCTV_TEST_VERSION = $Version.ToString(4)
    dotnet test (Join-Path $root 'tests\CnbcTv.Tests\CnbcTv.Tests.csproj') --configuration Release `
        --filter 'FullyQualifiedName~UpdateWorkerTests|FullyQualifiedName~UpdateServiceTests.Handoff' --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'Compiled update helper verification failed.' }
    Write-Output 'Compiled helper checks passed, including real package signatures, hashes, versions and file locking. Setup and restart were intercepted; no installation was changed.'
}
finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
}
