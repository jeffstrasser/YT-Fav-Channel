[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$CertificateThumbprint,
    [Parameter(Mandatory = $true)][string]$BackupDirectory,
    [switch]$VerifyExisting
)

. (Join-Path $PSScriptRoot 'Signing.ps1')
$certificate = Get-SigningCertificate $CertificateThumbprint
$directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BackupDirectory)
$pfx = Join-Path $directory "$CertificateThumbprint.pfx"
$cer = Join-Path $directory "$CertificateThumbprint.cer"
if ($VerifyExisting) {
    if (-not (Test-Path $pfx -PathType Leaf)) { throw 'No existing PFX backup was found to verify.' }
    Write-Host "Verifying the existing encrypted backup for $($certificate.Subject) in $directory."
    Write-Host 'Enter the password originally used for this backup, never in chat.'
}
else {
    if ((Test-Path $pfx) -or (Test-Path $cer)) { throw 'A backup already exists; refusing to overwrite it. Use -VerifyExisting to verify it.' }
    Write-Host "Creating an encrypted backup for $($certificate.Subject) in $directory."
    Write-Host 'Enter a unique password of at least 16 characters. Keep it in your password manager, never in chat.'
}
$password = Read-Host 'Backup password' -AsSecureString
try {
    if ($password.Length -lt 16) { throw 'Use a password of at least 16 characters.' }
    if (-not (Test-Path $directory)) {
        [void](New-Item $directory -ItemType Directory)
        $acl = [Security.AccessControl.DirectorySecurity]::new()
        $acl.SetAccessRuleProtection($true, $false)
        foreach ($sid in @([Security.Principal.WindowsIdentity]::GetCurrent().User,
            [Security.Principal.SecurityIdentifier]::new('S-1-5-18'))) {
            $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
                $sid, 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow'))
        }
        Set-Acl -LiteralPath $directory -AclObject $acl
    }
    if (-not $VerifyExisting) {
        Export-PfxCertificate -Cert $certificate -FilePath $pfx -Password $password -CryptoAlgorithmOption AES256_SHA256 |
            Out-Null
    }
    $restored = [Security.Cryptography.X509Certificates.X509Certificate2]::new(
        $pfx, $password, [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet)
    try {
        if ($restored.Thumbprint -ne $CertificateThumbprint -or -not $restored.HasPrivateKey) {
            throw 'Backup verification did not recover the expected private key.'
        }
        $key = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($restored)
        $public = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($certificate)
        try {
            $data = [Text.Encoding]::UTF8.GetBytes('FuzzyDoodle signing backup verification')
            $signature = $key.SignData($data, [Security.Cryptography.HashAlgorithmName]::SHA256,
                [Security.Cryptography.RSASignaturePadding]::Pkcs1)
            if (-not $public.VerifyData($data, $signature, [Security.Cryptography.HashAlgorithmName]::SHA256,
                [Security.Cryptography.RSASignaturePadding]::Pkcs1)) {
                throw 'Restored backup key could not produce a valid signature.'
            }
        }
        finally { $key.Dispose(); $public.Dispose() }
    }
    finally { $restored.Dispose() }
    if (-not (Test-Path $cer)) {
        Export-Certificate -Cert $certificate -FilePath $cer | Out-Null
    }
    Write-Host "Encrypted backup restored and verified: $pfx"
    Write-Host 'Copy it to secure offline storage and keep the password separately. No Windows trust settings were changed.'
}
finally { $password.Dispose() }
