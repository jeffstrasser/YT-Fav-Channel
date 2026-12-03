[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$CertificateThumbprint
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$backup = Join-Path $root 'packaging\Backup-SigningCertificate.ps1'
$fixture = Join-Path $root ('artifacts\backup-tests-' + [guid]::NewGuid().ToString('N'))
$pfx = Join-Path $fixture "$CertificateThumbprint.pfx"
$cer = Join-Path $fixture "$CertificateThumbprint.cer"
$testPassword = ConvertTo-SecureString ([guid]::NewGuid().ToString('N')) -AsPlainText -Force
function Read-Host {
    param([string]$Prompt, [switch]$AsSecureString)
    return $testPassword.Copy()
}
try {
    & $backup -CertificateThumbprint $CertificateThumbprint -BackupDirectory $fixture
    $originalHash = (Get-FileHash $pfx -Algorithm SHA256).Hash
    Remove-Item -LiteralPath $cer
    & $backup -CertificateThumbprint $CertificateThumbprint -BackupDirectory $fixture -VerifyExisting
    if ((Get-FileHash $pfx -Algorithm SHA256).Hash -ne $originalHash -or -not (Test-Path $cer)) {
        throw 'Verification changed the private-key backup or did not recover the public certificate.'
    }
    $testPassword.Dispose()
    $testPassword = ConvertTo-SecureString ([guid]::NewGuid().ToString('N')) -AsPlainText -Force
    try {
        & $backup -CertificateThumbprint $CertificateThumbprint -BackupDirectory $fixture -VerifyExisting
        throw 'Incorrect backup password was accepted.'
    }
    catch {
        if ($_.Exception.GetBaseException() -isnot [Security.Cryptography.CryptographicException]) { throw }
    }
    if ((Get-FileHash $pfx -Algorithm SHA256).Hash -ne $originalHash) {
        throw 'Failed verification changed the existing backup.'
    }
    try {
        & $backup -CertificateThumbprint $CertificateThumbprint -BackupDirectory $fixture
        throw 'Existing backup was overwritten.'
    }
    catch {
        if ($_.Exception.Message -notlike '*refusing to overwrite*') { throw }
    }
    Write-Output 'Backup tests passed: encrypted round-trip, existing-backup recovery, wrong-password rejection and overwrite protection.'
}
finally {
    $testPassword.Dispose()
    if (Test-Path $pfx) { Remove-Item -LiteralPath $pfx }
    if (Test-Path $cer) { Remove-Item -LiteralPath $cer }
    if (Test-Path $fixture) { Remove-Item -LiteralPath $fixture }
}
