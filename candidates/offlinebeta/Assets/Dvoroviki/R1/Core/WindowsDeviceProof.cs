#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Dvoroviki.R1.Client
{
    public interface IDeviceProof : IDisposable
    {
        string PublicKeySpkiBase64 { get; }
        string Sign(string signingText);
    }
    public sealed class WindowsDeviceProof : IDeviceProof
    {
        private IntPtr algorithm, key;
        private readonly object handleGate = new object();
        public WindowsDeviceProof(string ownedRoot, bool allowCreate)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new PlatformNotSupportedException("Use the device's secure proof adapter.");
            string root = MvpMigration.SafeRoot(ownedRoot);
            string path = MvpMigration.Contained(root, "device-proof.dpapi");
            var protector = new WindowsPayloadProtector("device-proof:" + MvpMigration.Hash(Encoding.UTF8.GetBytes(root)));
            try
            {
                Check(BCryptOpenAlgorithmProvider(out algorithm, "ECDSA_P256", null, 0));
                if (File.Exists(path))
                {
                    if (new FileInfo(path).Length > 8192) throw new InvalidDataException("Device proof record exceeds bounds.");
                    byte[] privateBlob = protector.Unprotect(File.ReadAllBytes(path));
                    try
                    {
                        if (privateBlob.Length != 104 || BitConverter.ToUInt32(privateBlob, 0) != 0x32534345 || BitConverter.ToInt32(privateBlob, 4) != 32)
                            throw new InvalidDataException("Invalid stored P256 device identity; never regenerate silently.");
                        Check(BCryptImportKeyPair(algorithm, IntPtr.Zero, "ECCPRIVATEBLOB", out key, privateBlob, privateBlob.Length, 0));
                    }
                    finally { Array.Clear(privateBlob, 0, privateBlob.Length); }
                }
                else
                {
                    if (!allowCreate) throw new InvalidDataException("Existing device identity is missing; explicit recovery is required.");
                    Check(BCryptGenerateKeyPair(algorithm, out key, 256, 0)); Check(BCryptFinalizeKeyPair(key, 0));
                    byte[] privateBlob = Export("ECCPRIVATEBLOB");
                    byte[] encrypted;
                    try { encrypted = protector.Protect(privateBlob); }
                    finally { Array.Clear(privateBlob, 0, privateBlob.Length); }
                    Directory.CreateDirectory(root); MvpMigration.VerifyAncestors(path);
                    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { file.Write(encrypted, 0, encrypted.Length); file.Flush(true); }
                }
            }
            catch { Dispose(); throw; }
        }
        public string PublicKeySpkiBase64
        {
            get
            {
                byte[] blob = Export("ECCPUBLICBLOB");
                if (blob.Length != 72 || BitConverter.ToUInt32(blob, 0) != 0x31534345 || BitConverter.ToInt32(blob, 4) != 32)
                    throw new CryptographicException("Unexpected public P256 shape.");
                // DER SubjectPublicKeyInfo: id-ecPublicKey, prime256v1, uncompressed point.
                byte[] prefix = { 0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x02, 0x01,
                    0x06, 0x08, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00, 0x04 };
                byte[] spki = new byte[prefix.Length + 64];
                Buffer.BlockCopy(prefix, 0, spki, 0, prefix.Length); Buffer.BlockCopy(blob, 8, spki, prefix.Length, 64);
                return Convert.ToBase64String(spki);
            }
        }
        public string Sign(string signingText)
        {
            lock (handleGate)
            {
            if (key == IntPtr.Zero) throw new ObjectDisposedException(nameof(WindowsDeviceProof));
            if (string.IsNullOrEmpty(signingText) || signingText.Length > 2048) throw new ArgumentException("Challenge text exceeds the canonical bound.");
            byte[] hash;
            using (SHA256 sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(signingText));
            byte[] signature = new byte[64];
            Check(BCryptSignHash(key, IntPtr.Zero, hash, hash.Length, signature, signature.Length, out int size, 0));
            if (size != 64) throw new CryptographicException("Unexpected P1363 signature shape.");
            return Convert.ToBase64String(signature);
            }
        }
        private byte[] Export(string format)
        {
            lock (handleGate)
            {
            if (key == IntPtr.Zero) throw new ObjectDisposedException(nameof(WindowsDeviceProof));
            Check(BCryptExportKey(key, IntPtr.Zero, format, null, 0, out int size, 0));
            if (size <= 0 || size > 4096) throw new CryptographicException("Native device key bound.");
            byte[] value = new byte[size]; Check(BCryptExportKey(key, IntPtr.Zero, format, value, value.Length, out int written, 0));
            if (written != value.Length) throw new CryptographicException("Incomplete native key record."); return value;
            }
        }
        private static void Check(int status)
        { if (status != 0) throw new CryptographicException("Windows device proof operation failed: " + status.ToString("X8")); }
        public void Dispose()
        {
            lock (handleGate)
            {
            if (key != IntPtr.Zero) { BCryptDestroyKey(key); key = IntPtr.Zero; }
            if (algorithm != IntPtr.Zero) { BCryptCloseAlgorithmProvider(algorithm, 0); algorithm = IntPtr.Zero; }
            GC.SuppressFinalize(this);
            }
        }
        ~WindowsDeviceProof() { Dispose(); }
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] private static extern int BCryptOpenAlgorithmProvider(out IntPtr handle, string algorithm, string? implementation, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptCloseAlgorithmProvider(IntPtr handle, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptGenerateKeyPair(IntPtr algorithm, out IntPtr key, int length, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptFinalizeKeyPair(IntPtr key, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptDestroyKey(IntPtr key);
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] private static extern int BCryptExportKey(IntPtr key, IntPtr exportKey, string type, [Out] byte[]? output, int outputLength, out int result, int flags);
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] private static extern int BCryptImportKeyPair(IntPtr algorithm, IntPtr importKey, string type, out IntPtr key, byte[] input, int inputLength, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptSignHash(IntPtr key, IntPtr padding, byte[] hash, int hashLength, [Out] byte[] output, int outputLength, out int result, int flags);
    }
}
