#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    // Exact bounded native post-normal observations, not a general animation normal solver.
    public sealed class MobilePostNormalDiagnostic
    {
        public const int SelectedCorners = 4021;
        public const int BaseCorners = 354188;
        public const int FrameCount = 120;
        public const int RawFrameBytes = SelectedCorners * 12;
        public const int RawBytes = RawFrameBytes * FrameCount;
        private const string ManifestName = "manifest.json";
        private const string IdName = "corner-ids.u32.bin";
        private const string StreamName = "native-post-normals.f32.gz";
        private const string PackageManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string PosePin =
            "eb9e036d6474123792eab561d109e395bf7e7be8f2a3ec46c6bfca1741f74d45";
        private const string RootPin =
            "f7951912f196e18ca186cff40579c13ab59496ef93627f1a6e81764224286076";
        private const string BasisPin =
            "7e1ddd8577fb80d466b5b06bdf01bf5f4f8d666470f461c2dfc0c162b2e33305";
        private const string ReferencePin =
            "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";

        private readonly byte[] raw;
        private readonly int[] selectionByCorner;
        private readonly int[] zeroCounts;
        private readonly Matrix4x4 normalToUnity;

        private MobilePostNormalDiagnostic(byte[] raw, int[] selectionByCorner,
            int[] zeroCounts, Matrix4x4 normalToUnity, float unselectedMaxDegrees)
        {
            this.raw = raw;
            this.selectionByCorner = selectionByCorner;
            this.zeroCounts = zeroCounts;
            this.normalToUnity = normalToUnity;
            UnselectedMaximumDegrees = unselectedMaxDegrees;
        }

        public int SelectedCornerCount => SelectedCorners;
        public int UnsupportedFrameCount { get; private set; }
        public float UnselectedMaximumDegrees { get; }
        public bool EnabledByDefault => false;

        public bool SupportsOrdinal(int ordinal)
        {
            if ((uint)ordinal >= FrameCount) throw new ArgumentOutOfRangeException(nameof(ordinal));
            return zeroCounts[ordinal] == 0;
        }

        public int ZeroCount(int ordinal)
        {
            if ((uint)ordinal >= FrameCount) throw new ArgumentOutOfRangeException(nameof(ordinal));
            return zeroCounts[ordinal];
        }

        public int[] CopySelectionByCorner() => (int[])selectionByCorner.Clone();

        // Destination is caller-owned. An observed native zero rejects the entire diagnostic frame.
        public void FillUnityWorldNormals(int ordinal, Vector3[] destination)
        {
            if ((uint)ordinal >= FrameCount) throw new ArgumentOutOfRangeException(nameof(ordinal));
            if (destination == null || destination.Length != SelectedCorners)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            if (zeroCounts[ordinal] != 0)
                throw new MobilePackageException(MobileLoadFailure.InvalidMask);
            int frameOffset = ordinal * RawFrameBytes;
            for (int selected = 0; selected < SelectedCorners; selected++)
            {
                int offset = frameOffset + selected * 12;
                Vector3 native = new Vector3(BitConverter.ToSingle(raw, offset),
                    BitConverter.ToSingle(raw, offset + 4),
                    BitConverter.ToSingle(raw, offset + 8));
                destination[selected] = normalToUnity.MultiplyVector(native).normalized;
            }
        }

        public static MobilePostNormalDiagnostic Open(string rootPath,
            string expectedManifestSha256, MobileMeshSource body,
            MobilePosePackage poses)
        {
            if (body == null || poses == null || body.Descriptor.Name != "Impulse_Base" ||
                body.SourceVertexCount != 86374 || body.CornerCount != BaseCorners ||
                poses.FrameCount != FrameCount || poses.SourceVertexCount != 86374 ||
                !ValidSha(expectedManifestSha256))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (!BitConverter.IsLittleEndian)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            string root = ResolveRoot(rootPath);
            byte[] manifestBytes = MobilePinnedSidecarInput.ReadPinnedFile(root,
                ManifestName, 65536, expectedManifestSha256);
            Dictionary<string, object?> manifest = MobileJson.Parse(manifestBytes, 65536);
            if (Text(manifest, "schema") !=
                    "DV-IMPULSE-BOUNDED-POST-NORMAL-DIAGNOSTIC-001" ||
                Text(manifest, "state") != "DEFAULT_OFF_NOT_VISUAL_ACCEPTANCE" ||
                Boolean(manifest, "enabled_by_default") ||
                Text(manifest, "mesh") != "Impulse_Base" ||
                Integer(manifest, "source_vertices") != 86374 ||
                Integer(manifest, "source_corners") != BaseCorners ||
                Integer(manifest, "raw_bytes") != RawBytes ||
                Integer(manifest, "zero_normal_sample_count") != 30)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Dictionary<string, object?> selection = Object(manifest, "selection");
            if (Integer(selection, "corners") != SelectedCorners ||
                Integer(selection, "protected_corners") != 2007 ||
                Integer(selection, "max_corner_limit") < SelectedCorners ||
                Integer(selection, "max_raw_bytes") < RawBytes)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            float unselectedMaximum = Float(selection, "unselected_max_degrees");
            if (unselectedMaximum < 0f || unselectedMaximum > 15f)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Dictionary<string, object?> scope = Object(manifest, "scope");
            List<object?> frameScope = Array(scope, "frames_1based");
            if (frameScope.Count != 2 || ScalarInteger(frameScope[0]) != 1 ||
                ScalarInteger(frameScope[1]) != FrameCount ||
                Integer(scope, "fps") != 30 ||
                Integer(scope, "expression_index") != 4 ||
                Float(scope, "expression_intensity") != 0f ||
                Text(scope, "pose_file_sha256") != PosePin ||
                Text(scope, "root_file_sha256") != RootPin ||
                Text(scope, "basis_sha256") != BasisPin ||
                Text(scope, "reference_DVM_sha256") != ReferencePin ||
                Text(scope, "package_manifest_sha256") != PackageManifestPin)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Dictionary<string, object?> layout = Object(manifest, "layout");
            if (Text(layout, "normal_space") !=
                    "exact saved DVM normal stream space, before coordinate_basis; not rest/pre-skin normals" ||
                !Text(layout, "application").StartsWith("post deformation replacement",
                    StringComparison.Ordinal) ||
                !Text(layout, "sample_policy").StartsWith("exact frozen ordinal only",
                    StringComparison.Ordinal))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Dictionary<string, object?> files = Object(manifest, "files");
            Dictionary<string, object?> idsInfo = Object(files, IdName);
            Dictionary<string, object?> normalInfo = Object(files, StreamName);
            if (Integer(idsInfo, "bytes") != SelectedCorners * 4 ||
                Integer(normalInfo, "bytes") < 1 ||
                Integer(normalInfo, "bytes") > 2 * 1024 * 1024)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            byte[] ids = MobilePinnedSidecarInput.ReadPinnedFile(root,
                IdName, SelectedCorners * 4, Text(idsInfo, "sha256"));
            byte[] compressed = MobilePinnedSidecarInput.ReadPinnedFile(root,
                StreamName, 2 * 1024 * 1024, Text(normalInfo, "sha256"));
            if (compressed.Length != Integer(normalInfo, "bytes"))
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            byte[] raw = MobilePinnedSidecarInput.InflateSingleMember(compressed, RawBytes);
            RequireSha(raw, Text(manifest, "raw_sha256"));
            var selectedIds = new int[SelectedCorners];
            var lookup = new int[BaseCorners];
            for (int corner = 0; corner < lookup.Length; corner++) lookup[corner] = -1;
            int protectedCorners = 0;
            int previousId = -1;
            for (int selected = 0; selected < SelectedCorners; selected++)
            {
                uint unsigned = BitConverter.ToUInt32(ids, selected * 4);
                if (unsigned >= BaseCorners || unsigned <= previousId)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                int id = checked((int)unsigned);
                selectedIds[selected] = id;
                lookup[id] = selected;
                previousId = id;
                int vertex = body.LoopVertices[id];
                if (poses.ProtectedBits(vertex) != 0) protectedCorners++;
            }
            if (protectedCorners != 2007)
                throw new MobilePackageException(MobileLoadFailure.InvalidMask);

            List<object?> frameEntries = Array(manifest, "frames");
            if (frameEntries.Count != FrameCount)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            var zeroCounts = new int[FrameCount];
            int observedZeroTotal = 0;
            for (int ordinal = 0; ordinal < FrameCount; ordinal++)
            {
                if (!(frameEntries[ordinal] is Dictionary<string, object?> frame) ||
                    Integer(frame, "frame") != ordinal + 1 ||
                    Integer(frame, "offset") != ordinal * RawFrameBytes ||
                    Integer(frame, "bytes") != RawFrameBytes)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                int frameOffset = ordinal * RawFrameBytes;
                RequireSha(raw, frameOffset, RawFrameBytes, Text(frame, "sha256"));
                List<object?> declaredZeroIds = Array(frame, "zero_normal_source_corners");
                var declared = new HashSet<int>();
                foreach (object? value in declaredZeroIds)
                {
                    int id = ScalarInteger(value);
                    if ((uint)id >= BaseCorners || lookup[id] < 0 || !declared.Add(id))
                        throw new MobilePackageException(MobileLoadFailure.InvalidMask);
                }
                int observed = 0;
                for (int selected = 0; selected < SelectedCorners; selected++)
                {
                    int offset = frameOffset + selected * 12;
                    float x = BitConverter.ToSingle(raw, offset);
                    float y = BitConverter.ToSingle(raw, offset + 4);
                    float z = BitConverter.ToSingle(raw, offset + 8);
                    if (!Finite(x) || !Finite(y) || !Finite(z))
                        throw new MobilePackageException(MobileLoadFailure.NonFinite);
                    bool zero = x == 0f && y == 0f && z == 0f;
                    if (zero)
                    {
                        observed++;
                        if (!declared.Contains(selectedIds[selected]))
                            throw new MobilePackageException(MobileLoadFailure.InvalidMask);
                    }
                    else
                    {
                        float length = Mathf.Sqrt(x * x + y * y + z * z);
                        if (!Finite(length) || length < 0.5f || length > 1.5f ||
                            declared.Contains(selectedIds[selected]))
                            throw new MobilePackageException(MobileLoadFailure.InvalidMask);
                    }
                }
                if (observed != declared.Count)
                    throw new MobilePackageException(MobileLoadFailure.InvalidMask);
                zeroCounts[ordinal] = observed;
                observedZeroTotal += observed;
            }
            if (observedZeroTotal != 30)
                throw new MobilePackageException(MobileLoadFailure.InvalidMask);
            var diagnostic = new MobilePostNormalDiagnostic(raw, lookup, zeroCounts,
                poses.CoordinateBasis.inverse.transpose, unselectedMaximum);
            for (int ordinal = 0; ordinal < FrameCount; ordinal++)
                if (zeroCounts[ordinal] != 0) diagnostic.UnsupportedFrameCount++;
            return diagnostic;
        }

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

        private static bool Boolean(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value) || !(value is bool result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static int Integer(Dictionary<string, object?> parent, string key) =>
            ScalarInteger(parent.TryGetValue(key, out object? value) ? value : null);

        private static int ScalarInteger(object? value)
        {
            if (!(value is MobileJsonNumber number) ||
                !int.TryParse(number.Text, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out int result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static float Float(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value) ||
                !(value is MobileJsonNumber number) ||
                !float.TryParse(number.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out float result) || !Finite(result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static bool Finite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
