Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-SigningCertificate([string]$Thumbprint) {
    if ($Thumbprint -notmatch '^[A-Fa-f0-9]{40}$') { throw 'A 40-character certificate thumbprint is required.' }
    $certificate = Get-Item "Cert:\CurrentUser\My\$Thumbprint"
    if (-not $certificate.HasPrivateKey -or $certificate.NotAfter -le (Get-Date) -or
        $certificate.NotBefore -gt (Get-Date) -or
        @($certificate.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq '1.3.6.1.5.5.7.3.3' }).Count -eq 0) {
        throw 'The certificate must have a private key, be current, and permit code signing.'
    }
    return $certificate
}

function Assert-FileSignature([string]$Path, [string]$Thumbprint) {
    if (-not ('CnbcTv.SignatureVerification' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace CnbcTv {
    public static class SignatureVerification {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileInfo {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Path;
            public IntPtr Handle;
            public IntPtr Subject;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData {
            public uint Size;
            public IntPtr PolicyCallback;
            public IntPtr SipClient;
            public uint UiChoice;
            public uint RevocationChecks;
            public uint UnionChoice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr StateData;
            public IntPtr Url;
            public uint ProviderFlags;
            public uint UiContext;
        }
        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
        public static int Verify(string path) {
            var file = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
            IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
            try {
                Marshal.StructureToPtr(file, pointer, false);
                var data = new TrustData {
                    Size = (uint)Marshal.SizeOf(typeof(TrustData)),
                    UiChoice = 2, UnionChoice = 1, File = pointer,
                    ProviderFlags = 0x1000
                };
                var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                return WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            } finally {
                Marshal.DestroyStructure(pointer, typeof(FileInfo));
                Marshal.FreeHGlobal(pointer);
            }
        }
    }
}
'@
    }
    $resolved = (Resolve-Path $Path).Path
    $result = [CnbcTv.SignatureVerification]::Verify($resolved)
    # Private self-signed publishers are intentionally not added to Windows trust stores.
    if ($result -ne 0 -and $result -ne -2146762487) {
        throw ('Authenticode integrity verification failed (0x{0:X8}): {1}' -f $result, $resolved)
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $resolved
    if (-not $signature.SignerCertificate -or $signature.SignerCertificate.Thumbprint -ne $Thumbprint -or
        -not $signature.TimeStamperCertificate) {
        throw "Expected publisher and timestamp signatures were not found: $resolved"
    }
}

function Invoke-FileSigning([string]$Path, [string]$Thumbprint, [string]$SignToolPath,
    [string]$TimestampUrl = 'http://timestamp.digicert.com') {
    [void](Get-SigningCertificate $Thumbprint)
    & $SignToolPath sign /s My /sha1 $Thumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $Path
    if ($LASTEXITCODE -ne 0) { throw "Signing or timestamping failed: $Path" }
    Assert-FileSignature $Path $Thumbprint
}
