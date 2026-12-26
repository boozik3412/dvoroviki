#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace Dvoroviki.ImpulseMobile
{
    public static class MobileGeometryReader
    {
        public const int ManifestLimitBytes = 512 * 1024;
        public const int ReferenceLimitBytes = 1024 * 1024;
        public const int GeometryLimitBytes = 64 * 1024 * 1024;
        public const int BufferLimitBytes = 16 * 1024 * 1024;

        public static MobileGeometryPackage Open(string packageRoot, string expectedManifestSha256)
        {
            if (!ValidSha(expectedManifestSha256))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (!BitConverter.IsLittleEndian)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            string root = ResolveRoot(packageRoot);
            byte[] manifestBytes = ReadSmall(root, "manifest.json", ManifestLimitBytes,
                expectedManifestSha256);
            Dictionary<string, object?> manifest = MobileJson.Parse(manifestBytes, ManifestLimitBytes);
            if (Text(manifest, "schema") != "DV-IMPULSE-MOBILE-INTERCHANGE-001" ||
                Text(manifest, "endianness") != "little")
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Dictionary<string, object?> geometry = Object(manifest, "geometry_file");
            if (Text(geometry, "name") != "geometry.bin")
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            int geometryBytes = Integer(geometry, "bytes");
            string geometrySha = Text(geometry, "sha256");
            if (geometryBytes < 1 || geometryBytes > GeometryLimitBytes || !ValidSha(geometrySha))
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            string geometryPath = Target(root, "geometry.bin");

            Dictionary<string, object?> reference = Object(manifest, "reference_file");
            if (Text(reference, "name") != "reference120.json" ||
                !ValidSha(Text(reference, "sha256")))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            byte[] referenceBytes = ReadSmall(root, "reference120.json", ReferenceLimitBytes,
                Text(reference, "sha256"));
            ValidateReference(MobileJson.Parse(referenceBytes, ReferenceLimitBytes));

            Dictionary<string, MobileBufferDescriptor> descriptors =
                ReadDescriptors(Object(manifest, "buffers"), geometryBytes);
            ValidateMeshTable(Array(manifest, "meshes"), descriptors,
                out MobileMeshDescriptor[] meshes, out string[] missingTriangles);
            VerifyGeometryFile(geometryPath, geometryBytes, geometrySha);
            return new MobileGeometryPackage(geometryPath, geometryBytes,
                descriptors, meshes, missingTriangles);
        }

        private static Dictionary<string, MobileBufferDescriptor> ReadDescriptors(
            Dictionary<string, object?> input, long geometryBytes)
        {
            if (input.Count < 1 || input.Count > 1024)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            var descriptors = new Dictionary<string, MobileBufferDescriptor>(StringComparer.Ordinal);
            var ordered = new List<MobileBufferDescriptor>(input.Count);
            foreach (KeyValuePair<string, object?> item in input)
            {
                if (item.Key.Length < 3 || item.Key.Length > 128 ||
                    item.Key.IndexOf('/') < 1 || item.Key.IndexOf('\\') >= 0 ||
                    item.Key.Contains("..") || !(item.Value is Dictionary<string, object?> entry))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                string dtype = Text(entry, "dtype");
                int elementBytes = dtype == "f64" ? 8 :
                    dtype == "f32" || dtype == "i32" || dtype == "u32" ? 4 :
                    dtype == "u8" ? 1 : 0;
                if (elementBytes == 0 || Text(entry, "endianness") != "little")
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                List<object?> dimensions = Array(entry, "shape");
                if (dimensions.Count < 1 || dimensions.Count > 4)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                var shape = new int[dimensions.Count];
                long elements = 1;
                for (int axis = 0; axis < shape.Length; axis++)
                {
                    shape[axis] = ScalarInteger(dimensions[axis]);
                    if (shape[axis] < 1 || shape[axis] > 10000000)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    if (elements > BufferLimitBytes / shape[axis])
                        throw new MobilePackageException(MobileLoadFailure.FileSize);
                    elements *= shape[axis];
                }
                int bytes = Integer(entry, "bytes");
                long offset = Long(entry, "offset");
                string hash = Text(entry, "sha256");
                if (bytes < 1 || bytes > BufferLimitBytes ||
                    elements * elementBytes != bytes || !ValidSha(hash) ||
                    offset < 0 || offset > geometryBytes - bytes)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                var descriptor = new MobileBufferDescriptor(item.Key, dtype, offset, bytes, hash, shape);
                descriptors.Add(item.Key, descriptor);
                ordered.Add(descriptor);
            }
            ordered.Sort((first, second) => first.Offset.CompareTo(second.Offset));
            long cursor = 0;
            foreach (MobileBufferDescriptor descriptor in ordered)
            {
                if (descriptor.Offset != cursor)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                cursor += descriptor.Bytes;
            }
            if (cursor != geometryBytes)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return descriptors;
        }

        private static void ValidateMeshTable(List<object?> input,
            Dictionary<string, MobileBufferDescriptor> descriptors,
            out MobileMeshDescriptor[] meshDescriptors, out string[] missingTriangles)
        {
            if (input.Count < 1 || input.Count > 25)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            var records = new List<MobileMeshDescriptor>(input.Count);
            var gaps = new List<string>();
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (object? item in input)
            {
                if (!(item is Dictionary<string, object?> mesh))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                string name = Text(mesh, "name");
                int vertices = Integer(mesh, "vertices");
                int corners = Integer(mesh, "corners");
                int polygons = Integer(mesh, "polygon_count");
                int weights = Integer(mesh, "weight_count");
                if (name.Length < 1 || name.Length > 96 || !unique.Add(name) ||
                    vertices < 1 || vertices > 200000 || corners < 3 || corners > 1000000 ||
                    polygons < 1 || polygons > corners || weights < 1 || weights > 1000000 ||
                    Text(mesh, "geometry_reduction") != "NONE" ||
                    Text(mesh, "source_vertex_ids") !=
                        "identity 0..vertex_count-1; none removed or reordered")
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                RequireBuffer(descriptors, Text(mesh, "positions"), "f32", vertices, 3);
                RequireBuffer(descriptors, Text(mesh, "loop_vertices"), "i32", corners, 1);
                RequireBuffer(descriptors, Text(mesh, "corner_normals"), "f32", corners, 3);
                RequireBuffer(descriptors, Text(mesh, "mesh_to_rig"), "f64", 4, 4);
                RequireBuffer(descriptors, Text(mesh, "weight_indices"), "i32", weights, 2);
                RequireBuffer(descriptors, Text(mesh, "weight_values"), "f32", weights);
                RequireBuffer(descriptors, Text(mesh, "polygon_starts"), "i32", polygons, 1);
                RequireBuffer(descriptors, Text(mesh, "polygon_totals"), "i32", polygons, 1);
                RequireBuffer(descriptors, Text(mesh, "polygon_materials"), "i32", polygons, 1);

                List<object?> groups = Array(mesh, "groups");
                List<object?> groupBones = Array(mesh, "group_bone_indices");
                if (groups.Count < 1 || groups.Count > 128 || groupBones.Count != groups.Count)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                var mappedBones = new int[groups.Count];
                for (int group = 0; group < groups.Count; group++)
                {
                    mappedBones[group] = ScalarInteger(groupBones[group]);
                    if (ScalarText(groups[group]).Length == 0 ||
                        mappedBones[group] < -1 || mappedBones[group] >= 41)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                }
                List<object?> uvLayers = Array(mesh, "uv_layers");
                if (uvLayers.Count < 1 || uvLayers.Count > 4)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                string? primaryUv = null;
                foreach (object? layer in uvLayers)
                {
                    if (!(layer is Dictionary<string, object?> uv) || Text(uv, "name").Length == 0)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    string uvKey = Text(uv, "buffer");
                    RequireBuffer(descriptors, uvKey, "f32", corners, 2);
                    if (primaryUv == null) primaryUv = uvKey;
                }
                List<object?> materials = Array(mesh, "material_slots");
                if (materials.Count < 1 || materials.Count > 32)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                var materialNames = new string[materials.Count];
                for (int material = 0; material < materials.Count; material++)
                {
                    materialNames[material] = ScalarText(materials[material]);
                    if (materialNames[material].Length == 0)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                }
                List<object?> morphs = Array(mesh, "morphs");
                if (morphs.Count > 16)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                foreach (object? morph in morphs)
                {
                    if (!(morph is Dictionary<string, object?> entry) || Text(entry, "name").Length == 0)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    RequireBuffer(descriptors, Text(entry, "absolute_positions"), "f32", vertices, 3);
                }
                string? triangleKey = null;
                if (mesh.ContainsKey("triangles_frame1"))
                {
                    triangleKey = Text(mesh, "triangles_frame1");
                    MobileBufferDescriptor triangle = Descriptor(descriptors, triangleKey);
                    int[] shape = triangle.CopyShape();
                    if (triangle.Dtype != "u32" || shape.Length != 2 ||
                        shape[0] < 1 || shape[1] != 3)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                }
                else
                {
                    if (Text(mesh, "triangulation") !=
                        "OPEN_EXACT_NATIVE_LOOP_TRIANGLES_NOT_CAPTURED")
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    gaps.Add(name);
                }
                if (!mesh.TryGetValue("protected_all", out object? protectedValue) ||
                    !(protectedValue is bool protectedAll))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                records.Add(new MobileMeshDescriptor(name, vertices, corners, polygons,
                    weights, mappedBones, materialNames, Text(mesh, "positions"),
                    Text(mesh, "loop_vertices"), Text(mesh, "corner_normals"),
                    Text(mesh, "mesh_to_rig"), Text(mesh, "weight_indices"),
                    Text(mesh, "weight_values"), Text(mesh, "polygon_starts"),
                    Text(mesh, "polygon_totals"), Text(mesh, "polygon_materials"),
                    primaryUv!, triangleKey, protectedAll));
            }
            meshDescriptors = records.ToArray();
            missingTriangles = gaps.ToArray();
        }

        private static void ValidateReference(Dictionary<string, object?> reference)
        {
            List<object?> frames = Array(reference, "frames");
            if (frames.Count != 120 || !ValidSha(Text(reference, "source_sha256")))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            for (int ordinal = 0; ordinal < frames.Count; ordinal++)
            {
                if (!(frames[ordinal] is Dictionary<string, object?> frame) ||
                    Integer(frame, "frame") != ordinal + 1)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            }
        }

        private static void RequireBuffer(Dictionary<string, MobileBufferDescriptor> descriptors,
            string key, string dtype, params int[] expected)
        {
            MobileBufferDescriptor value = Descriptor(descriptors, key);
            int[] shape = value.CopyShape();
            if (value.Dtype != dtype || shape.Length != expected.Length)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            for (int axis = 0; axis < shape.Length; axis++)
                if (shape[axis] != expected[axis])
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
        }

        private static MobileBufferDescriptor Descriptor(
            Dictionary<string, MobileBufferDescriptor> descriptors, string key)
        {
            if (!descriptors.TryGetValue(key, out MobileBufferDescriptor value))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return value;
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

        private static string Text(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return ScalarText(value);
        }

        private static string ScalarText(object? value)
        {
            if (!(value is string text))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return text;
        }

        private static int Integer(Dictionary<string, object?> parent, string key)
        {
            long value = Long(parent, key);
            if (value < int.MinValue || value > int.MaxValue)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return (int)value;
        }

        private static long Long(Dictionary<string, object?> parent, string key)
        {
            if (!parent.TryGetValue(key, out object? value))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return ScalarLong(value);
        }

        private static int ScalarInteger(object? value)
        {
            long parsed = ScalarLong(value);
            if (parsed < int.MinValue || parsed > int.MaxValue)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return (int)parsed;
        }

        private static long ScalarLong(object? value)
        {
            if (!(value is MobileJsonNumber number) ||
                !long.TryParse(number.Text, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out long result))
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return result;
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

        private static string Target(string root, string name)
        {
            string path = Path.GetFullPath(Path.Combine(root, name));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new MobilePackageException(MobileLoadFailure.UnsafePath);
            return path;
        }

        private static byte[] ReadSmall(string root, string name, int limit, string expectedSha)
        {
            string path = Target(root, name);
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) throw new MobilePackageException(MobileLoadFailure.MissingFile);
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new MobilePackageException(MobileLoadFailure.UnsafePath);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length < 1 || stream.Length > limit)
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

        private static void VerifyGeometryFile(string path, long expectedBytes, string expectedSha)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) throw new MobilePackageException(MobileLoadFailure.MissingFile);
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new MobilePackageException(MobileLoadFailure.UnsafePath);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length != expectedBytes)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                using SHA256 sha = SHA256.Create();
                string actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
                if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
                    throw new MobilePackageException(MobileLoadFailure.HashMismatch);
            }
            catch (MobilePackageException) { throw; }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { throw new MobilePackageException(MobileLoadFailure.IoFailure); }
        }
    }
}
