#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Dvoroviki.R1.Client
{
    public interface IPayloadProtector
    {
        byte[] Protect(byte[] plaintext);
        byte[] Unprotect(byte[] ciphertext);
    }

    /// <summary>User-bound DPAPI, never machine-wide. No credential/key value leaves the OS.</summary>
    public sealed class WindowsPayloadProtector : IPayloadProtector
    {
        private readonly byte[] entropy;
        public WindowsPayloadProtector(string profileScope)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new PlatformNotSupportedException("A platform secure-storage adapter is required.");
            entropy = Encoding.UTF8.GetBytes("Dvoroviki.R1.Queue.v1:" + profileScope);
        }
        public byte[] Protect(byte[] plaintext) => Transform(plaintext, true);
        public byte[] Unprotect(byte[] ciphertext) => Transform(ciphertext, false);
        private byte[] Transform(byte[] bytes, bool protect)
        {
            if (bytes.Length == 0 || bytes.Length > 3 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(bytes));
            Blob input = Allocate(bytes), extra = Allocate(entropy), output = default;
            try
            {
                const int UiForbidden = 1;
                bool ok = protect ? CryptProtectData(ref input, null, ref extra, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output) :
                    CryptUnprotectData(ref input, IntPtr.Zero, ref extra, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
                if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), "Protected storage could not be read or written; existing data preserved.");
                if (output.Length <= 0 || output.Length > 3 * 1024 * 1024) throw new InvalidOperationException("Invalid protected storage output.");
                var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
            }
            finally
            {
                Clear(input); Clear(extra);
                if (output.Data != IntPtr.Zero) { Wipe(output); LocalFree(output.Data); }
            }
        }
        private static Blob Allocate(byte[] bytes)
        { var value = new Blob { Length = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) }; Marshal.Copy(bytes, 0, value.Data, bytes.Length); return value; }
        private static void Wipe(Blob value)
        { for (int i = 0; i < value.Length; i++) Marshal.WriteByte(value.Data, i, 0); }
        private static void Clear(Blob value)
        { if (value.Data != IntPtr.Zero) { Wipe(value); Marshal.FreeHGlobal(value.Data); } }
        [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectData(ref Blob input, string? description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    }
}
