#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Dvoroviki.ImpulseDataPilot
{
    /// <summary>Reads pinned numeric data. It does not evaluate or port native normal algorithms.</summary>
    public static class ImpulseDataReader
    {
        private const long MaxPackageBytes = 64L * 1024L * 1024L;
        private const long MaxAggregateRawBytes = 256L * 1024L * 1024L;
        private const long MaxBlockBytes = 64L * 1024L * 1024L;
        private const int MaxManifestBytes = 64 * 1024 * 1024;
        private const long MaxCount = 4_000_000L;
        private const int MaxBlocks = 128;
        private const int MaxSnapshots = 13;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly uint[] CrcTable = MakeCrcTable();

        public static bool TryRead(string packageRoot, ImpulseDataExpectedPins pins,
            out ImpulseDataPackage? package, out ImpulseDataReadError error)
        {
            package = null;
            error = ImpulseDataReadError.None;
            try
            {
                package = ReadVerified(packageRoot, pins);
                return true;
            }
            catch (PilotDataException failure)
            { error = failure.Code; return false; }
            catch (Exception failure) when (failure is IOException ||
                                            failure is UnauthorizedAccessException)
            { error = ImpulseDataReadError.IoFailure; return false; }
            catch (Exception failure) when (failure is ArgumentException ||
                                            failure is OverflowException)
            { error = ImpulseDataReadError.ManifestInvalid; return false; }
        }

        private static ImpulseDataPackage ReadVerified(string packageRoot,
            ImpulseDataExpectedPins pins)
        {
            if (string.IsNullOrWhiteSpace(packageRoot) ||
                !Path.IsPathFullyQualified(packageRoot) ||
                !IsHex(pins.ManifestSha256, 64) ||
                !IsHex(pins.SourceCommit, 40) ||
                !IsHex(pins.SourceContractSha256, 64))
                Fail(ImpulseDataReadError.InvalidArgument);
            string root = Path.GetFullPath(packageRoot);
            if (!Directory.Exists(root)) Fail(ImpulseDataReadError.MissingFile);
            CheckNoReparseParents(root);
            string manifestPath = Path.Combine(root, "manifest.json");
            if (!File.Exists(manifestPath)) Fail(ImpulseDataReadError.MissingFile);
            if ((File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
                Fail(ImpulseDataReadError.UnsafePath);
            long manifestLength = new FileInfo(manifestPath).Length;
            if (manifestLength <= 0 || manifestLength > MaxManifestBytes)
                Fail(ImpulseDataReadError.ManifestTooLarge);
            byte[] manifestBytes = File.ReadAllBytes(manifestPath);
            if (manifestBytes.Length != manifestLength)
                Fail(ImpulseDataReadError.IoFailure);
            if (!StringEquals(Hash(manifestBytes), pins.ManifestSha256))
                Fail(ImpulseDataReadError.ManifestHashMismatch);
            ImpulseDataManifestDto manifest;
            string manifestJson;
            try
            {
                manifestJson = StrictUtf8.GetString(manifestBytes);
                manifest = JsonUtility.FromJson<ImpulseDataManifestDto>(manifestJson);
            }
            catch (Exception failure) when (failure is DecoderFallbackException ||
                                            failure is ArgumentException)
            { throw new PilotDataException(ImpulseDataReadError.ManifestInvalid); }
            if (manifest == null || manifest.schema != "DV-IMPULSE-DATA-PILOT-001" ||
                !manifest.data_only || manifest.mesh_id != "Impulse_Base" ||
                manifest.coordinate_space != "native_mesh_local" ||
                manifest.blocks == null || manifest.topology == null ||
                manifest.snapshots == null)
                Fail(ImpulseDataReadError.ManifestInvalid);
            if (!IsHex(manifest.source_commit, 40) ||
                !IsHex(manifest.source_contract_sha256, 64) ||
                !StringEquals(manifest.source_commit, pins.SourceCommit) ||
                !StringEquals(manifest.source_contract_sha256,
                    pins.SourceContractSha256))
                Fail(ImpulseDataReadError.ProvenanceMismatch);
            // JsonUtility rounds JSON numbers to float precision in some Unity
            // serialization paths. Parse only the pinned 16-number basis from
            // the original UTF-8 lexemes before verifying its float64 SHA.
            Matrix4x4 basis = ValidateBasis(ParseExactBasis(manifestJson),
                manifest.basis_sha256);

            if (manifest.blocks.Length < 1 || manifest.blocks.Length > MaxBlocks ||
                manifest.snapshots.Length < 1 || manifest.snapshots.Length > MaxSnapshots)
                Fail(ImpulseDataReadError.CountLimit);
            var declarations = new Dictionary<string, ImpulseDataBlockDto>(StringComparer.Ordinal);
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            long storedTotal = manifestBytes.Length, rawTotal = 0L;
            foreach (ImpulseDataBlockDto block in manifest.blocks)
            {
                if (block == null || string.IsNullOrWhiteSpace(block.id) ||
                    declarations.ContainsKey(block.id) ||
                    (block.kind != "float32x3" && block.kind != "uint32") ||
                    block.compression != "gzip" ||
                    !IsHex(block.raw_sha256, 64) || !IsHex(block.stored_sha256, 64))
                    Fail(ImpulseDataReadError.ManifestInvalid);
                if (block.count < 1 || block.count > MaxCount)
                    Fail(ImpulseDataReadError.CountLimit);
                long width = block.kind == "float32x3" ? 12L : 4L;
                long calculated;
                try { calculated = checked(block.count * width); }
                catch (OverflowException) { throw new PilotDataException(ImpulseDataReadError.CountLimit); }
                if (block.raw_bytes != calculated || block.stored_bytes < 18)
                    Fail(ImpulseDataReadError.BlockShape);
                if (block.raw_bytes > MaxBlockBytes || block.stored_bytes > MaxPackageBytes)
                    Fail(ImpulseDataReadError.PackageLimit);
                try
                {
                    rawTotal = checked(rawTotal + block.raw_bytes);
                    storedTotal = checked(storedTotal + block.stored_bytes);
                }
                catch (OverflowException) { throw new PilotDataException(ImpulseDataReadError.PackageLimit); }
                if (rawTotal > MaxAggregateRawBytes || storedTotal > MaxPackageBytes)
                    Fail(ImpulseDataReadError.PackageLimit);
                string path = SafeBlockPath(root, block.relative_path);
                if (paths.ContainsKey(path)) Fail(ImpulseDataReadError.ManifestInvalid);
                paths.Add(path, block.id);
                declarations.Add(block.id, block);
            }
            CheckExactPackageFiles(root, manifestPath, paths);

            var raw = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (ImpulseDataBlockDto block in manifest.blocks)
            {
                string path = SafeBlockPath(root, block.relative_path);
                byte[] bytes = ReadBlock(path, block);
                if (block.kind == "float32x3") ScanFiniteVectors(bytes, (int)block.count);
                raw.Add(block.id, bytes);
            }

            ImpulseDataTopologyDto topology = manifest.topology;
            if (topology.vertex_count < 1 || topology.corner_count < 1 ||
                topology.vertex_count > MaxCount || topology.corner_count > MaxCount)
                Fail(ImpulseDataReadError.CountLimit);
            ImpulseDataBlockDto cornerBlock = RequireBlock(declarations,
                topology.corner_vertex_block, "uint32", topology.corner_count);
            int[] cornerVertices = ReadUint32(raw[cornerBlock.id], topology.corner_count);
            foreach (int vertex in cornerVertices)
                if (vertex >= topology.vertex_count)
                    Fail(ImpulseDataReadError.IndexOutOfRange);
            if (!manifest.topology_ready && !string.IsNullOrEmpty(topology.triangle_corner_block))
                Fail(ImpulseDataReadError.SnapshotInvalid);
            if (manifest.topology_ready && !string.IsNullOrEmpty(topology.triangle_corner_block))
                ValidateTriangles(declarations, raw, topology.triangle_corner_block,
                    topology.corner_count);

            var specs = new ImpulseDataSnapshotSpec[manifest.snapshots.Length];
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < manifest.snapshots.Length; i++)
            {
                ImpulseDataSnapshotDto row = manifest.snapshots[i];
                if (row == null || string.IsNullOrWhiteSpace(row.id) ||
                    string.IsNullOrWhiteSpace(row.action) || !seenIds.Add(row.id) ||
                    row.frame < 0 || row.expression < 0 ||
                    !Finite(row.subframe) || !Finite(row.intensity) ||
                    (row.stage != "raw" && row.stage != "pre" && row.stage != "post"))
                    Fail(ImpulseDataReadError.SnapshotInvalid);
                RequireBlock(declarations, row.positions_block, "float32x3",
                    topology.vertex_count);
                if (row.normal_encoding == "direct_f32")
                {
                    RequireBlock(declarations, row.normals_block, "float32x3",
                        topology.corner_count);
                    if (!string.IsNullOrEmpty(row.normal_indices_block))
                        Fail(ImpulseDataReadError.SnapshotInvalid);
                }
                else if (row.normal_encoding == "indexed_f32")
                {
                    ImpulseDataBlockDto pool = RequireBlock(declarations,
                        row.normals_block, "float32x3", null);
                    ImpulseDataBlockDto indices = RequireBlock(declarations,
                        row.normal_indices_block, "uint32", topology.corner_count);
                    foreach (int index in ReadUint32(raw[indices.id], topology.corner_count))
                        if (index >= pool.count)
                            Fail(ImpulseDataReadError.IndexOutOfRange);
                }
                else Fail(ImpulseDataReadError.SnapshotInvalid);
                string triangles = !string.IsNullOrEmpty(row.triangle_corner_block) ?
                    row.triangle_corner_block : topology.triangle_corner_block;
                if (!manifest.topology_ready)
                {
                    if (!string.IsNullOrEmpty(triangles))
                        Fail(ImpulseDataReadError.SnapshotInvalid);
                }
                else
                {
                    if (string.IsNullOrEmpty(triangles))
                        Fail(ImpulseDataReadError.SnapshotInvalid);
                    ValidateTriangles(declarations, raw, triangles, topology.corner_count);
                }
                specs[i] = new ImpulseDataSnapshotSpec {
                    Id = row.id, Action = row.action, Stage = row.stage,
                    Frame = row.frame, Subframe = row.subframe,
                    Expression = row.expression, Intensity = row.intensity,
                    PositionsBlock = row.positions_block,
                    NormalEncoding = row.normal_encoding,
                    NormalsBlock = row.normals_block,
                    NormalIndicesBlock = row.normal_indices_block ?? string.Empty,
                    TriangleBlock = row.triangle_corner_block ?? string.Empty
                };
            }
            return new ImpulseDataPackage(manifest.source_commit,
                manifest.source_contract_sha256, topology.vertex_count,
                topology.corner_count, manifest.topology_ready, raw, specs,
                cornerVertices, topology.triangle_corner_block ?? string.Empty, basis);
        }

        private static Matrix4x4 ValidateBasis(double[] values, string expectedSha)
        {
            if (values == null || values.Length != 16 || !IsHex(expectedSha, 64))
                Fail(ImpulseDataReadError.BasisInvalid);
            byte[] bytes = new byte[16 * sizeof(double)];
            var result = new Matrix4x4();
            for (int index = 0; index < 16; index++)
            {
                if (!Finite(values[index])) Fail(ImpulseDataReadError.BasisInvalid);
                byte[] encoded = BitConverter.GetBytes(values[index]);
                if (!BitConverter.IsLittleEndian) Array.Reverse(encoded);
                Buffer.BlockCopy(encoded, 0, bytes, index * sizeof(double), sizeof(double));
                float value = (float)values[index];
                if (float.IsNaN(value) || float.IsInfinity(value))
                    Fail(ImpulseDataReadError.BasisInvalid);
                result[index / 4, index % 4] = value;
            }
            if (!StringEquals(Hash(bytes), expectedSha) ||
                Math.Abs(values[12]) > 1e-6 || Math.Abs(values[13]) > 1e-6 ||
                Math.Abs(values[14]) > 1e-6 || Math.Abs(values[15] - 1d) > 1e-6 ||
                !Finite(result.determinant) || Math.Abs(result.determinant) < 1e-8f)
                Fail(ImpulseDataReadError.BasisInvalid);
            return result;
        }

        private static double[] ParseExactBasis(string json)
        {
            const string key = "\"native_to_unity_basis_row_major\"";
            int at = json.IndexOf(key, StringComparison.Ordinal);
            if (at < 0 || json.IndexOf(key, at + key.Length,
                    StringComparison.Ordinal) >= 0)
                Fail(ImpulseDataReadError.BasisInvalid);
            int cursor = at + key.Length;
            while (cursor < json.Length && char.IsWhiteSpace(json[cursor])) cursor++;
            if (cursor >= json.Length || json[cursor++] != ':')
                Fail(ImpulseDataReadError.BasisInvalid);
            while (cursor < json.Length && char.IsWhiteSpace(json[cursor])) cursor++;
            if (cursor >= json.Length || json[cursor++] != '[')
                Fail(ImpulseDataReadError.BasisInvalid);
            int stop = json.IndexOf(']', cursor);
            if (stop < 0) Fail(ImpulseDataReadError.BasisInvalid);
            string[] numbers = json.Substring(cursor, stop - cursor).Split(',');
            if (numbers.Length != 16) Fail(ImpulseDataReadError.BasisInvalid);
            var values = new double[16];
            for (int i = 0; i < values.Length; i++)
                if (!double.TryParse(numbers[i].Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out values[i]) || !Finite(values[i]))
                    Fail(ImpulseDataReadError.BasisInvalid);
            return values;
        }

        private static ImpulseDataBlockDto RequireBlock(
            Dictionary<string, ImpulseDataBlockDto> declarations,
            string id, string kind, long? count)
        {
            if (string.IsNullOrEmpty(id))
                Fail(ImpulseDataReadError.BlockShape);
            if (!declarations.TryGetValue(id, out ImpulseDataBlockDto? block) ||
                block == null || block.kind != kind ||
                (count.HasValue && block.count != count.Value))
                Fail(ImpulseDataReadError.BlockShape);
            return block!;
        }

        private static void ValidateTriangles(
            Dictionary<string, ImpulseDataBlockDto> declarations,
            Dictionary<string, byte[]> raw, string id, int cornerCount)
        {
            ImpulseDataBlockDto block = RequireBlock(declarations, id, "uint32", null);
            if (block.count < 3 || block.count % 3 != 0)
                Fail(ImpulseDataReadError.BlockShape);
            foreach (int corner in ReadUint32(raw[id], (int)block.count))
                if (corner >= cornerCount)
                    Fail(ImpulseDataReadError.IndexOutOfRange);
        }

        internal static Vector3[] ReadFloat3(byte[] raw, int count)
        {
            var vectors = new Vector3[count];
            using var reader = new BinaryReader(new MemoryStream(raw, false));
            for (int i = 0; i < count; i++)
                vectors[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(),
                    reader.ReadSingle());
            return vectors;
        }

        internal static int[] ReadUint32(byte[] raw, int count)
        {
            var values = new int[count];
            using var reader = new BinaryReader(new MemoryStream(raw, false));
            for (int i = 0; i < count; i++)
            {
                uint value = reader.ReadUInt32();
                if (value > int.MaxValue) Fail(ImpulseDataReadError.IndexOutOfRange);
                values[i] = (int)value;
            }
            return values;
        }

        private static void ScanFiniteVectors(byte[] raw, int count)
        {
            using var reader = new BinaryReader(new MemoryStream(raw, false));
            for (int i = 0; i < count * 3; i++)
            {
                float value = reader.ReadSingle();
                if (float.IsNaN(value) || float.IsInfinity(value))
                    Fail(ImpulseDataReadError.NonFinite);
            }
        }

        private static byte[] ReadBlock(string path, ImpulseDataBlockDto block)
        {
            if (!File.Exists(path)) Fail(ImpulseDataReadError.MissingFile);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                Fail(ImpulseDataReadError.UnsafePath);
            if (new FileInfo(path).Length != block.stored_bytes)
                Fail(ImpulseDataReadError.StoredMismatch);
            byte[] stored = File.ReadAllBytes(path);
            if (stored.Length != block.stored_bytes ||
                !StringEquals(Hash(stored), block.stored_sha256))
                Fail(ImpulseDataReadError.StoredMismatch);
            if (stored.Length < 18 || stored[0] != 0x1f || stored[1] != 0x8b ||
                stored[2] != 8)
                Fail(ImpulseDataReadError.CompressionInvalid);
            byte[] raw;
            try
            {
                using var input = new SingleByteReadStream(new MemoryStream(stored, false));
                using var gzip = new GZipStream(input, CompressionMode.Decompress, true);
                using var output = new MemoryStream((int)block.raw_bytes);
                var chunk = new byte[8192];
                int n;
                while ((n = gzip.Read(chunk, 0, chunk.Length)) != 0)
                {
                    if (output.Length + n > block.raw_bytes)
                        Fail(ImpulseDataReadError.CompressionOverflow);
                    output.Write(chunk, 0, n);
                }
                if (input.BytesRead != stored.Length)
                    Fail(ImpulseDataReadError.CompressionInvalid);
                raw = output.ToArray();
            }
            catch (Exception failure) when (failure is InvalidDataException ||
                                            failure is IOException)
            { throw new PilotDataException(ImpulseDataReadError.CompressionInvalid); }
            if (raw.Length != block.raw_bytes)
                Fail(ImpulseDataReadError.RawMismatch);
            uint expectedCrc = Uint32(stored, stored.Length - 8);
            uint expectedSize = Uint32(stored, stored.Length - 4);
            if (expectedCrc != Crc32(raw) || expectedSize != (uint)raw.Length)
                Fail(ImpulseDataReadError.CompressionInvalid);
            if (!StringEquals(Hash(raw), block.raw_sha256))
                Fail(ImpulseDataReadError.RawMismatch);
            return raw;
        }

        private static string SafeBlockPath(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || relative.IndexOf('\\') >= 0 ||
                relative.IndexOf(':') >= 0 || Path.IsPathRooted(relative))
                Fail(ImpulseDataReadError.UnsafePath);
            foreach (string part in relative.Split('/'))
                if (part.Length == 0 || part == "." || part == ".." ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    Fail(ImpulseDataReadError.UnsafePath);
            string path = Path.GetFullPath(Path.Combine(root,
                relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) +
                    Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                Fail(ImpulseDataReadError.UnsafePath);
            CheckNoReparseParents(Path.GetDirectoryName(path)!);
            return path;
        }

        private static void CheckNoReparseParents(string path)
        {
            DirectoryInfo? cursor = new DirectoryInfo(path);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    Fail(ImpulseDataReadError.UnsafePath);
                cursor = cursor.Parent;
            }
        }

        private static void CheckExactPackageFiles(string root, string manifestPath,
            Dictionary<string, string> paths)
        {
            var expected = new HashSet<string>(paths.Keys, StringComparer.OrdinalIgnoreCase)
                { manifestPath };
            var directories = new Stack<DirectoryInfo>();
            directories.Push(new DirectoryInfo(root));
            while (directories.Count != 0)
            {
                DirectoryInfo directory = directories.Pop();
                foreach (FileSystemInfo item in directory.EnumerateFileSystemInfos())
                {
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                        Fail(ImpulseDataReadError.UnsafePath);
                    if (item is DirectoryInfo child) directories.Push(child);
                    else if (item is FileInfo file)
                    {
                        if (!expected.Remove(file.FullName))
                            Fail(ImpulseDataReadError.UnexpectedFile);
                    }
                    else Fail(ImpulseDataReadError.UnexpectedFile);
                }
            }
            if (expected.Count != 0) Fail(ImpulseDataReadError.MissingFile);
        }

        private static uint Uint32(byte[] bytes, int index) =>
            (uint)bytes[index] | (uint)bytes[index + 1] << 8 |
            (uint)bytes[index + 2] << 16 | (uint)bytes[index + 3] << 24;

        private static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (int i = 0; i < table.Length; i++)
            {
                uint value = (uint)i;
                for (int bit = 0; bit < 8; bit++)
                    value = (value & 1) != 0 ? 0xedb88320u ^ (value >> 1) : value >> 1;
                table[i] = value;
            }
            return table;
        }

        private static uint Crc32(byte[] bytes)
        {
            uint value = 0xffffffffu;
            foreach (byte item in bytes)
                value = CrcTable[(int)((value ^ item) & 0xffu)] ^ (value >> 8);
            return ~value;
        }

        private static bool Finite(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value);
        private static bool IsHex(string value, int length)
        {
            if (value == null || value.Length != length) return false;
            foreach (char c in value)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }
        private static bool StringEquals(string a, string b) =>
            string.Equals(a, b, StringComparison.Ordinal);
        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                .ToLowerInvariant();
        }
        private static void Fail(ImpulseDataReadError code) =>
            throw new PilotDataException(code);

        private sealed class PilotDataException : Exception
        {
            public PilotDataException(ImpulseDataReadError code) { Code = code; }
            public ImpulseDataReadError Code { get; }
        }

        private sealed class SingleByteReadStream : Stream
        {
            private readonly Stream source;
            public SingleByteReadStream(Stream source) { this.source = source; }
            public long BytesRead { get; private set; }
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException();
                set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count)
            {
                int read = source.Read(buffer, offset, Math.Min(count, 1));
                BytesRead += read;
                return read;
            }
            public override int ReadByte()
            {
                int value = source.ReadByte();
                if (value >= 0) BytesRead++;
                return value;
            }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) =>
                throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) =>
                throw new NotSupportedException();
            protected override void Dispose(bool disposing)
            {
                if (disposing) source.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
