[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [Parameter(Mandatory = $true)][string]$CertificateThumbprint,
    [Parameter(Mandatory = $true)][string]$SignToolPath
)

. (Join-Path $PSScriptRoot 'Signing.ps1')
Invoke-FileSigning $Path $CertificateThumbprint $SignToolPath
