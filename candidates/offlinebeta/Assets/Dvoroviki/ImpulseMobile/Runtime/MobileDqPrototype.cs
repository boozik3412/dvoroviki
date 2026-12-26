#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.ImpulseMobile
{
    public enum MobileDqInitCheckpoint
    {
        PaletteBufferAcquired,
        PostBufferAcquired,
        PostBufferInitialized,
        FirstRendererBound,
        AllMeshesBuilt,
        InitialPoseApplied
    }

    public readonly struct MobileDqFrameTiming
    {
        public MobileDqFrameTiming(double paletteMilliseconds, double bufferMilliseconds,
            MobileTrianglePatchTiming triangles, float maximumRigidResidual,
            double postNormalPreparationMilliseconds = 0d,
            double postNormalUploadMilliseconds = 0d, int postNormalSubmittedBytes = 0)
        {
            PaletteMilliseconds = paletteMilliseconds;
            BufferMilliseconds = bufferMilliseconds;
            Triangles = triangles;
            MaximumRigidResidual = maximumRigidResidual;
            PostNormalPreparationMilliseconds = postNormalPreparationMilliseconds;
            PostNormalUploadMilliseconds = postNormalUploadMilliseconds;
            PostNormalSubmittedBytes = postNormalSubmittedBytes;
        }

        public double PaletteMilliseconds { get; }
        public double BufferMilliseconds { get; }
        public MobileTrianglePatchTiming Triangles { get; }
        public float MaximumRigidResidual { get; }
        public double PostNormalPreparationMilliseconds { get; }
        public double PostNormalUploadMilliseconds { get; }
        public int PostNormalSubmittedBytes { get; }
    }

    // Runtime experiment: immutable original vertices, 41 DQ pairs per pose, sparse indices.
    public sealed class MobileDqPrototype : IDisposable
    {
        private const float RigidResidualLimit = 0.0001f;
        private static readonly int UseDqId = Shader.PropertyToID("_UseDQ");
        private static readonly int DqPaletteId = Shader.PropertyToID("_DQPalette");
        private static readonly int UsePostNormalsId = Shader.PropertyToID("_UsePostNormals");
        private static readonly int PostNormalPaletteId = Shader.PropertyToID("_PostNormalPalette");
        private static int liveOwnedGpuBuffers;

        private readonly MobilePosePackage poses;
        private readonly MobileMeshSource[] sources;
        private readonly Matrix4x4 basis;
        private readonly Matrix4x4 inverseBasis;
        private readonly Matrix4x4[] nativePalette;
        private readonly MobileDualQuaternion[] dualPalette;
        private readonly Vector4[] packedPalette;
        private readonly GraphicsBuffer? gpuPalette;
        private readonly MobilePostNormalDiagnostic? postNormalDiagnostic;
        private readonly Transform diagnosticParent;
        private readonly int[]? postSelectionByCorner;
        private readonly Vector3[] postNormalScratch;
        private readonly GraphicsBuffer? postNormalBuffer;
        private readonly GameObject rigRoot;
        private readonly GameObject[] meshObjects;
        private readonly Mesh[] meshes;
        private readonly MeshRenderer[] renderers;
        private readonly MobileSparseTrianglePatch.State? triangleState;
        private Matrix4x4 rootWorld;
        private bool disposed;
        private bool faulted;
        private bool postNormalsEnabled;
        private int uploadedPostNormalOrdinal = -1;
        private int ordinal = -1;

        public MobileDqPrototype(MobilePosePackage poses, MobileMeshSource[] sources,
            Transform parent, Material diagnosticMaterial,
            MobileSparseTrianglePatch? trianglePatch = null,
            MobilePostNormalDiagnostic? postNormalDiagnostic = null,
            Action<MobileDqInitCheckpoint>? initializationProbe = null)
        {
            this.poses = poses ?? throw new ArgumentNullException(nameof(poses));
            if (sources == null || sources.Length != 25 || parent == null ||
                diagnosticMaterial == null || diagnosticMaterial.shader == null ||
                diagnosticMaterial.shader.name !=
                    "Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic" ||
                poses.FrameCount != 120 || poses.BoneCount != 41)
                throw new ArgumentException("The original 25-mesh DQ candidate is required.");
            int vertices = 0;
            int corners = 0;
            int triangles = 0;
            foreach (MobileMeshSource source in sources)
            {
                if (source == null) throw new ArgumentException("A source mesh is missing.");
                vertices += source.SourceVertexCount;
                corners += source.CornerCount;
                triangles += source.TriangleCount;
            }
            if (vertices != 95796 || corners != 401261 || triangles != 140681)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            if (postNormalDiagnostic != null && !ParentIsIdentity(parent))
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            this.sources = sources;
            this.postNormalDiagnostic = postNormalDiagnostic;
            diagnosticParent = parent;
            postSelectionByCorner = postNormalDiagnostic?.CopySelectionByCorner();
            basis = poses.CoordinateBasis;
            inverseBasis = basis.inverse;
            nativePalette = new Matrix4x4[41];
            dualPalette = new MobileDualQuaternion[41];
            packedPalette = new Vector4[82];
            postNormalScratch = new Vector3[postNormalDiagnostic?.SelectedCornerCount ?? 1];
            rigRoot = new GameObject("MOBILE001DqRigRoot");
            meshObjects = new GameObject[25];
            meshes = new Mesh[25];
            renderers = new MeshRenderer[25];
            try
            {
                rigRoot.transform.SetParent(parent, false);
                gpuPalette = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 82, 16);
                Interlocked.Increment(ref liveOwnedGpuBuffers);
                initializationProbe?.Invoke(MobileDqInitCheckpoint.PaletteBufferAcquired);
                postNormalBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured,
                    postNormalScratch.Length, 12);
                Interlocked.Increment(ref liveOwnedGpuBuffers);
                initializationProbe?.Invoke(MobileDqInitCheckpoint.PostBufferAcquired);
                postNormalBuffer.SetData(postNormalScratch);
                initializationProbe?.Invoke(MobileDqInitCheckpoint.PostBufferInitialized);
                bool reverseWinding = basis.determinant < 0f;
                for (int index = 0; index < sources.Length; index++)
                {
                    CreateMesh(index, diagnosticMaterial, reverseWinding);
                    if (index == 0)
                        initializationProbe?.Invoke(MobileDqInitCheckpoint.FirstRendererBound);
                }
                initializationProbe?.Invoke(MobileDqInitCheckpoint.AllMeshesBuilt);
                if (trianglePatch != null)
                    triangleState = trianglePatch.Attach(meshes[0], reverseWinding);
                ApplyFrame(0);
                initializationProbe?.Invoke(MobileDqInitCheckpoint.InitialPoseApplied);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public int MeshCount => renderers.Length;
        public int Ordinal => ordinal;
        public MobileSparseTrianglePatch.State? TriangleState => triangleState;
        public bool PostNormalsEnabled => postNormalsEnabled;
        public int UploadedPostNormalOrdinal => uploadedPostNormalOrdinal;
        public static int LiveOwnedGpuBuffers => Volatile.Read(ref liveOwnedGpuBuffers);

        public void SetPostNormalDiagnosticEnabled(bool enabled)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileDqPrototype));
            if (faulted) throw new InvalidOperationException("DQ state failed closed.");
            if (enabled && postNormalDiagnostic == null)
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (enabled && !ParentIsIdentity(diagnosticParent))
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            if (enabled && ordinal >= 0)
            {
                if (!postNormalDiagnostic!.SupportsOrdinal(ordinal))
                    throw new MobilePackageException(MobileLoadFailure.InvalidMask);
                postNormalDiagnostic.FillUnityWorldNormals(ordinal, postNormalScratch);
                postNormalBuffer!.SetData(postNormalScratch);
                uploadedPostNormalOrdinal = ordinal;
            }
            postNormalsEnabled = enabled;
            var block = new MaterialPropertyBlock();
            renderers[0].GetPropertyBlock(block);
            block.SetFloat(UsePostNormalsId, enabled ? 1f : 0f);
            block.SetBuffer(PostNormalPaletteId, postNormalBuffer!);
            renderers[0].SetPropertyBlock(block);
        }

        public MeshRenderer Renderer(int meshIndex)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileDqPrototype));
            if ((uint)meshIndex >= (uint)renderers.Length)
                throw new ArgumentOutOfRangeException(nameof(meshIndex));
            return renderers[meshIndex];
        }

        public MobileDqFrameTiming ApplyFrame(int nextOrdinal)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileDqPrototype));
            if (faulted) throw new InvalidOperationException("DQ state failed closed.");
            if ((uint)nextOrdinal >= (uint)poses.FrameCount)
                throw new ArgumentOutOfRangeException(nameof(nextOrdinal));
            if (postNormalsEnabled && !postNormalDiagnostic!.SupportsOrdinal(nextOrdinal))
                throw new MobilePackageException(MobileLoadFailure.InvalidMask);
            if (postNormalsEnabled && !ParentIsIdentity(diagnosticParent))
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            if (nextOrdinal == ordinal)
                return new MobileDqFrameTiming(0d, 0d,
                    new MobileTrianglePatchTiming(0d, 0, 0, 0), 0f);
            long started = Stopwatch.GetTimestamp();
            try
            {
                poses.CopyRigPalette(nextOrdinal, nativePalette);
                float maximumResidual = 0f;
                for (int bone = 0; bone < nativePalette.Length; bone++)
                {
                    Matrix4x4 unity = basis * nativePalette[bone] * inverseBasis;
                    dualPalette[bone] = MobileDualQuaternion.FromNearRigid(unity,
                        RigidResidualLimit, out float residual);
                    if (residual > maximumResidual) maximumResidual = residual;
                    Quaternion real = dualPalette[bone].Real;
                    Quaternion dual = dualPalette[bone].Dual;
                    packedPalette[bone * 2] = new Vector4(real.x, real.y, real.z, real.w);
                    packedPalette[bone * 2 + 1] = new Vector4(dual.x, dual.y, dual.z, dual.w);
                }
                rootWorld = basis * poses.RootWorld(nextOrdinal) * inverseBasis;
                ApplyRootTransform(rigRoot.transform, rootWorld);
                long prepared = Stopwatch.GetTimestamp();
                gpuPalette!.SetData(packedPalette);
                long submitted = Stopwatch.GetTimestamp();
                long postPrepared = submitted;
                long postSubmitted = submitted;
                int postBytes = 0;
                if (postNormalsEnabled)
                {
                    postNormalDiagnostic!.FillUnityWorldNormals(nextOrdinal, postNormalScratch);
                    postPrepared = Stopwatch.GetTimestamp();
                    postNormalBuffer!.SetData(postNormalScratch);
                    postSubmitted = Stopwatch.GetTimestamp();
                    uploadedPostNormalOrdinal = nextOrdinal;
                    postBytes = MobilePostNormalDiagnostic.SelectedCorners * 12;
                }
                MobileTrianglePatchTiming triangles = triangleState?.ApplyFrame(nextOrdinal) ??
                    new MobileTrianglePatchTiming(0d, 0, 0, 0);
                ordinal = nextOrdinal;
                double factor = 1000d / Stopwatch.Frequency;
                return new MobileDqFrameTiming((prepared - started) * factor,
                    (submitted - prepared) * factor, triangles, maximumResidual,
                    (postPrepared - submitted) * factor,
                    (postSubmitted - postPrepared) * factor, postBytes);
            }
            catch
            {
                faulted = true;
                throw;
            }
        }

        // Outside the timed render loop: CPU math for source-vertex/reference comparison.
        public void CopySourcePositions(int meshIndex, Vector3[] target)
        {
            MobileMeshSource source = CheckedSource(meshIndex);
            if (target == null || target.Length != source.SourceVertexCount || ordinal < 0)
                throw new ArgumentException("An exact caller-owned vertex buffer is required.");
            for (int vertex = 0; vertex < target.Length; vertex++)
            {
                int start = source.BoneStarts[vertex];
                int count = source.BoneStarts[vertex + 1] - start;
                MobileDualQuaternion blended = MobileDualQuaternion.Blend(dualPalette,
                    source.BoneIndices, source.BoneWeights, start, count);
                Vector3 rest = basis.MultiplyPoint3x4(source.RigPositions[vertex]);
                target[vertex] = rootWorld.MultiplyPoint3x4(blended.TransformPoint(rest));
            }
        }

        public void CopyCornerNormals(int meshIndex, Vector3[] target)
        {
            MobileMeshSource source = CheckedSource(meshIndex);
            if (target == null || target.Length != source.CornerCount || ordinal < 0)
                throw new ArgumentException("An exact caller-owned corner buffer is required.");
            Matrix4x4 normalBasis = inverseBasis.transpose;
            Matrix4x4 rootNormal = rootWorld.inverse.transpose;
            for (int corner = 0; corner < target.Length; corner++)
            {
                int vertex = source.LoopVertices[corner];
                int start = source.BoneStarts[vertex];
                int count = source.BoneStarts[vertex + 1] - start;
                MobileDualQuaternion blended = MobileDualQuaternion.Blend(dualPalette,
                    source.BoneIndices, source.BoneWeights, start, count);
                Vector3 normal = normalBasis.MultiplyVector(source.RigCornerNormals[corner]);
                target[corner] = rootNormal.MultiplyVector(
                    blended.TransformNormal(normal)).normalized;
            }
        }

        private MobileMeshSource CheckedSource(int meshIndex)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileDqPrototype));
            if (faulted) throw new InvalidOperationException("DQ state failed closed.");
            if ((uint)meshIndex >= (uint)sources.Length)
                throw new ArgumentOutOfRangeException(nameof(meshIndex));
            return sources[meshIndex];
        }

        private void CreateMesh(int index, Material diagnosticMaterial, bool reverseWinding)
        {
            MobileMeshSource source = sources[index];
            var mesh = new Mesh
            {
                name = "MOBILE001DQ_" + source.Descriptor.Name,
                indexFormat = IndexFormat.UInt32
            };
            meshes[index] = mesh;
            mesh.MarkDynamic();
            int corners = source.CornerCount;
            var positions = new Vector3[corners];
            var normals = new Vector3[corners];
            var indices = new List<Vector4>(corners);
            var weights = new List<Vector4>(corners);
            var postSelection = new List<Vector2>(corners);
            Matrix4x4 normalBasis = inverseBasis.transpose;
            for (int corner = 0; corner < corners; corner++)
            {
                int vertex = source.LoopVertices[corner];
                positions[corner] = basis.MultiplyPoint3x4(source.RigPositions[vertex]);
                normals[corner] = normalBasis.MultiplyVector(
                    source.RigCornerNormals[corner]).normalized;
                int start = source.BoneStarts[vertex];
                int count = source.BoneStarts[vertex + 1] - start;
                if (count < 1 || count > 4)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                Vector4 boneIds = Vector4.zero;
                Vector4 boneWeights = Vector4.zero;
                for (int influence = 0; influence < count; influence++)
                {
                    boneIds[influence] = source.BoneIndices[start + influence];
                    boneWeights[influence] = source.BoneWeights[start + influence];
                }
                indices.Add(boneIds);
                weights.Add(boneWeights);
                int selected = index == 0 && postSelectionByCorner != null ?
                    postSelectionByCorner[corner] : -1;
                postSelection.Add(new Vector2(selected, 0f));
            }
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = source.CornerUv;
            mesh.SetUVs(1, indices);
            mesh.SetUVs(2, weights);
            mesh.SetUVs(3, postSelection);
            mesh.subMeshCount = source.Descriptor.MaterialCount;
            for (int material = 0; material < mesh.subMeshCount; material++)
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
            mesh.RecalculateBounds();
            Bounds bounds = mesh.bounds;
            bounds.Expand(Mathf.Max(1f, bounds.size.magnitude));
            mesh.bounds = bounds;
            var meshObject = new GameObject(source.Descriptor.Name,
                typeof(MeshFilter), typeof(MeshRenderer));
            meshObjects[index] = meshObject;
            meshObject.transform.SetParent(rigRoot.transform, false);
            meshObject.GetComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = meshObject.GetComponent<MeshRenderer>();
            renderers[index] = renderer;
            var materials = new Material[source.Descriptor.MaterialCount];
            for (int material = 0; material < materials.Length; material++)
                materials[material] = diagnosticMaterial;
            renderer.sharedMaterials = materials;
            var block = new MaterialPropertyBlock();
            block.SetFloat(UseDqId, 1f);
            block.SetBuffer(DqPaletteId, gpuPalette!);
            block.SetFloat(UsePostNormalsId, 0f);
            block.SetBuffer(PostNormalPaletteId, postNormalBuffer!);
            renderer.SetPropertyBlock(block);
        }

        private static void ApplyRootTransform(Transform target, Matrix4x4 matrix)
        {
            Vector3 right = new Vector3(matrix[0, 0], matrix[1, 0], matrix[2, 0]);
            Vector3 up = new Vector3(matrix[0, 1], matrix[1, 1], matrix[2, 1]);
            Vector3 forward = new Vector3(matrix[0, 2], matrix[1, 2], matrix[2, 2]);
            Vector3 scale = new Vector3(right.magnitude, up.magnitude, forward.magnitude);
            if (scale.x < 0.000001f || scale.y < 0.000001f || scale.z < 0.000001f ||
                matrix.determinant < 0.000001f)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            target.localPosition = new Vector3(matrix[0, 3], matrix[1, 3], matrix[2, 3]);
            target.localRotation = Quaternion.LookRotation(forward / scale.z, up / scale.y);
            target.localScale = scale;
        }

        private static bool ParentIsIdentity(Transform parent)
        {
            Matrix4x4 actual = parent.localToWorldMatrix;
            Matrix4x4 expected = Matrix4x4.identity;
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                {
                    float value = actual[row, column];
                    if (float.IsNaN(value) || float.IsInfinity(value) ||
                        Mathf.Abs(value - expected[row, column]) > 0.00001f)
                        return false;
                }
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                foreach (MeshRenderer renderer in renderers)
                    if (renderer != null)
                    {
                        renderer.enabled = false;
                        renderer.SetPropertyBlock(null);
                    }
                foreach (GameObject meshObject in meshObjects)
                    if (meshObject != null) DestroyOwned(meshObject);
                foreach (Mesh mesh in meshes)
                    if (mesh != null) DestroyOwned(mesh);
                if (rigRoot != null) DestroyOwned(rigRoot);
            }
            finally
            {
                if (gpuPalette != null)
                {
                    gpuPalette.Dispose();
                    Interlocked.Decrement(ref liveOwnedGpuBuffers);
                }
                if (postNormalBuffer != null)
                {
                    postNormalBuffer.Dispose();
                    Interlocked.Decrement(ref liveOwnedGpuBuffers);
                }
            }
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
