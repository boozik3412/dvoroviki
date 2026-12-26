#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
#endif

namespace Dvoroviki.R1.Client
{
    /// <summary>No plaintext fallback. The executing platform selects its OS-bound provider.</summary>
    public static class R1PlatformSecurity
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private static int unityThread;
        private static SynchronizationContext? unityContext;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RememberUnityThread()
        { unityThread = Thread.CurrentThread.ManagedThreadId; unityContext = SynchronizationContext.Current; }
        internal static T JavaCall<T>(Func<T> call)
        {
            if (Thread.CurrentThread.ManagedThreadId == unityThread) return call();
            SynchronizationContext context = unityContext ?? throw new CryptographicException("Unity JNI context unavailable.");
            T result = default!; Exception? failed = null;
            // HTTP AuthenticateAsync resumes on a worker after ConfigureAwait(false).
            // Marshal JNI work to Unity's attached thread, rather than leaving
            // arbitrary ThreadPool threads attached to the VM or calling detached JNI.
            context.Send(_ => { try { result = call(); } catch (Exception error) { failed = error; } }, null);
            if (failed != null) throw new CryptographicException("Protected JNI operation failed; no secret values logged.");
            return result;
        }
#endif
        public static IDeviceProof DeviceProof(string root, bool allowCreate)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidKeystoreDeviceProof(root, allowCreate);
#else
            return new WindowsDeviceProof(root, allowCreate);
#endif
        }
        public static IPayloadProtector PayloadProtector(string scope)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidKeystorePayloadProtector(scope);
#else
            return new WindowsPayloadProtector(scope);
#endif
        }
        public static string ProtectedExtension
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return ".aks1";
#else
                return ".dpapi";
#endif
            }
        }
        internal static string Alias(string purpose, string scope)
        {
            using SHA256 hash = SHA256.Create();
            byte[] value = hash.ComputeHash(Encoding.UTF8.GetBytes(scope));
            return "dvoroviki.r1." + purpose + "." + BitConverter.ToString(value).Replace("-", "").ToLowerInvariant();
        }
    }
#if UNITY_ANDROID && !UNITY_EDITOR
    public sealed class AndroidKeystoreDeviceProof : IDeviceProof
    {
        private readonly string alias;
        private bool disposed;
        public AndroidKeystoreDeviceProof(string root, bool allowCreate)
        {
            string normalized = MvpMigration.SafeRoot(root);
            alias = R1PlatformSecurity.Alias("p256", normalized);
            try
            {
                R1PlatformSecurity.JavaCall(() =>
                {
                    using var bridge = new AndroidJavaClass("com.dvoroviki.r1.SecureBridge");
                    bridge.CallStatic("ensureSigning", alias, allowCreate); return true;
                });
            }
            catch { throw new CryptographicException("Protected device identity unavailable; original data preserved."); }
        }
        public string PublicKeySpkiBase64
        {
            get
            {
                if (disposed) throw new ObjectDisposedException(nameof(AndroidKeystoreDeviceProof));
                try { return R1PlatformSecurity.JavaCall(() =>
                { using var bridge = new AndroidJavaClass("com.dvoroviki.r1.SecureBridge"); return bridge.CallStatic<string>("publicSpki", alias); }); }
                catch { throw new CryptographicException("Protected public identity unavailable."); }
            }
        }
        public string Sign(string signingText)
        {
            if (disposed) throw new ObjectDisposedException(nameof(AndroidKeystoreDeviceProof));
            if (string.IsNullOrEmpty(signingText) || signingText.Length > 2048) throw new ArgumentException("Bounded canonical challenge required.");
            try { return R1PlatformSecurity.JavaCall(() =>
            { if (disposed) throw new ObjectDisposedException(nameof(AndroidKeystoreDeviceProof)); using var bridge = new AndroidJavaClass("com.dvoroviki.r1.SecureBridge"); return bridge.CallStatic<string>("signP1363", alias, signingText); }); }
            catch { throw new CryptographicException("Protected device proof failed."); }
        }
        public void Dispose() { disposed = true; }
    }
    public sealed class AndroidKeystorePayloadProtector : IPayloadProtector
    {
        private readonly string scope, alias;
        public AndroidKeystorePayloadProtector(string scope)
        {
            if (string.IsNullOrEmpty(scope) || scope.Length > 4096) throw new ArgumentException("Protected scope required.");
            this.scope = scope; alias = R1PlatformSecurity.Alias("aes", scope);
        }
        public byte[] Protect(byte[] plaintext) => Transform(plaintext, true);
        public byte[] Unprotect(byte[] ciphertext) => Transform(ciphertext, false);
        private byte[] Transform(byte[] bytes, bool protect)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 3 * 1024 * 1024 + (protect ? 0 : 32)) throw new ArgumentOutOfRangeException(nameof(bytes));
            try
            {
                return R1PlatformSecurity.JavaCall(() =>
                {
                    // Java byte is signed. Preserve the raw bits while using the
                    // supported Unity JNI array mapping in both directions.
                    var javaInput = new sbyte[bytes.Length]; Buffer.BlockCopy(bytes, 0, javaInput, 0, bytes.Length);
                    using var bridge = new AndroidJavaClass("com.dvoroviki.r1.SecureBridge");
                    sbyte[] javaOutput = bridge.CallStatic<sbyte[]>(protect ? "protect" : "unprotect", alias, scope, javaInput);
                    var result = new byte[javaOutput.Length]; Buffer.BlockCopy(javaOutput, 0, result, 0, result.Length); return result;
                });
            }
            catch { throw new CryptographicException("Protected record could not be read or written; no fallback and no data reset."); }
        }
    }
#endif
}
