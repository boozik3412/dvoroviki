#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.ImpulseMobile
{
    public readonly struct MobileTrianglePatchTiming
    {
        public MobileTrianglePatchTiming(double milliseconds, int setIndexCalls,
            int submittedIndexBytes, int changedRows)
        {
            Milliseconds = milliseconds;
            SetIndexCalls = setIndexCalls;
            SubmittedIndexBytes = submittedIndexBytes;
            ChangedRows = changedRows;
        }

        public double Milliseconds { get; }
        public int SetIndexCalls { get; }
        public int SubmittedIndexBytes { get; }
        public int ChangedRows { get; }
    }

    // The sidecar is absolute against frame 1. It never modifies the frozen package or source mesh.
    public sealed class MobileSparseTrianglePatch
    {
        private const int FrameCount = 120;
        private const int TriangleRows = 122852;
        private const int BaseCorners = 354188;
        private const int MaxRecordsPerFrame = 475;
        private const int RawRecordBytes = 16;
        private const int RawBytes = 782144;
        private const int RawRecords = RawBytes / RawRecordBytes;
        private const string FileName = "triangle-patches.u32.gz";
        private const string PackageManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";

        private readonly PatchFrame[] frames;
        private readonly PatchRecord[] records;
        private readonly byte[] baseTriangleBytes;
        private readonly int[] rowMaterial;
        private readonly int[] rowMaterialOffset;
        private readonly int[][] baseSubmeshes;

        private MobileSparseTrianglePatch(PatchFrame[] frames, PatchRecord[] records,
            byte[] baseTriangleBytes, int[] rowMaterial, int[] rowMaterialOffset,
            int[][] baseSubmeshes)
        {
            this.frames = frames;
            this.records = records;
            this.baseTriangleBytes = baseTriangleBytes;
            this.rowMaterial = rowMaterial;
            this.rowMaterialOffset = rowMaterialOffset;
            this.baseSubmeshes = baseSubmeshes;
        }

        public int VerifiedFrameCount => frames.Length;
        public int TriangleCount => rowMaterial.Length;
        public int MaximumPatchRecordsPerFrame => MaxRecordsPerFrame;

        public string ExpectedTriangleSha(int ordinal)
        {
            if ((uint)ordinal >= FrameCount) throw new ArgumentOutOfRangeException(nameof(ordinal));
            return frames[ordinal].RestoredSha;
        }

        public static MobileSparseTrianglePatch Open(string sidecarRoot,
            string expectedManifestSha, MobileGeometryPackage geometry, MobileMeshSource source)
        {
            if (geometry == null || source == null || source.Descriptor.Name != "Impulse_Base" ||
                source.CornerCount != BaseCorners || source.TriangleCount != TriangleRows ||
                !ValidSha(expectedManifestSha))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (!BitConverter.IsLittleEndian)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            string root = ResolveRoot(sidecarRoot);
            byte[] manifestBytes = MobilePinnedSidecarInput.ReadPinnedFile(root,
                "manifest.json", 65536, expectedManifestSha);
            Dictionary<string, object?> manifest = MobileJson.Parse(manifestBytes, 65536);
            if (Text(manifest, "schema") != "DV-IMPULSE-FIDELITY-CORRECTIVE-001" ||
                Text(manifest, "input_package_manifest_sha256") != PackageManifestPin ||
                Text(manifest, "mesh") != "Impulse_Base" ||
                Integer(manifest, "source_corners_preserved") != BaseCorners ||
                Integer(manifest, "source_vertices_preserved") != source.SourceVertexCount)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Dictionary<string, object?> triangle = Object(manifest, "triangles");
            if (Text(triangle, "base_key") != source.Descriptor.TrianglesKey ||
                Integer(triangle, "base_bytes") != TriangleRows * 12)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            byte[] baseBytes = geometry.CopyBuffer(source.Descriptor.TrianglesKey!);
            if (baseBytes.Length != TriangleRows * 12)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            RequireSha(baseBytes, Text(triangle, "base_sha256"));

            Dictionary<string, object?> file = Object(Object(manifest, "files"), FileName);
            if (Text(file, "codec") != "single-member gzip" ||
                Text(file, "endianness") != "little" ||
                Integer(file, "record_bytes") != RawRecordBytes ||
                Integer(file, "records") != RawRecords ||
                Integer(file, "raw_bytes") != RawBytes)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            int compressedBytes = Integer(file, "bytes");
            if (compressedBytes < 1 || compressedBytes > 128 * 1024)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            byte[] compressed = MobilePinnedSidecarInput.ReadPinnedFile(root,
                FileName, 128 * 1024, Text(file, "sha256"));
            if (compressed.Length != compressedBytes)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            byte[] raw = MobilePinnedSidecarInput.InflateSingleMember(compressed, RawBytes);
            RequireSha(raw, Text(file, "raw_sha256"));

            ReadRowMapping(geometry, source, baseBytes, out int[] materials,
                out int[] offsets, out int[] polygonStarts, out int[] polygonTotals,
                out int[] rowPolygons);
            List<object?> frameEntries = Array(triangle, "frames");
            if (frameEntries.Count != FrameCount)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            var frames = new PatchFrame[FrameCount];
            var records = new PatchRecord[RawRecords];
            int rawCursor = 0;
            int recordCursor = 0;
            for (int ordinal = 0; ordinal < FrameCount; ordinal++)
            {
                if (!(frameEntries[ordinal] is Dictionary<string, object?> entry))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                int count = Integer(entry, "records");
                int bytes = Integer(entry, "bytes");
                int offset = Integer(entry, "offset");
                if (Integer(entry, "frame") != ordinal + 1 ||
                    count < 0 || count > MaxRecordsPerFrame ||
                    bytes != count * RawRecordBytes || offset != rawCursor ||
                    bytes > RawBytes - rawCursor)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                RequireSha(raw, rawCursor, bytes, Text(entry, "sha256"));
                int previousRow = -1;
                for (int local = 0; local < count; local++)
                {
                    int position = rawCursor + local * RawRecordBytes;
                    uint unsignedRow = BitConverter.ToUInt32(raw, position);
                    if (unsignedRow >= TriangleRows || unsignedRow <= previousRow)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    int row = checked((int)unsignedRow);
                    previousRow = row;
                    uint first = BitConverter.ToUInt32(raw, position + 4);
                    uint second = BitConverter.ToUInt32(raw, position + 8);
                    uint third = BitConverter.ToUInt32(raw, position + 12);
                    int polygon = rowPolygons[row];
                    int start = polygonStarts[polygon];
                    int total = polygonTotals[polygon];
                    if (first >= BaseCorners || second >= BaseCorners || third >= BaseCorners ||
                        first == second || first == third || second == third ||
                        !WithinPolygon(first, start, total) ||
                        !WithinPolygon(second, start, total) ||
                        !WithinPolygon(third, start, total))
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    records[recordCursor + local] = new PatchRecord(row, first, second, third);
                }
                string restoredSha = Text(entry, "restored_sha256");
                if (!ValidSha(restoredSha))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                frames[ordinal] = new PatchFrame(recordCursor, count, restoredSha);
                recordCursor += count;
                rawCursor += bytes;
            }
            if (rawCursor != RawBytes || recordCursor != RawRecords)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            VerifyEveryRestoredFrame(baseBytes, frames, records);
            return new MobileSparseTrianglePatch(frames, records, baseBytes,
                materials, offsets, source.SubmeshTriangles);
        }

        public State Attach(Mesh mesh, bool reverseWinding)
        {
            if (mesh == null || mesh.subMeshCount != baseSubmeshes.Length ||
                mesh.indexFormat != IndexFormat.UInt32)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return new State(this, mesh, reverseWinding);
        }

        private static void ReadRowMapping(MobileGeometryPackage geometry,
            MobileMeshSource source, byte[] baseBytes, out int[] materials,
            out int[] offsets, out int[] polygonStarts, out int[] polygonTotals,
            out int[] rowPolygons)
        {
            byte[] polygonBytes = geometry.CopyBuffer("Impulse_Base/triangle_polygons_frame1");
            byte[] materialBytes = geometry.CopyBuffer(source.Descriptor.PolygonMaterialsKey);
            byte[] startBytes = geometry.CopyBuffer(source.Descriptor.PolygonStartsKey);
            byte[] totalBytes = geometry.CopyBuffer(source.Descriptor.PolygonTotalsKey);
            if (polygonBytes.Length != TriangleRows * 4 ||
                materialBytes.Length != source.Descriptor.Polygons * 4 ||
                startBytes.Length != materialBytes.Length || totalBytes.Length != materialBytes.Length)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            materials = new int[TriangleRows];
            offsets = new int[TriangleRows];
            rowPolygons = new int[TriangleRows];
            polygonStarts = new int[source.Descriptor.Polygons];
            polygonTotals = new int[source.Descriptor.Polygons];
            var polygonMaterials = new int[source.Descriptor.Polygons];
            for (int polygon = 0; polygon < polygonMaterials.Length; polygon++)
            {
                polygonStarts[polygon] = BitConverter.ToInt32(startBytes, polygon * 4);
                polygonTotals[polygon] = BitConverter.ToInt32(totalBytes, polygon * 4);
                polygonMaterials[polygon] = BitConverter.ToInt32(materialBytes, polygon * 4);
                if (polygonStarts[polygon] < 0 || polygonTotals[polygon] < 3 ||
                    polygonStarts[polygon] > BaseCorners - polygonTotals[polygon] ||
                    (uint)polygonMaterials[polygon] >= (uint)source.Descriptor.MaterialCount)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            }
            var cursors = new int[source.Descriptor.MaterialCount];
            for (int row = 0; row < TriangleRows; row++)
            {
                int polygon = BitConverter.ToInt32(polygonBytes, row * 4);
                if ((uint)polygon >= (uint)polygonMaterials.Length)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                int material = polygonMaterials[polygon];
                int offset = cursors[material]++;
                if (offset > source.SubmeshTriangles[material].Length / 3 - 1)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                for (int corner = 0; corner < 3; corner++)
                {
                    int sourceCorner = source.SubmeshTriangles[material][offset * 3 + corner];
                    if (sourceCorner != BitConverter.ToInt32(baseBytes, row * 12 + corner * 4) ||
                        !WithinPolygon((uint)sourceCorner,
                            polygonStarts[polygon], polygonTotals[polygon]))
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                }
                materials[row] = material;
                offsets[row] = offset;
                rowPolygons[row] = polygon;
            }
            for (int material = 0; material < cursors.Length; material++)
                if (cursors[material] * 3 != source.SubmeshTriangles[material].Length)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
        }

        private static void VerifyEveryRestoredFrame(byte[] baseBytes,
            PatchFrame[] frames, PatchRecord[] records)
        {
            for (int ordinal = 0; ordinal < frames.Length; ordinal++)
            {
                byte[] reconstructed = (byte[])baseBytes.Clone();
                PatchFrame frame = frames[ordinal];
                for (int local = 0; local < frame.Count; local++)
                {
                    PatchRecord record = records[frame.First + local];
                    int destination = record.Row * 12;
                    WriteUInt32(reconstructed, destination, record.First);
                    WriteUInt32(reconstructed, destination + 4, record.Second);
                    WriteUInt32(reconstructed, destination + 8, record.Third);
                }
                RequireSha(reconstructed, frame.RestoredSha);
            }
        }

        private static void WriteUInt32(byte[] target, int offset, uint value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            Buffer.BlockCopy(bytes, 0, target, offset, 4);
        }

        private static bool WithinPolygon(uint corner, int start, int count) =>
            corner >= (uint)start && corner < (uint)(start + count);

        private static string ResolveRoot(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            string root;
            try { root = Path.GetFullPath(value); }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException)
            { throw new MobilePackageException(MobileLoadFailure.InvalidArgument); }
            DirectoryInfo? cursor = new DirectoryInfo(root);
            if (!cursor.Exists) throw new MobilePackageException(MobileLoadFailure.MissingFile);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new MobilePackageException(MobileLoadFailure.UnsafePath);
                cursor = cursor.Parent;
            }
            return root;
        }

        private static void RequireSha(byte[] bytes, string expected) =>
            RequireSha(bytes, 0, bytes.Length, expected);

        private static void RequireSha(byte[] bytes, int offset, int count, string expected)
        {
            if (!ValidSha(expected))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            using SHA256 sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(bytes, offset, count))
                .Replace("-", string.Empty);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new MobilePackageException(MobileLoadFailure.HashMismatch);
        }

        private static bool ValidSha(string? value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9') && !(digit >= 'a' && digit <= 'f') &&
                    !(digit >= 'A' && digit <= 'F')) return false;
            return true;
        }

        private static Dictionary<string, object?> Object(Dictionary<string, object?> parent,
            string key)
        {
            if (!parent.TryGetValue(key, out object? value) ||
                !(value is Dictionary<string, object?> result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static List<object?> Array(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value) ||
                !(value is List<object?> result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static string Text(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value) || !(value is string result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static int Integer(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value) ||
                !(value is MobileJsonNumber number) ||
                !int.TryParse(number.Text, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out int result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private readonly struct PatchFrame
        {
            public PatchFrame(int first, int count, string restoredSha)
            { First = first; Count = count; RestoredSha = restoredSha; }
            public int First { get; }
            public int Count { get; }
            public string RestoredSha { get; }
        }

        private readonly struct PatchRecord
        {
            public PatchRecord(int row, uint first, uint second, uint third)
            { Row = row; First = first; Second = second; Third = third; }
            public int Row { get; }
            public uint First { get; }
            public uint Second { get; }
            public uint Third { get; }
        }

        public sealed class State
        {
            private readonly MobileSparseTrianglePatch package;
            private readonly Mesh mesh;
            private readonly bool reverseWinding;
            private readonly uint[][] indices;
            private readonly int[] indexStarts;
            private readonly List<int>[] dirtyOffsets;
            private bool faulted;
            private int ordinal;

            internal State(MobileSparseTrianglePatch package, Mesh mesh, bool reverseWinding)
            {
                this.package = package;
                this.mesh = mesh;
                this.reverseWinding = reverseWinding;
                indices = new uint[package.baseSubmeshes.Length][];
                indexStarts = new int[indices.Length];
                dirtyOffsets = new List<int>[indices.Length];
                for (int material = 0; material < indices.Length; material++)
                {
                    int[] source = package.baseSubmeshes[material];
                    indices[material] = new uint[source.Length];
                    for (int triangle = 0; triangle < source.Length; triangle += 3)
                    {
                        indices[material][triangle] = (uint)source[triangle];
                        indices[material][triangle + 1] = (uint)source[triangle +
                            (reverseWinding ? 2 : 1)];
                        indices[material][triangle + 2] = (uint)source[triangle +
                            (reverseWinding ? 1 : 2)];
                    }
                    int[] actual = mesh.GetIndices(material);
                    if (actual.Length != source.Length)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    for (int index = 0; index < actual.Length; index++)
                        if ((uint)actual[index] != indices[material][index])
                            throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    indexStarts[material] = mesh.GetSubMesh(material).indexStart;
                    dirtyOffsets[material] = new List<int>(MaxRecordsPerFrame * 2);
                }
                ordinal = 0;
            }

            public int Ordinal => ordinal;

            public MobileTrianglePatchTiming ApplyFrame(int nextOrdinal)
            {
                if (faulted) throw new InvalidOperationException("Patch state failed closed.");
                if ((uint)nextOrdinal >= FrameCount)
                    throw new ArgumentOutOfRangeException(nameof(nextOrdinal));
                if (nextOrdinal == ordinal) return new MobileTrianglePatchTiming(0d, 0, 0, 0);
                long started = Stopwatch.GetTimestamp();
                foreach (List<int> offsets in dirtyOffsets) offsets.Clear();
                try
                {
                    PatchFrame oldFrame = package.frames[ordinal];
                    for (int local = 0; local < oldFrame.Count; local++)
                    {
                        PatchRecord record = package.records[oldFrame.First + local];
                        int offset = record.Row * 12;
                        WriteRow(record.Row, BitConverter.ToUInt32(package.baseTriangleBytes, offset),
                            BitConverter.ToUInt32(package.baseTriangleBytes, offset + 4),
                            BitConverter.ToUInt32(package.baseTriangleBytes, offset + 8));
                    }
                    PatchFrame newFrame = package.frames[nextOrdinal];
                    for (int local = 0; local < newFrame.Count; local++)
                    {
                        PatchRecord record = package.records[newFrame.First + local];
                        WriteRow(record.Row, record.First, record.Second, record.Third);
                    }
                    int calls = 0;
                    int bytes = 0;
                    int rows = 0;
                    MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds |
                        MeshUpdateFlags.DontValidateIndices;
                    for (int material = 0; material < dirtyOffsets.Length; material++)
                    {
                        List<int> offsets = dirtyOffsets[material];
                        if (offsets.Count == 0) continue;
                        offsets.Sort();
                        int runStart = -1;
                        int previous = -2;
                        for (int index = 0; index <= offsets.Count; index++)
                        {
                            int value = index < offsets.Count ? offsets[index] : int.MaxValue;
                            if (value == previous) continue;
                            if (runStart >= 0 && value != previous + 1)
                            {
                                int count = (previous - runStart + 1) * 3;
                                int start = runStart * 3;
                                mesh.SetIndexBufferData(indices[material], start,
                                    indexStarts[material] + start, count, flags);
                                calls++;
                                bytes += count * 4;
                                rows += previous - runStart + 1;
                                runStart = -1;
                            }
                            if (index < offsets.Count && runStart < 0) runStart = value;
                            previous = value;
                        }
                    }
                    ordinal = nextOrdinal;
                    long finished = Stopwatch.GetTimestamp();
                    return new MobileTrianglePatchTiming(
                        (finished - started) * 1000d / Stopwatch.Frequency,
                        calls, bytes, rows);
                }
                catch
                {
                    faulted = true;
                    throw;
                }
            }

            public byte[] CopyCurrentNativeTriangleBytes()
            {
                if (faulted) throw new InvalidOperationException("Patch state failed closed.");
                var bytes = new byte[package.baseTriangleBytes.Length];
                for (int row = 0; row < TriangleRows; row++)
                {
                    int material = package.rowMaterial[row];
                    int offset = package.rowMaterialOffset[row] * 3;
                    uint first = indices[material][offset];
                    uint second = indices[material][offset + (reverseWinding ? 2 : 1)];
                    uint third = indices[material][offset + (reverseWinding ? 1 : 2)];
                    int destination = row * 12;
                    WriteUInt32(bytes, destination, first);
                    WriteUInt32(bytes, destination + 4, second);
                    WriteUInt32(bytes, destination + 8, third);
                }
                return bytes;
            }

            private void WriteRow(int row, uint first, uint second, uint third)
            {
                int material = package.rowMaterial[row];
                int offset = package.rowMaterialOffset[row];
                int index = offset * 3;
                uint runtimeSecond = reverseWinding ? third : second;
                uint runtimeThird = reverseWinding ? second : third;
                uint[] target = indices[material];
                if (target[index] == first && target[index + 1] == runtimeSecond &&
                    target[index + 2] == runtimeThird) return;
                target[index] = first;
                target[index + 1] = runtimeSecond;
                target[index + 2] = runtimeThird;
                dirtyOffsets[material].Add(offset);
            }
        }
    }
}
