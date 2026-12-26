#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    // A diagnostic, rest-stage alternative. It does not reproduce native post-skin fan normals.
    public static class MobileNeutralNormalCorrection
    {
        public const int BaseCorners = 354188;
        public const int Records = 20393;
        public const int RawBytes = Records * 16;
        private const string FileName = "neutral-pre-normals.u32-f32.gz";

        public static Vector3[] LoadRigNormals(string sidecarRoot, string compressedSha,
            string rawSha, string baseSha, string targetSha,
            MobileGeometryPackage geometry, MobileMeshSource source)
        {
            if (geometry == null || source == null ||
                source.Descriptor.Name != "Impulse_Base" || source.CornerCount != BaseCorners ||
                !ValidSha(compressedSha) || !ValidSha(rawSha) ||
                !ValidSha(baseSha) || !ValidSha(targetSha) ||
                string.IsNullOrWhiteSpace(sidecarRoot) ||
                !Path.IsPathFullyQualified(sidecarRoot))
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (!BitConverter.IsLittleEndian)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            string root;
            try { root = Path.GetFullPath(sidecarRoot); }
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
            byte[] compressed = MobilePinnedSidecarInput.ReadPinnedFile(root,
                FileName, 256 * 1024, compressedSha);
            byte[] raw = MobilePinnedSidecarInput.InflateSingleMember(compressed, RawBytes);
            RequireSha(raw, rawSha);

            byte[] baseNormals = geometry.CopyBuffer(source.Descriptor.CornerNormalsKey);
            MobileGeometryIndices.ValidateFloatVectors(baseNormals, BaseCorners, 3);
            RequireSha(baseNormals, baseSha);
            byte[] corrected = (byte[])baseNormals.Clone();
            var result = (Vector3[])source.RigCornerNormals.Clone();
            Matrix4x4 normalToRig = ReadMeshToRig(geometry, source).inverse.transpose;
            uint previous = 0;
            for (int index = 0; index < Records; index++)
            {
                int offset = index * 16;
                uint corner = BitConverter.ToUInt32(raw, offset);
                if (corner >= BaseCorners || (index > 0 && corner <= previous))
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                previous = corner;
                var normal = new Vector3(BitConverter.ToSingle(raw, offset + 4),
                    BitConverter.ToSingle(raw, offset + 8),
                    BitConverter.ToSingle(raw, offset + 12));
                float length = normal.magnitude;
                if (float.IsNaN(length) || float.IsInfinity(length) ||
                    length < 0.99f || length > 1.01f)
                    throw new MobilePackageException(MobileLoadFailure.NonFinite);
                int cornerIndex = checked((int)corner);
                Buffer.BlockCopy(raw, offset + 4, corrected, cornerIndex * 12, 12);
                result[cornerIndex] = normalToRig.MultiplyVector(normal).normalized;
            }
            RequireSha(corrected, targetSha);
            return result;
        }

        private static Matrix4x4 ReadMeshToRig(MobileGeometryPackage geometry,
            MobileMeshSource source)
        {
            byte[] bytes = geometry.CopyBuffer(source.Descriptor.MeshToRigKey);
            if (bytes.Length != 128)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            Matrix4x4 matrix = Matrix4x4.zero;
            for (int index = 0; index < 16; index++)
            {
                double value = BitConverter.ToDouble(bytes, index * 8);
                if (double.IsNaN(value) || double.IsInfinity(value))
                    throw new MobilePackageException(MobileLoadFailure.NonFinite);
                matrix[index / 4, index % 4] = (float)value;
            }
            if (Mathf.Abs(matrix.determinant) < 0.00000001f)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            return matrix;
        }

        private static void RequireSha(byte[] bytes, string expected)
        {
            using SHA256 sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new MobilePackageException(MobileLoadFailure.HashMismatch);
        }

        private static bool ValidSha(string value)
        {
            if (value.Length != 64) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9') && !(digit >= 'a' && digit <= 'f') &&
                    !(digit >= 'A' && digit <= 'F')) return false;
            return true;
        }
    }
}
