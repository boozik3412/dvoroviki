#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    public static class MobilePoseLoader
    {
        public const int Frames = 120;
        public const int Bones = 41;
        public const int SourceVertices = 86374;
        public const int ManifestLimitBytes = 65536;

        private readonly struct BlobSpec
        {
            public BlobSpec(string name, string dtype, params int[] shape)
            {
                Name = name;
                Dtype = dtype;
                Shape = shape;
                int elements = 1;
                foreach (int dimension in shape) elements = checked(elements * dimension);
                Bytes = checked(elements * (dtype == "f32" ? 4 : 1));
            }

            public string Name { get; }
            public string Dtype { get; }
            public int[] Shape { get; }
            public int Bytes { get; }
        }

        private static readonly BlobSpec Pose = new BlobSpec("pose_global.f32.bin", "f32", Frames, Bones, 4, 4);
        private static readonly BlobSpec Rest = new BlobSpec("rest_global.f32.bin", "f32", Bones, 4, 4);
        private static readonly BlobSpec Root = new BlobSpec("root_world.f32.bin", "f32", Frames, 4, 4);
        private static readonly BlobSpec Bind = new BlobSpec("rig_bind_world.f32.bin", "f32", 4, 4);
        private static readonly BlobSpec Mask = new BlobSpec("protected_regions.u8.bin", "u8", SourceVertices);
        private static readonly BlobSpec[] Specs = { Pose, Rest, Root, Bind, Mask };

        public static MobilePosePackage Load(string packageRoot, string expectedManifestSha256)
            => LoadCore(packageRoot, expectedManifestSha256, ManifestLimitBytes, false);

        public static MobilePosePackage LoadInterchange(string packageRoot,
            string expectedManifestSha256)
            => LoadCore(packageRoot, expectedManifestSha256,
                MobileGeometryReader.ManifestLimitBytes, true);

        private static MobilePosePackage LoadCore(string packageRoot,
            string expectedManifestSha256, int manifestLimit, bool interchange)
        {
            if (!ValidSha(expectedManifestSha256))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (!BitConverter.IsLittleEndian)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            string root = ResolveRoot(packageRoot);
            byte[] manifestBytes = ReadVerified(root, "manifest.json", 1,
                manifestLimit, expectedManifestSha256);
            Dictionary<string, object?> document = MobileJson.Parse(manifestBytes, manifestLimit);
            if (interchange && String(document, "schema") != "DV-IMPULSE-MOBILE-INTERCHANGE-001")
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Dictionary<string, object?> manifest = interchange ? Object(document, "skeleton") : document;
            ValidateHeader(manifest, interchange, out string[] boneNames, out int[] parents,
                out Matrix4x4 coordinateBasis);
            Dictionary<string, object?> files = Object(manifest, "files");
            if (files.Count != Specs.Length)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (BlobSpec spec in Specs)
            {
                Dictionary<string, object?> declaration = Object(files, spec.Name);
                if (String(declaration, "dtype") != spec.Dtype ||
                    Integer(declaration, "bytes") != spec.Bytes ||
                    !ExactShape(Array(declaration, "shape"), spec.Shape))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                string hash = String(declaration, "sha256");
                if (!ValidSha(hash))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                hashes.Add(spec.Name, hash);
                payloads.Add(spec.Name, ReadVerified(root, spec.Name, spec.Bytes, spec.Bytes, hash));
            }
            ValidateClothingIdentity(manifest, boneNames, parents, hashes);
            Matrix4x4[] pose = DecodeMatrices(payloads[Pose.Name], Frames * Bones);
            Matrix4x4[] rest = DecodeMatrices(payloads[Rest.Name], Bones);
            Matrix4x4[] roots = DecodeMatrices(payloads[Root.Name], Frames);
            Matrix4x4 rigBind = DecodeMatrices(payloads[Bind.Name], 1)[0];
            foreach (Matrix4x4 matrix in pose) ValidateInvertible(matrix);
            foreach (Matrix4x4 matrix in rest) ValidateInvertible(matrix);
            foreach (Matrix4x4 matrix in roots) ValidateInvertible(matrix);
            ValidateInvertible(rigBind);
            ValidateInvertible(coordinateBasis);
            byte[] mask = payloads[Mask.Name];
            foreach (byte bits in mask)
                if ((bits & ~7) != 0)
                    throw new MobilePackageException(MobileLoadFailure.InvalidMask);
            return new MobilePosePackage(boneNames, parents, pose, rest, roots,
                rigBind, coordinateBasis, mask);
        }

        private static void ValidateHeader(Dictionary<string, object?> manifest, bool interchange,
            out string[] boneNames, out int[] parents, out Matrix4x4 basis)
        {
            if (String(manifest, "schema") != "DV-IMPULSE-MOBILE-SAVED-POSE-PREP-001" ||
                String(manifest, "action") != "Impulse_Idle003_Sequence" ||
                String(manifest, "state") != (interchange
                    ? "EXACT_SAVED_POSES_120_WITH_STABLE_BIND_IDENTITY"
                    : "NUMERIC_PREPARED_RENDERER_AND_SKIN_TRANSFER_NOT_RUN") ||
                String(manifest, "matrix_layout") !=
                    "row_major; pose_global matrices in rig space, not local TRS and not skinning palette" ||
                String(manifest, "skin_formula") !=
                    "palette = pose_global @ inverse(rest_global); mesh_to_rig and root/basis remain explicit" ||
                String(manifest, "source_vertex_identity") !=
                    "original Impulse_Base IDs retained, no deletion or renumbering" ||
                Integer(manifest, "fps") != 30 ||
                !ExactShape(Array(manifest, "frames"), new[] { 1, Frames }))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);

            List<object?> names = Array(manifest, "bone_names");
            List<object?> hierarchy = Array(manifest, "parents");
            if (names.Count != Bones || hierarchy.Count != Bones)
                throw new MobilePackageException(MobileLoadFailure.InvalidHierarchy);
            boneNames = new string[Bones];
            parents = new int[Bones];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int bone = 0; bone < Bones; bone++)
            {
                boneNames[bone] = ScalarString(names[bone]);
                parents[bone] = ScalarInteger(hierarchy[bone]);
                if (boneNames[bone].Length == 0 || boneNames[bone].Length > 64 ||
                    !seen.Add(boneNames[bone]) ||
                    (bone == 0 ? parents[bone] != -1 : parents[bone] < 0 || parents[bone] >= bone))
                    throw new MobilePackageException(MobileLoadFailure.InvalidHierarchy);
            }
            if (boneNames[0] != "Root" || !seen.Contains("Head") ||
                !seen.Contains("L_Hand") || !seen.Contains("R_Hand"))
                throw new MobilePackageException(MobileLoadFailure.InvalidHierarchy);

            List<object?> values = Array(manifest, "coordinate_basis");
            if (values.Count != 16 || !ValidSha(String(manifest, "coordinate_basis_sha256")) ||
                !ValidSha(String(manifest, "source_basis_sha256")) ||
                !ValidSha(String(manifest, "original_weight_indices_sha256")) ||
                !ValidSha(String(manifest, "original_weight_values_sha256")))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            basis = Matrix4x4.zero;
            for (int index = 0; index < 16; index++)
                basis[index / 4, index % 4] = ScalarFloat(values[index]);
            ValidateAffine(basis);

            Dictionary<string, object?> bits = Object(manifest, "protected_mask_bits");
            if (bits.Count != 3 || String(bits, "1") != "head_face_neck" ||
                String(bits, "2") != "left_hand" || String(bits, "4") != "right_hand")
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
        }

        private static void ValidateClothingIdentity(Dictionary<string, object?> manifest,
            string[] boneNames, int[] parents, Dictionary<string, string> hashes)
        {
            Dictionary<string, object?> identity = Object(manifest, "clothing_bind_identity");
            List<object?> names = Array(identity, "bone_names");
            List<object?> hierarchy = Array(identity, "parents");
            if (names.Count != Bones || hierarchy.Count != Bones ||
                String(identity, "space") !=
                    "native rig space; apply supplied coordinate basis exactly once" ||
                !string.Equals(String(identity, "rest_pose_sha256"),
                    hashes[Rest.Name], StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(String(identity, "rig_bind_world_sha256"),
                    hashes[Bind.Name], StringComparison.OrdinalIgnoreCase) ||
                !ValidSha(String(manifest, "clothing_bind_identity_sha256")))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            for (int bone = 0; bone < Bones; bone++)
                if (ScalarString(names[bone]) != boneNames[bone] ||
                    ScalarInteger(hierarchy[bone]) != parents[bone])
                    throw new MobilePackageException(MobileLoadFailure.InvalidHierarchy);
        }

        private static Matrix4x4[] DecodeMatrices(byte[] bytes, int count)
        {
            if (bytes.Length != count * 64)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            var matrices = new Matrix4x4[count];
            for (int matrix = 0; matrix < count; matrix++)
            {
                Matrix4x4 value = Matrix4x4.zero;
                for (int element = 0; element < 16; element++)
                {
                    float component = BitConverter.ToSingle(bytes, matrix * 64 + element * 4);
                    if (float.IsNaN(component) || float.IsInfinity(component))
                        throw new MobilePackageException(MobileLoadFailure.NonFinite);
                    if (Mathf.Abs(component) > 1000000f)
                        throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
                    value[element / 4, element % 4] = component;
                }
                ValidateAffine(value);
                matrices[matrix] = value;
            }
            return matrices;
        }

        private static void ValidateAffine(Matrix4x4 matrix)
        {
            if (Mathf.Abs(matrix[3, 0]) > 0.0001f ||
                Mathf.Abs(matrix[3, 1]) > 0.0001f ||
                Mathf.Abs(matrix[3, 2]) > 0.0001f ||
                Mathf.Abs(matrix[3, 3] - 1f) > 0.0001f)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
        }

        private static void ValidateInvertible(Matrix4x4 matrix)
        {
            float determinant = matrix.determinant;
            if (float.IsNaN(determinant) || float.IsInfinity(determinant) ||
                Mathf.Abs(determinant) < 0.00000001f)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
        }

        private static Dictionary<string, object?> Object(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value) ||
                !(value is Dictionary<string, object?> result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static List<object?> Array(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value) || !(value is List<object?> result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static string String(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return ScalarString(value);
        }

        private static int Integer(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return ScalarInteger(value);
        }

        private static string ScalarString(object? value)
        {
            if (!(value is string text))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return text;
        }

        private static int ScalarInteger(object? value)
        {
            if (!(value is MobileJsonNumber number) ||
                !int.TryParse(number.Text, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out int result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
        }

        private static float ScalarFloat(object? value)
        {
            if (!(value is MobileJsonNumber number) ||
                !double.TryParse(number.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double parsed) ||
                double.IsNaN(parsed) || double.IsInfinity(parsed) ||
                parsed < -float.MaxValue || parsed > float.MaxValue)
                throw new MobilePackageException(MobileLoadFailure.NonFinite);
            return (float)parsed;
        }

        private static bool ExactShape(List<object?> values, int[] expected)
        {
            if (values.Count != expected.Length) return false;
            for (int index = 0; index < expected.Length; index++)
                if (ScalarInteger(values[index]) != expected[index]) return false;
            return true;
        }

        private static bool ValidSha(string? value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9') &&
                    !(digit >= 'a' && digit <= 'f') &&
                    !(digit >= 'A' && digit <= 'F')) return false;
            return true;
        }

        private static string ResolveRoot(string packageRoot)
        {
            if (string.IsNullOrWhiteSpace(packageRoot) || !Path.IsPathFullyQualified(packageRoot))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            string root;
            try { root = Path.GetFullPath(packageRoot); }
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

        private static byte[] ReadVerified(string root, string name,
            int minimumBytes, int maximumBytes, string expectedSha)
        {
            string path = Path.GetFullPath(Path.Combine(root, name));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new MobilePackageException(MobileLoadFailure.UnsafePath);
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) throw new MobilePackageException(MobileLoadFailure.MissingFile);
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new MobilePackageException(MobileLoadFailure.UnsafePath);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length < minimumBytes || stream.Length > maximumBytes)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                byte[] bytes = new byte[(int)stream.Length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new MobilePackageException(MobileLoadFailure.FileSize);
                    offset += count;
                }
                if (stream.ReadByte() != -1)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                using SHA256 sha = SHA256.Create();
                string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty);
                if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
                    throw new MobilePackageException(MobileLoadFailure.HashMismatch);
                return bytes;
            }
            catch (MobilePackageException) { throw; }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { throw new MobilePackageException(MobileLoadFailure.IoFailure); }
        }
    }
}
