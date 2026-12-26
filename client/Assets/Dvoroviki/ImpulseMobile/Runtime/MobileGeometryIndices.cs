#nullable enable
using System;

namespace Dvoroviki.ImpulseMobile
{
    public static class MobileGeometryIndices
    {
        public static void ValidateLoopVertices(byte[] data, int sourceVertices, int corners)
        {
            if (data == null || sourceVertices < 1 || corners < 1 ||
                data.LongLength != (long)corners * 4)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            for (int corner = 0; corner < corners; corner++)
            {
                int vertex = BitConverter.ToInt32(data, corner * 4);
                if ((uint)vertex >= (uint)sourceVertices)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            }
        }

        public static void ValidateTriangleCorners(byte[] data, int corners)
        {
            if (data == null || corners < 3 || data.Length == 0 || data.Length % 12 != 0)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            for (int offset = 0; offset < data.Length; offset += 4)
                if (BitConverter.ToUInt32(data, offset) >= (uint)corners)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
        }

        public static void ValidateSparseWeights(byte[] indexPairs, byte[] values,
            int sourceVertices, int groups)
        {
            if (indexPairs == null || values == null || sourceVertices < 1 || groups < 1 ||
                indexPairs.Length == 0 || indexPairs.Length % 8 != 0 ||
                values.LongLength != indexPairs.LongLength / 2)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            int entries = indexPairs.Length / 8;
            for (int entry = 0; entry < entries; entry++)
            {
                int vertex = BitConverter.ToInt32(indexPairs, entry * 8);
                int group = BitConverter.ToInt32(indexPairs, entry * 8 + 4);
                float weight = BitConverter.ToSingle(values, entry * 4);
                if ((uint)vertex >= (uint)sourceVertices || (uint)group >= (uint)groups)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f)
                    throw new MobilePackageException(MobileLoadFailure.NonFinite);
            }
        }

        public static void ValidateFloatVectors(byte[] data, int vectors, int components)
        {
            if (data == null || vectors < 1 || components < 2 || components > 4 ||
                data.LongLength != (long)vectors * components * 4)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            for (int offset = 0; offset < data.Length; offset += 4)
            {
                float value = BitConverter.ToSingle(data, offset);
                if (float.IsNaN(value) || float.IsInfinity(value))
                    throw new MobilePackageException(MobileLoadFailure.NonFinite);
            }
        }
    }
}
