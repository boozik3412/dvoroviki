#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    public sealed class MobileMeshSource
    {
        internal MobileMeshSource(MobileMeshDescriptor descriptor,
            Vector3[] rigPositions, Vector3[] rigCornerNormals, Vector2[] cornerUv,
            int[] loopVertices, int[][] submeshTriangles, int[] boneStarts,
            byte[] boneIndices, float[] boneWeights, float[] auxiliaryWeights,
            int auxiliaryEntries)
        {
            Descriptor = descriptor;
            RigPositions = rigPositions;
            RigCornerNormals = rigCornerNormals;
            CornerUv = cornerUv;
            LoopVertices = loopVertices;
            SubmeshTriangles = submeshTriangles;
            BoneStarts = boneStarts;
            BoneIndices = boneIndices;
            BoneWeights = boneWeights;
            AuxiliaryWeights = auxiliaryWeights;
            AuxiliaryEntries = auxiliaryEntries;
        }

        public MobileMeshDescriptor Descriptor { get; }
        public int SourceVertexCount => RigPositions.Length;
        public int CornerCount => LoopVertices.Length;
        public int TriangleCount { get; private set; }
        public int AuxiliaryEntries { get; }
        public float[] CopyAuxiliaryWeights() => (float[])AuxiliaryWeights.Clone();
        internal Vector3[] RigPositions { get; }
        internal Vector3[] RigCornerNormals { get; }
        internal Vector2[] CornerUv { get; }
        internal int[] LoopVertices { get; }
        internal int[][] SubmeshTriangles { get; }
        internal int[] BoneStarts { get; }
        internal byte[] BoneIndices { get; }
        internal float[] BoneWeights { get; }
        internal float[] AuxiliaryWeights { get; }

        internal void SetTriangleCount(int count) => TriangleCount = count;
    }

    public static class MobileMeshSourceReader
    {
        public static MobileMeshSource Load(MobileGeometryPackage package, int meshIndex)
        {
            if (package == null) throw new ArgumentNullException(nameof(package));
            MobileMeshDescriptor descriptor = package.Mesh(meshIndex);
            if (!descriptor.HasNativeTriangles || descriptor.TrianglesKey == null)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            int vertices = descriptor.Vertices;
            int corners = descriptor.Corners;
            int polygons = descriptor.Polygons;
            byte[] positionBytes = package.CopyBuffer(descriptor.PositionsKey);
            byte[] loopBytes = package.CopyBuffer(descriptor.LoopVerticesKey);
            byte[] normalBytes = package.CopyBuffer(descriptor.CornerNormalsKey);
            byte[] uvBytes = package.CopyBuffer(descriptor.PrimaryUvKey);
            byte[] meshToRigBytes = package.CopyBuffer(descriptor.MeshToRigKey);
            byte[] weightIndexBytes = package.CopyBuffer(descriptor.WeightIndicesKey);
            byte[] weightValueBytes = package.CopyBuffer(descriptor.WeightValuesKey);
            byte[] polygonStartBytes = package.CopyBuffer(descriptor.PolygonStartsKey);
            byte[] polygonTotalBytes = package.CopyBuffer(descriptor.PolygonTotalsKey);
            byte[] polygonMaterialBytes = package.CopyBuffer(descriptor.PolygonMaterialsKey);
            byte[] triangleBytes = package.CopyBuffer(descriptor.TrianglesKey);

            MobileGeometryIndices.ValidateFloatVectors(positionBytes, vertices, 3);
            MobileGeometryIndices.ValidateFloatVectors(normalBytes, corners, 3);
            MobileGeometryIndices.ValidateFloatVectors(uvBytes, corners, 2);
            MobileGeometryIndices.ValidateLoopVertices(loopBytes, vertices, corners);
            MobileGeometryIndices.ValidateTriangleCorners(triangleBytes, corners);
            int[] groupBones = descriptor.CopyGroupBoneIndices();
            MobileGeometryIndices.ValidateSparseWeights(weightIndexBytes, weightValueBytes,
                vertices, groupBones.Length);
            Matrix4x4 meshToRig = DecodeMeshToRig(meshToRigBytes);
            Matrix4x4 normalToRig = meshToRig.inverse.transpose;
            Vector3[] positions = DecodeVectors3(positionBytes, vertices);
            Vector3[] normals = DecodeVectors3(normalBytes, corners);
            Vector2[] uv = DecodeVectors2(uvBytes, corners);
            var rigPositions = new Vector3[vertices];
            for (int vertex = 0; vertex < vertices; vertex++)
                rigPositions[vertex] = meshToRig.MultiplyPoint3x4(positions[vertex]);
            for (int corner = 0; corner < corners; corner++)
                normals[corner] = normalToRig.MultiplyVector(normals[corner]).normalized;
            int[] loopVertices = DecodeInt32(loopBytes, corners);

            BuildWeights(weightIndexBytes, weightValueBytes, vertices, groupBones,
                out int[] starts, out byte[] boneIndices, out float[] boneWeights,
                out float[] auxiliary, out int auxiliaryEntries);
            int[] polygonStarts = DecodeInt32(polygonStartBytes, polygons);
            int[] polygonTotals = DecodeInt32(polygonTotalBytes, polygons);
            int[] polygonMaterials = DecodeInt32(polygonMaterialBytes, polygons);
            int[] cornerPolygon = MapCornersToPolygons(corners, polygonStarts, polygonTotals);
            int[][] submeshes = BuildSubmeshes(triangleBytes, cornerPolygon,
                polygonMaterials, descriptor.MaterialCount, out int triangleCount);
            var source = new MobileMeshSource(descriptor, rigPositions, normals, uv,
                loopVertices, submeshes, starts, boneIndices, boneWeights,
                auxiliary, auxiliaryEntries);
            source.SetTriangleCount(triangleCount);
            return source;
        }

        private static Matrix4x4 DecodeMeshToRig(byte[] bytes)
        {
            if (bytes.Length != 128)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            Matrix4x4 matrix = Matrix4x4.zero;
            for (int index = 0; index < 16; index++)
            {
                double value = BitConverter.ToDouble(bytes, index * 8);
                if (double.IsNaN(value) || double.IsInfinity(value) ||
                    value < -1000000d || value > 1000000d)
                    throw new MobilePackageException(MobileLoadFailure.NonFinite);
                matrix[index / 4, index % 4] = (float)value;
            }
            if (Mathf.Abs(matrix[3, 0]) > 0.0001f ||
                Mathf.Abs(matrix[3, 1]) > 0.0001f ||
                Mathf.Abs(matrix[3, 2]) > 0.0001f ||
                Mathf.Abs(matrix[3, 3] - 1f) > 0.0001f ||
                Mathf.Abs(matrix.determinant) < 0.00000001f)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            return matrix;
        }

        private static Vector3[] DecodeVectors3(byte[] bytes, int count)
        {
            var values = new Vector3[count];
            for (int index = 0; index < count; index++)
            {
                int offset = index * 12;
                values[index] = new Vector3(BitConverter.ToSingle(bytes, offset),
                    BitConverter.ToSingle(bytes, offset + 4),
                    BitConverter.ToSingle(bytes, offset + 8));
            }
            return values;
        }

        private static Vector2[] DecodeVectors2(byte[] bytes, int count)
        {
            var values = new Vector2[count];
            for (int index = 0; index < count; index++)
            {
                int offset = index * 8;
                values[index] = new Vector2(BitConverter.ToSingle(bytes, offset),
                    BitConverter.ToSingle(bytes, offset + 4));
            }
            return values;
        }

        private static int[] DecodeInt32(byte[] bytes, int count)
        {
            if (bytes.LongLength != (long)count * 4)
                throw new MobilePackageException(MobileLoadFailure.FileSize);
            var values = new int[count];
            for (int index = 0; index < count; index++)
                values[index] = BitConverter.ToInt32(bytes, index * 4);
            return values;
        }

        private static void BuildWeights(byte[] indexBytes, byte[] valueBytes,
            int vertices, int[] groupBones, out int[] starts,
            out byte[] boneIndices, out float[] boneWeights,
            out float[] auxiliary, out int auxiliaryEntries)
        {
            int entries = valueBytes.Length / 4;
            starts = new int[vertices + 1];
            auxiliary = new float[vertices];
            auxiliaryEntries = 0;
            for (int entry = 0; entry < entries; entry++)
            {
                int vertex = BitConverter.ToInt32(indexBytes, entry * 8);
                int group = BitConverter.ToInt32(indexBytes, entry * 8 + 4);
                int bone = groupBones[group];
                if (bone < 0)
                {
                    auxiliary[vertex] += BitConverter.ToSingle(valueBytes, entry * 4);
                    auxiliaryEntries++;
                }
                else starts[vertex + 1]++;
            }
            for (int vertex = 0; vertex < vertices; vertex++)
            {
                starts[vertex + 1] += starts[vertex];
                int count = starts[vertex + 1] - starts[vertex];
                if (count < 1 || count > 255)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            }
            boneIndices = new byte[starts[vertices]];
            boneWeights = new float[starts[vertices]];
            int[] cursors = (int[])starts.Clone();
            for (int entry = 0; entry < entries; entry++)
            {
                int vertex = BitConverter.ToInt32(indexBytes, entry * 8);
                int group = BitConverter.ToInt32(indexBytes, entry * 8 + 4);
                int bone = groupBones[group];
                if (bone < 0) continue;
                int destination = cursors[vertex]++;
                boneIndices[destination] = (byte)bone;
                boneWeights[destination] = BitConverter.ToSingle(valueBytes, entry * 4);
            }
            for (int vertex = 0; vertex < vertices; vertex++)
            {
                float sum = 0f;
                for (int weight = starts[vertex]; weight < starts[vertex + 1]; weight++)
                    sum += boneWeights[weight];
                if (float.IsNaN(sum) || Mathf.Abs(sum - 1f) > 0.001f)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            }
        }

        private static int[] MapCornersToPolygons(int corners, int[] starts, int[] totals)
        {
            var mapping = new int[corners];
            for (int corner = 0; corner < corners; corner++) mapping[corner] = -1;
            for (int polygon = 0; polygon < starts.Length; polygon++)
            {
                int start = starts[polygon];
                int count = totals[polygon];
                if (start < 0 || count < 3 || start > corners - count)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                for (int corner = start; corner < start + count; corner++)
                {
                    if (mapping[corner] != -1)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    mapping[corner] = polygon;
                }
            }
            foreach (int polygon in mapping)
                if (polygon < 0)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            return mapping;
        }

        private static int[][] BuildSubmeshes(byte[] triangleBytes, int[] cornerPolygons,
            int[] polygonMaterials, int materialCount, out int triangleCount)
        {
            var lists = new List<int>[materialCount];
            for (int material = 0; material < materialCount; material++)
                lists[material] = new List<int>();
            triangleCount = triangleBytes.Length / 12;
            for (int triangle = 0; triangle < triangleCount; triangle++)
            {
                int offset = triangle * 12;
                int first = checked((int)BitConverter.ToUInt32(triangleBytes, offset));
                int second = checked((int)BitConverter.ToUInt32(triangleBytes, offset + 4));
                int third = checked((int)BitConverter.ToUInt32(triangleBytes, offset + 8));
                int polygon = cornerPolygons[first];
                if (cornerPolygons[second] != polygon || cornerPolygons[third] != polygon)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                int material = polygonMaterials[polygon];
                if ((uint)material >= (uint)materialCount)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                lists[material].Add(first);
                lists[material].Add(second);
                lists[material].Add(third);
            }
            var results = new int[materialCount][];
            for (int material = 0; material < materialCount; material++)
                results[material] = lists[material].ToArray();
            return results;
        }
    }
}
