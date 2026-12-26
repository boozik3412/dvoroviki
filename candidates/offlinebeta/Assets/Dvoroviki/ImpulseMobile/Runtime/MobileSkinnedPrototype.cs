#nullable enable
using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.ImpulseMobile
{
    public readonly struct MobileSkinnedFrameTiming
    {
        public MobileSkinnedFrameTiming(double poseMilliseconds, double transformMilliseconds)
        {
            PoseMilliseconds = poseMilliseconds;
            TransformMilliseconds = transformMilliseconds;
        }

        public double PoseMilliseconds { get; }
        public double TransformMilliseconds { get; }
    }

    public sealed class MobileSkinnedPrototype : IDisposable
    {
        private readonly MobilePosePackage poses;
        private readonly Matrix4x4 basis;
        private readonly Matrix4x4 inverseBasis;
        private readonly Matrix4x4[] nativePose;
        private readonly Matrix4x4[] unityPose;
        private readonly Transform[] bones;
        private readonly GameObject rigRoot;
        private readonly GameObject[] meshObjects;
        private readonly Mesh[] meshes;
        private readonly SkinnedMeshRenderer[] renderers;
        private bool disposed;

        public MobileSkinnedPrototype(MobilePosePackage poses, MobileMeshSource[] sources,
            Transform parent, Material technicalMaterial, Vector3[]? correctedBaseRigNormals = null)
        {
            this.poses = poses ?? throw new ArgumentNullException(nameof(poses));
            if (sources == null || sources.Length != 25 || parent == null || technicalMaterial == null ||
                poses.FrameCount != 120 || poses.BoneCount != 41)
                throw new ArgumentException("The original 25-mesh, 120-frame candidate is required.");
            int sourceVertices = 0;
            int corners = 0;
            int triangles = 0;
            foreach (MobileMeshSource source in sources)
            {
                if (source == null) throw new ArgumentException("A source mesh is missing.",nameof(sources));
                sourceVertices += source.SourceVertexCount;
                corners += source.CornerCount;
                triangles += source.TriangleCount;
            }
            if (sourceVertices != 95796 || corners != 401261 || triangles != 140681)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            if (correctedBaseRigNormals != null &&
                correctedBaseRigNormals.Length != sources[0].CornerCount)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            basis = poses.CoordinateBasis;
            inverseBasis = basis.inverse;
            nativePose = new Matrix4x4[41];
            unityPose = new Matrix4x4[41];
            bones = new Transform[41];
            meshObjects = new GameObject[25];
            meshes = new Mesh[25];
            renderers = new SkinnedMeshRenderer[25];
            rigRoot = new GameObject("MOBILE001RigRoot");
            rigRoot.transform.SetParent(parent, false);
            try
            {
                for (int bone = 0; bone < bones.Length; bone++)
                {
                    var boneObject = new GameObject(poses.BoneName(bone));
                    int parentBone = poses.ParentIndex(bone);
                    boneObject.transform.SetParent(parentBone < 0 ? rigRoot.transform : bones[parentBone], false);
                    bones[bone] = boneObject.transform;
                }
                Matrix4x4[] bindposes = BuildBindposes();
                bool reverseWinding = basis.determinant < 0f;
                for (int mesh = 0; mesh < sources.Length; mesh++)
                {
                    Mesh candidate = BuildMesh(sources[mesh], bindposes, reverseWinding,
                        mesh == 0 ? correctedBaseRigNormals : null);
                    meshes[mesh] = candidate;
                    var meshObject = new GameObject(sources[mesh].Descriptor.Name,
                        typeof(SkinnedMeshRenderer));
                    meshObject.transform.SetParent(parent, false);
                    meshObjects[mesh] = meshObject;
                    SkinnedMeshRenderer renderer = meshObject.GetComponent<SkinnedMeshRenderer>();
                    renderer.sharedMesh = candidate;
                    renderer.bones = bones;
                    renderer.rootBone = bones[0];
                    renderer.quality = SkinQuality.Bone4;
                    renderer.updateWhenOffscreen = true;
                    var materials = new Material[sources[mesh].Descriptor.MaterialCount];
                    for (int material = 0; material < materials.Length; material++)
                        materials[material] = technicalMaterial;
                    renderer.sharedMaterials = materials;
                    Bounds bounds = candidate.bounds;
                    bounds.Expand(Mathf.Max(1f, bounds.size.magnitude));
                    renderer.localBounds = bounds;
                    renderers[mesh] = renderer;
                }
                ApplyFrame(0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public int MeshCount => renderers.Length;
        public SkinnedMeshRenderer Renderer(int meshIndex)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileSkinnedPrototype));
            if ((uint)meshIndex >= (uint)renderers.Length)
                throw new ArgumentOutOfRangeException(nameof(meshIndex));
            return renderers[meshIndex];
        }

        public MobileSkinnedFrameTiming ApplyFrame(int ordinal)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobileSkinnedPrototype));
            if ((uint)ordinal >= (uint)poses.FrameCount)
                throw new ArgumentOutOfRangeException(nameof(ordinal));
            long started = Stopwatch.GetTimestamp();
            poses.CopyGlobalPose(ordinal, nativePose);
            for (int bone = 0; bone < bones.Length; bone++)
                unityPose[bone] = basis * nativePose[bone] * inverseBasis;
            Matrix4x4 world = basis * poses.RootWorld(ordinal) * inverseBasis;
            long prepared = Stopwatch.GetTimestamp();
            ApplyLocalTransform(rigRoot.transform, world);
            for (int bone = 0; bone < bones.Length; bone++)
            {
                int parent = poses.ParentIndex(bone);
                Matrix4x4 local = parent < 0 ? unityPose[bone] :
                    unityPose[parent].inverse * unityPose[bone];
                ApplyLocalTransform(bones[bone], local);
            }
            long finished = Stopwatch.GetTimestamp();
            double factor = 1000d / Stopwatch.Frequency;
            return new MobileSkinnedFrameTiming((prepared - started) * factor,
                (finished - prepared) * factor);
        }

        private Matrix4x4[] BuildBindposes()
        {
            var bindposes = new Matrix4x4[bones.Length];
            for (int bone = 0; bone < bones.Length; bone++)
                bindposes[bone] = basis * poses.RestGlobal(bone).inverse * inverseBasis;
            return bindposes;
        }

        private Mesh BuildMesh(MobileMeshSource source, Matrix4x4[] bindposes,
            bool reverseWinding, Vector3[]? correctedRigNormals)
        {
            int corners = source.CornerCount;
            var positions = new Vector3[corners];
            var normals = new Vector3[corners];
            var boneWeights = new BoneWeight[corners];
            Matrix4x4 normalBasis = inverseBasis.transpose;
            for (int corner = 0; corner < corners; corner++)
            {
                int vertex = source.LoopVertices[corner];
                positions[corner] = basis.MultiplyPoint3x4(source.RigPositions[vertex]);
                Vector3 nativeNormal = correctedRigNormals == null ?
                    source.RigCornerNormals[corner] : correctedRigNormals[corner];
                if (float.IsNaN(nativeNormal.x) || float.IsInfinity(nativeNormal.x) ||
                    float.IsNaN(nativeNormal.y) || float.IsInfinity(nativeNormal.y) ||
                    float.IsNaN(nativeNormal.z) || float.IsInfinity(nativeNormal.z) ||
                    nativeNormal.sqrMagnitude < 0.5f)
                    throw new MobilePackageException(MobileLoadFailure.NonFinite);
                normals[corner] = normalBasis.MultiplyVector(nativeNormal).normalized;
                int start = source.BoneStarts[vertex];
                int influenceCount = source.BoneStarts[vertex + 1] - start;
                if (influenceCount < 1 || influenceCount > 4)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                var weight = new BoneWeight();
                for (int influence = 0; influence < influenceCount; influence++)
                {
                    int bone = source.BoneIndices[start + influence];
                    float value = source.BoneWeights[start + influence];
                    switch (influence)
                    {
                        case 0: weight.boneIndex0 = bone; weight.weight0 = value; break;
                        case 1: weight.boneIndex1 = bone; weight.weight1 = value; break;
                        case 2: weight.boneIndex2 = bone; weight.weight2 = value; break;
                        case 3: weight.boneIndex3 = bone; weight.weight3 = value; break;
                    }
                }
                boneWeights[corner] = weight;
            }
            var mesh = new Mesh { name = "MOBILE001Skinned_" + source.Descriptor.Name,
                indexFormat = IndexFormat.UInt32 };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = source.CornerUv;
            mesh.bindposes = bindposes;
            mesh.boneWeights = boneWeights;
            mesh.subMeshCount = source.Descriptor.MaterialCount;
            for (int material = 0; material < source.Descriptor.MaterialCount; material++)
            {
                int[] indices = source.SubmeshTriangles[material];
                if (reverseWinding)
                {
                    indices = (int[])indices.Clone();
                    for (int triangle = 0; triangle < indices.Length; triangle += 3)
                    {
                        int second = indices[triangle + 1];
                        indices[triangle + 1] = indices[triangle + 2];
                        indices[triangle + 2] = second;
                    }
                }
                mesh.SetTriangles(indices, material, false);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void ApplyLocalTransform(Transform target, Matrix4x4 matrix)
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

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (GameObject meshObject in meshObjects)
                if (meshObject != null) DestroyOwned(meshObject);
            foreach (Mesh mesh in meshes)
                if (mesh != null) DestroyOwned(mesh);
            if (rigRoot != null) DestroyOwned(rigRoot);
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
