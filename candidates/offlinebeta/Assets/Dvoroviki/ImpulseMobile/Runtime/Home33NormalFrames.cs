#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    // Numeric data only: one decoded native post-normal frame, never a fan solver.
    public sealed class Home33NormalFrames
    {
        private readonly string root;
        private readonly string[] hashes;
        private readonly byte[] decoded;
        private readonly Vector3[] vectors;
        private readonly int[] cornerMap;
        private readonly bool[] verified = new bool[120];
        private readonly long[] verifiedLengths = new long[120], verifiedWrites = new long[120];
        public int VectorCount => vectors.Length;
        public int ZeroCount { get; private set; }
        public long CompressedBytes { get; }
        public int DecodedBytes => decoded.Length;
        public int CornerCount => cornerMap.Length;

        public Home33NormalFrames(string packageRoot, string[] hashes, int vectorCount,
            byte[] mapping, string mappingSha256, int cornerCount = 354188)
        {
            if (!BitConverter.IsLittleEndian || string.IsNullOrWhiteSpace(packageRoot) || hashes == null ||
                hashes.Length != 120 ||
                (cornerCount != 354188 && cornerCount != 47073) ||
                vectorCount < 1 || vectorCount > cornerCount || mapping == null ||
                mapping.Length != cornerCount * 4)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Verify(mapping, mappingSha256);
            cornerMap = new int[cornerCount];
            for (int i = 0; i < cornerMap.Length; i++)
            {
                uint value = BitConverter.ToUInt32(mapping, i * 4);
                if (value >= vectorCount)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                cornerMap[i] = (int)value;
            }
            root = Path.GetFullPath(packageRoot);
            this.hashes = (string[])hashes.Clone();
            long bytes = 0;
            for (int i = 0; i < 120; i++)
            {
                if (hashes[i] == null || hashes[i].Length != 64)
                    throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
                long length = new FileInfo(FramePath(i)).Length;
                if (length < 1 || length > 5000000)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                bytes += length;
            }
            CompressedBytes = bytes;
            decoded = new byte[checked(vectorCount * 12)];
            vectors = new Vector3[vectorCount];
        }

        public int VectorIndex(int corner) => cornerMap[corner];

        // Caller uploads immediately; returned scratch is reused on the next frame.
        public Vector3[] Decode(int ordinal)
        {
            if ((uint)ordinal >= 120) throw new ArgumentOutOfRangeException(nameof(ordinal));
            using (var input = new FileStream(FramePath(ordinal), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length < 1 || input.Length > 5000000)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                long writeStamp = File.GetLastWriteTimeUtc(FramePath(ordinal)).Ticks;
                if (!verified[ordinal] || verifiedLengths[ordinal] != input.Length || verifiedWrites[ordinal] != writeStamp)
                {
                    using var sha = SHA256.Create();
                    string actual = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
                    if (!string.Equals(actual, hashes[ordinal], StringComparison.OrdinalIgnoreCase))
                        throw new MobilePackageException(MobileLoadFailure.HashMismatch);
                    verified[ordinal] = true; verifiedLengths[ordinal] = input.Length; verifiedWrites[ordinal] = writeStamp;
                }
                input.Position = 0;
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                int offset = 0;
                while (offset < decoded.Length)
                {
                    int read = gzip.Read(decoded, offset, decoded.Length - offset);
                    if (read == 0) throw new MobilePackageException(MobileLoadFailure.FileSize);
                    offset += read;
                }
                if (gzip.ReadByte() != -1)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
            }
            ZeroCount = 0;
            for (int i = 0; i < vectors.Length; i++)
            {
                int offset = i * 12;
                var n = new Vector3(BitConverter.ToSingle(decoded, offset),
                    BitConverter.ToSingle(decoded, offset + 4),
                    BitConverter.ToSingle(decoded, offset + 8));
                if (!Finite(n)) throw new MobilePackageException(MobileLoadFailure.NonFinite);
                if (n.sqrMagnitude == 0f) ZeroCount++;
                vectors[i] = n; // Exact raw POST_LOCAL float32; per-renderer basis is applied only in the shader.
            }
            return vectors;
        }

        private string FramePath(int ordinal) => Path.Combine(root, $"normal-{ordinal:D3}.f32.gz");

        private static bool Finite(Vector3 n) =>
            !float.IsNaN(n.x) && !float.IsInfinity(n.x) &&
            !float.IsNaN(n.y) && !float.IsInfinity(n.y) &&
            !float.IsNaN(n.z) && !float.IsInfinity(n.z);

        private static void Verify(byte[] value, string expected)
        {
            if (expected == null || expected.Length != 64)
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            using var sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(value)).Replace("-", "");
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new MobilePackageException(MobileLoadFailure.HashMismatch);
        }
    }
}
