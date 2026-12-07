using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

#if UPDATE_HELPER
namespace CnbcTv.Updater
#else
namespace CnbcTv
#endif
{
    public static class InstallerSignature
    {
        public const string PublisherFingerprint = "8060F5E6B0D06EC869C6477773819C5C796018321D502E5373B639F8450684FC";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileInfo
        {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Path;
            public IntPtr Handle;
            public IntPtr Subject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData
        {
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

        public static void Verify(string path)
        {
            var file = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
            IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
            try
            {
                Marshal.StructureToPtr(file, pointer, false);
                var data = new TrustData
                {
                    Size = (uint)Marshal.SizeOf(typeof(TrustData)),
                    UiChoice = 2,
                    UnionChoice = 1,
                    File = pointer,
                    ProviderFlags = 0x1000
                };
                var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                int result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                // This publisher is private: permit only the expected untrusted-root error.
                if (result != 0 && result != unchecked((int)0x800B0109))
                    throw new CryptographicException("Installer signature integrity check failed: 0x" + result.ToString("X8"));
            }
            finally
            {
                Marshal.DestroyStructure(pointer, typeof(FileInfo));
                Marshal.FreeHGlobal(pointer);
            }

            // X509CertificateLoader cannot extract an Authenticode signer from a PE file.
#if NET8_0_OR_GREATER
#pragma warning disable SYSLIB0057
#endif
            using (var certificate = X509Certificate.CreateFromSignedFile(path))
#if NET8_0_OR_GREATER
#pragma warning restore SYSLIB0057
#endif
            using (var sha256 = SHA256.Create())
            {
                string fingerprint = BitConverter.ToString(sha256.ComputeHash(certificate.GetRawCertData())).Replace("-", "");
                if (!String.Equals(fingerprint, PublisherFingerprint, StringComparison.Ordinal))
                    throw new InvalidDataException("The update is not signed by the expected FuzzyDoodle Software certificate.");
            }
        }
    }
}
