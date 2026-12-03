[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$WindowsSdkBin
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $root 'packaging\Build-Store.ps1'
$output = Join-Path $root ('artifacts\store-tests-' + [guid]::NewGuid().ToString('N'))
$parameters = @{
    IdentityName = 'StorePreparation.CnbcTv'
    Publisher = 'CN=StorePreparation'
    PublisherDisplayName = 'Test publisher & validation'
    DisplayName = 'Store preparation & validation'
    PackageVersion = '4.0.0.0'
    WindowsSdkBin = $WindowsSdkBin
    OutputDirectory = $output
}

$cases = @(
    @{ Override = @{ PackageVersion = '4.0.0.1' }; Error = 'final .0' },
    @{ Override = @{ PackageVersion = '0.1.0.0' }; Error = 'positive major version' },
    @{ Override = @{ PackageVersion = '4.0.65535.0' }; Error = '.NET assembly metadata' },
    @{ Override = @{ PackageVersion = '999999999999999999999.0.0.0' }; Error = '.NET assembly metadata' },
    @{ Override = @{ IdentityName = 'REPLACE_WITH_PARTNER_CENTER_IDENTITY' }; Error = 'not placeholders' },
    @{ Override = @{ IdentityName = '..\invalid' }; Error = 'package identity' },
    @{ Override = @{ Publisher = 'Not a publisher' }; Error = 'exact CN=' }
)
foreach ($case in $cases) {
    $invalid = $parameters.Clone()
    foreach ($key in $case.Override.Keys) { $invalid[$key] = $case.Override[$key] }
    try {
        & $build @invalid
        throw 'Invalid package input was accepted.'
    }
    catch {
        if ($_.Exception.Message -notlike "*$($case.Error)*") { throw }
    }
    if (Test-Path $output) { throw 'Invalid input created build output.' }
}

& $build @parameters
try {
    & $build @parameters
    throw 'Existing output directory was accepted.'
}
catch {
    if ($_.Exception.Message -notlike '*Output directory already exists*') { throw }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
function Read-PackageXml([string]$Path, [string]$Entry) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $file = $archive.GetEntry($Entry)
        if (-not $file) { throw "Missing $Entry in $Path" }
        $reader = [IO.StreamReader]::new($file.Open())
        try { return [xml]$reader.ReadToEnd() }
        finally { $reader.Dispose() }
    }
    finally { $archive.Dispose() }
}

$bundle = Read-PackageXml (Join-Path $output 'CnbcTv-4.0.0.0.msixbundle') 'AppxMetadata/AppxBundleManifest.xml'
$payloads = @($bundle.Bundle.Packages.Package)
if ($payloads.Count -ne 3) { throw 'The bundle must contain exactly three architecture packages.' }
foreach ($architecture in @('x64', 'arm64', 'x86')) {
    if (@($payloads | Where-Object { $_.Architecture -eq $architecture }).Count -ne 1) {
        throw "Missing or duplicate bundle architecture: $architecture"
    }
    $package = Join-Path $output "packages\CnbcTv-4.0.0.0-$architecture.msix"
    $manifest = Read-PackageXml $package 'AppxManifest.xml'
    if ($manifest.Package.Identity.Name -ne $parameters.IdentityName -or
        $manifest.Package.Identity.Publisher -ne $parameters.Publisher -or
        $manifest.Package.Identity.Version -ne $parameters.PackageVersion -or
        $manifest.Package.Identity.ProcessorArchitecture -ne $architecture -or
        $manifest.Package.Properties.DisplayName -ne $parameters.DisplayName -or
        $manifest.Package.Properties.PublisherDisplayName -ne $parameters.PublisherDisplayName) {
        throw "Package identity, XML escaping or architecture mismatch: $architecture"
    }
}
Write-Output "Store packaging tests passed: input guards, stale-output protection, and three-architecture bundle. Output: $output"
