#nullable enable
using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.ImpulseMobile
{
    public readonly struct MobileCpuFrameTiming
    {
        public MobileCpuFrameTiming(double skinMilliseconds, double uploadMilliseconds)
        {
            SkinMilliseconds = skinMilliseconds;
            UploadMilliseconds = uploadMilliseconds;
        }

        public double SkinMilliseconds { get; }
        public double UploadMilliseconds { get; }
    }

    public sealed class MobileCpuPrototype : IDisposable
    {
        private sealed class MeshRuntime
        {
            public MobileMeshSource Source = null!;
            public GameObject GameObject = null!;
            public Mesh Mesh = null!;
            public Vector3[] SourceWorldPositions = null!;
            public Vector3[] CornerWorldPositions = null!;
            public Vector3[] CornerWorldNormals = null!;
        }

        private readonly MobilePosePackage poses;
        private readonly MeshRuntime[] meshes;
        private readonly Matrix4x4[] palette;
        private readonly Matrix4x4[] normalPalette;
        private bool disposed;

        public MobileCpuPrototype(MobilePosePackage poses, MobileMeshSource[] sources,
            Transform parent, Material technicalMaterial)
        {
            this.poses = poses ?? throw new ArgumentNullException(nameof(poses));
            if (sources == null || sources.Length != 25 || parent == null || technicalMaterial == null ||
                poses.FrameCount != 120 || poses.BoneCount != 41)
                throw new ArgumentException("The original 25-mesh, 120-frame candidate is required.");
            int vertices = 0;
            int corners = 0;
            int triangles = 0;
            foreach (MobileMeshSource source in sources)
            {
                if (source == null) throw new ArgumentException("A source mesh is missing.",nameof(sources));
                vertices += source.SourceVertexCount;
                corners += source.CornerCount;
                triangles += source.TriangleCount;
            }
            if (vertices != 95796 || corners != 401261 || triangles != 140681)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            meshes = new MeshRuntime[sources.Length];
            palette = new Matrix4x4[poses.BoneCount];
            normalPalette = new Matrix4x4[poses.BoneCount];
            bool reverseWinding = poses.CoordinateBasis.determinant < 0f;
            try
            {
                for (int index = 0; index < sources.Length; index++)
                    meshes[index] = CreateMeshRuntime(sources[index], parent,
                        technicalMaterial, reverseWinding);
                ApplyFrame(0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public int MeshCount => meshes.Length;

        public void CopySourcePositions(int meshIndex, Vector3[] target)
        {
            MeshRuntime runtime = CheckedRuntime(meshIndex);
            if (target == null || target.Length != runtime.SourceWorldPositions.Length)
                throw new ArgumentException("An exact caller-owned position buffer is required.", nameof(target));
            Array.Copy(runtime.SourceWorldPositions, target, target.Length);
        }

        public void CopyCornerNormals(int meshIndex, Vector3[] target)
        {
            MeshRuntime runtime = CheckedRuntime(meshIndex);
            if (target == null || target.Length != runtime.CornerWorldNormals.Length)
                throw new ArgumentException("An exact caller-owned normal buffer is required.", nameof(target));
            Array.Copy(runtime.CornerWorldNormals, target, target.Length);
        }

        private MeshRuntime CheckedRuntime(int meshIndex)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileCpuPrototype));
            if ((uint)meshIndex >= (uint)meshes.Length) throw new ArgumentOutOfRangeException(nameof(meshIndex));
            return meshes[meshIndex];
        }

        public MobileCpuFrameTiming ApplyFrame(int ordinal)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileCpuPrototype));
            if ((uint)ordinal >= (uint)poses.FrameCount)
                throw new ArgumentOutOfRangeException(nameof(ordinal));
            long start = Stopwatch.GetTimestamp();
            poses.CopyRigPalette(ordinal, palette);
            for (int bone = 0; bone < palette.Length; bone++)
                normalPalette[bone] = palette[bone].inverse.transpose;
            Matrix4x4 rootToUnity = poses.CoordinateBasis * poses.RootWorld(ordinal);
            Matrix4x4 rootNormalToUnity = rootToUnity.inverse.transpose;
            foreach (MeshRuntime runtime in meshes)
                Skin(runtime, rootToUnity, rootNormalToUnity);
            long skinEnd = Stopwatch.GetTimestamp();
            foreach (MeshRuntime runtime in meshes)
            {
                runtime.Mesh.vertices = runtime.CornerWorldPositions;
                runtime.Mesh.normals = runtime.CornerWorldNormals;
                Bounds bounds = BoundsFor(runtime.SourceWorldPositions);
                runtime.Mesh.bounds = bounds;
            }
            long end = Stopwatch.GetTimestamp();
            double factor = 1000d / Stopwatch.Frequency;
            return new MobileCpuFrameTiming((skinEnd - start) * factor,
                (end - skinEnd) * factor);
        }

        private void Skin(MeshRuntime runtime, Matrix4x4 rootToUnity,
            Matrix4x4 rootNormalToUnity)
        {
            MobileMeshSource source = runtime.Source;
            Vector3[] positions = source.RigPositions;
            for (int vertex = 0; vertex < positions.Length; vertex++)
            {
                Vector3 sum = Vector3.zero;
                for (int influence = source.BoneStarts[vertex];
                    influence < source.BoneStarts[vertex + 1]; influence++)
                {
                    int bone = source.BoneIndices[influence];
                    sum += source.BoneWeights[influence] *
                        palette[bone].MultiplyPoint3x4(positions[vertex]);
                }
                runtime.SourceWorldPositions[vertex] = rootToUnity.MultiplyPoint3x4(sum);
            }
            for (int corner = 0; corner < source.CornerCount; corner++)
            {
                int vertex = source.LoopVertices[corner];
                runtime.CornerWorldPositions[corner] = runtime.SourceWorldPositions[vertex];
                Vector3 normal = Vector3.zero;
                for (int influence = source.BoneStarts[vertex];
                    influence < source.BoneStarts[vertex + 1]; influence++)
                {
                    int bone = source.BoneIndices[influence];
                    normal += source.BoneWeights[influence] *
                        normalPalette[bone].MultiplyVector(source.RigCornerNormals[corner]);
                }
                runtime.CornerWorldNormals[corner] =
                    rootNormalToUnity.MultiplyVector(normal).normalized;
            }
        }

        private static MeshRuntime CreateMeshRuntime(MobileMeshSource source,
            Transform parent, Material technicalMaterial, bool reverseWinding)
        {
            GameObject? gameObject = null;
            Mesh? mesh = null;
            try
            {
                gameObject = new GameObject(source.Descriptor.Name, typeof(MeshFilter),
                    typeof(MeshRenderer));
                gameObject.transform.SetParent(parent, false);
                mesh = new Mesh { name = "MOBILE001_" + source.Descriptor.Name,
                    indexFormat = IndexFormat.UInt32 };
                mesh.MarkDynamic();
                mesh.vertices = new Vector3[source.CornerCount];
                mesh.normals = new Vector3[source.CornerCount];
                mesh.uv = source.CornerUv;
                mesh.subMeshCount = source.Descriptor.MaterialCount;
                for (int material = 0; material < source.Descriptor.MaterialCount; material++)
                {
                    int[] triangles = source.SubmeshTriangles[material];
                    if (reverseWinding)
                    {
                        triangles = (int[])triangles.Clone();
                        for (int triangle = 0; triangle < triangles.Length; triangle += 3)
                        {
                            int second = triangles[triangle + 1];
                            triangles[triangle + 1] = triangles[triangle + 2];
                            triangles[triangle + 2] = second;
                        }
                    }
                    mesh.SetTriangles(triangles, material, false);
                }
                gameObject.GetComponent<MeshFilter>().sharedMesh = mesh;
                var materials = new Material[source.Descriptor.MaterialCount];
                for (int material = 0; material < materials.Length; material++)
                    materials[material] = technicalMaterial;
                gameObject.GetComponent<MeshRenderer>().sharedMaterials = materials;
                return new MeshRuntime
                {
                    Source = source,
                    GameObject = gameObject,
                    Mesh = mesh,
                    SourceWorldPositions = new Vector3[source.SourceVertexCount],
                    CornerWorldPositions = new Vector3[source.CornerCount],
                    CornerWorldNormals = new Vector3[source.CornerCount]
                };
            }
            catch
            {
                if (gameObject != null) DestroyOwned(gameObject);
                if (mesh != null) DestroyOwned(mesh);
                throw;
            }
        }

        private static Bounds BoundsFor(Vector3[] positions)
        {
            Vector3 minimum = positions[0];
            Vector3 maximum = positions[0];
            for (int index = 1; index < positions.Length; index++)
            {
                minimum = Vector3.Min(minimum, positions[index]);
                maximum = Vector3.Max(maximum, positions[index]);
            }
            return new Bounds((minimum + maximum) * 0.5f, maximum - minimum);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (MeshRuntime runtime in meshes)
            {
                if (runtime == null) continue;
                DestroyOwned(runtime.GameObject);
                DestroyOwned(runtime.Mesh);
            }
        }

        private static void DestroyOwned(UnityEngine.Object target)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
