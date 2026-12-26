#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace Dvoroviki.ImpulseMobile
{
    public sealed class MobileBufferDescriptor
    {
        private readonly int[] shape;

        internal MobileBufferDescriptor(string name, string dtype, long offset,
            int bytes, string sha256, int[] shape)
        {
            Name = name;
            Dtype = dtype;
            Offset = offset;
            Bytes = bytes;
            Sha256 = sha256;
            this.shape = shape;
        }

        public string Name { get; }
        public string Dtype { get; }
        public long Offset { get; }
        public int Bytes { get; }
        public string Sha256 { get; }
        public int[] CopyShape() => (int[])shape.Clone();
    }

    public sealed class MobileMeshDescriptor
    {
        private readonly int[] groupBoneIndices;
        private readonly string[] materialSlots;

        internal MobileMeshDescriptor(string name, int vertices, int corners,
            int polygons, int weights, int[] groupBoneIndices, string[] materialSlots,
            string positions, string loopVertices, string cornerNormals, string meshToRig,
            string weightIndices, string weightValues, string polygonStarts,
            string polygonTotals, string polygonMaterials, string primaryUv,
            string? triangles, bool protectedAll)
        {
            Name = name;
            Vertices = vertices;
            Corners = corners;
            Polygons = polygons;
            Weights = weights;
            this.groupBoneIndices = groupBoneIndices;
            this.materialSlots = materialSlots;
            PositionsKey = positions;
            LoopVerticesKey = loopVertices;
            CornerNormalsKey = cornerNormals;
            MeshToRigKey = meshToRig;
            WeightIndicesKey = weightIndices;
            WeightValuesKey = weightValues;
            PolygonStartsKey = polygonStarts;
            PolygonTotalsKey = polygonTotals;
            PolygonMaterialsKey = polygonMaterials;
            PrimaryUvKey = primaryUv;
            TrianglesKey = triangles;
            ProtectedAll = protectedAll;
        }

        public string Name { get; }
        public int Vertices { get; }
        public int Corners { get; }
        public int Polygons { get; }
        public int Weights { get; }
        public int MaterialCount => materialSlots.Length;
        public bool ProtectedAll { get; }
        public bool HasNativeTriangles => TrianglesKey != null;
        public int[] CopyGroupBoneIndices() => (int[])groupBoneIndices.Clone();
        public string[] CopyMaterialSlots() => (string[])materialSlots.Clone();
        internal string PositionsKey { get; }
        internal string LoopVerticesKey { get; }
        internal string CornerNormalsKey { get; }
        internal string MeshToRigKey { get; }
        internal string WeightIndicesKey { get; }
        internal string WeightValuesKey { get; }
        internal string PolygonStartsKey { get; }
        internal string PolygonTotalsKey { get; }
        internal string PolygonMaterialsKey { get; }
        internal string PrimaryUvKey { get; }
        internal string? TrianglesKey { get; }
    }

    public sealed class MobileGeometryPackage : IDisposable
    {
        private const int CacheLimitBytes = 32 * 1024 * 1024;
        private readonly string geometryPath;
        private readonly long geometryBytes;
        private readonly Dictionary<string, MobileBufferDescriptor> descriptors;
        private readonly Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly MobileMeshDescriptor[] meshes;
        private readonly string[] missingNativeTriangles;
        private int cacheBytes;
        private bool disposed;

        internal MobileGeometryPackage(string geometryPath, long geometryBytes,
            Dictionary<string, MobileBufferDescriptor> descriptors,
            MobileMeshDescriptor[] meshes, string[] missingNativeTriangles)
        {
            this.geometryPath = geometryPath;
            this.geometryBytes = geometryBytes;
            this.descriptors = descriptors;
            this.meshes = meshes;
            this.missingNativeTriangles = missingNativeTriangles;
        }

        public int BufferCount => descriptors.Count;
        public int MeshCount => meshes.Length;
        public long GeometryBytes => geometryBytes;
        public int VerifiedCacheBytes => cacheBytes;
        public bool HasNativeTrianglesForAllOriginalMeshes =>
            meshes.Length == 25 && missingNativeTriangles.Length == 0;

        public string MeshName(int index)
        {
            return Mesh(index).Name;
        }

        public MobileMeshDescriptor Mesh(int index)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileGeometryPackage));
            if ((uint)index >= (uint)meshes.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return meshes[index];
        }

        public string[] CopyMissingNativeTriangles() => (string[])missingNativeTriangles.Clone();

        public MobileBufferDescriptor Buffer(string name)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileGeometryPackage));
            if (name == null || !descriptors.TryGetValue(name, out MobileBufferDescriptor descriptor))
                throw new ArgumentOutOfRangeException(nameof(name));
            return descriptor;
        }

        public byte[] CopyBuffer(string name)
        {
            MobileBufferDescriptor descriptor = Buffer(name);
            lock (cache)
                if (cache.TryGetValue(name, out byte[] verified)) return (byte[])verified.Clone();

            byte[] data;
            try
            {
                var file = new FileInfo(geometryPath);
                if (!file.Exists)
                    throw new MobilePackageException(MobileLoadFailure.MissingFile);
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new MobilePackageException(MobileLoadFailure.UnsafePath);
                using var stream = new FileStream(geometryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length != geometryBytes)
                    throw new MobilePackageException(MobileLoadFailure.FileSize);
                stream.Seek(descriptor.Offset, SeekOrigin.Begin);
                data = new byte[descriptor.Bytes];
                int offset = 0;
                while (offset < data.Length)
                {
                    int count = stream.Read(data, offset, data.Length - offset);
                    if (count == 0) throw new MobilePackageException(MobileLoadFailure.FileSize);
                    offset += count;
                }
            }
            catch (MobilePackageException) { throw; }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { throw new MobilePackageException(MobileLoadFailure.IoFailure); }

            using SHA256 sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", string.Empty);
            if (!string.Equals(actual, descriptor.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new MobilePackageException(MobileLoadFailure.HashMismatch);
            lock (cache)
            {
                if (disposed) throw new ObjectDisposedException(nameof(MobileGeometryPackage));
                if (!cache.ContainsKey(name) && cacheBytes <= CacheLimitBytes - data.Length)
                {
                    cache.Add(name, data);
                    cacheBytes += data.Length;
                }
            }
            return (byte[])data.Clone();
        }

        public void Dispose()
        {
            lock (cache)
            {
                if (disposed) return;
                cache.Clear();
                cacheBytes = 0;
                disposed = true;
            }
        }
    }
}
