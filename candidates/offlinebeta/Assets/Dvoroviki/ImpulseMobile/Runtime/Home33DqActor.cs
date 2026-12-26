#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    // Production material/normal adapter over the existing tested DQ implementation.
    // No change to the old prototype, source mesh, weights, or diagnostic evidence.
    public sealed class Home33DqActor : IDisposable
    {
        private readonly MobilePosePackage poses;
        private readonly Home33NormalFrames normals, otherNormals;
        private readonly Transform stage;
        private readonly int headBone;
        private readonly Matrix4x4 hairRest;
        private readonly Matrix4x4 normalToStage;
        private int appliedOrdinal = -1;
        public double LastDecodeMilliseconds { get; private set; }
        public double LastUploadMilliseconds { get; private set; }
        private readonly Matrix4x4[] palette = new Matrix4x4[41];
        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private MobileDqPrototype? body;
        private GraphicsBuffer? normalBuffer, otherNormalBuffer;
        private GameObject? hair;
        private bool disposed;
        public int Ordinal => body?.Ordinal ?? -1;
        public int NormalZeroCount => normals.ZeroCount;
        public long CompressedNormalBytes => normals.CompressedBytes + otherNormals.CompressedBytes;
        public long NormalWorkingBytes => (normals.DecodedBytes + otherNormals.DecodedBytes) * 3L + (normals.CornerCount + otherNormals.CornerCount) * 4L; // bytes + Vector3 + GPU
        public MeshRenderer BodyRenderer(int index) => body!.Renderer(index);
        public MeshRenderer HairRenderer => hair!.GetComponent<MeshRenderer>();

        public Home33DqActor(MobilePosePackage poses, MobileMeshSource[] sources,
            Transform stage, Material[][] canonicalMaterials, Shader productionShader,
            Shader existingDiagnosticShader, Shader hairShader, Home33NormalFrames normals, Home33NormalFrames otherNormals,
            Mesh canonicalHair, Material[] hairMaterials, int headBone,
            Matrix4x4 hairRestInUnityStage, Matrix4x4 capturedBodyMeshWorld, Matrix4x4[] otherNormalToStage, Bounds fullLoopBounds, MobileSparseTrianglePatch? trianglePatch)
        {
            this.poses = poses ?? throw new ArgumentNullException(nameof(poses));
            this.normals = normals ?? throw new ArgumentNullException(nameof(normals));
            this.otherNormals = otherNormals ?? throw new ArgumentNullException(nameof(otherNormals));
            this.stage = stage != null ? stage : throw new ArgumentNullException(nameof(stage));
            if (productionShader == null || !productionShader.isSupported ||
                productionShader.name != "Dvoroviki/ImpulseHome33DqPBR" ||
                existingDiagnosticShader == null || hairShader == null || !hairShader.isSupported ||
                hairShader.name != "Dvoroviki/ImpulseHome33HairPBR" || canonicalMaterials == null ||
                canonicalMaterials.Length != 25 || sources == null || sources.Length != 25 ||
                otherNormalToStage == null || otherNormalToStage.Length != 24 ||
                canonicalHair == null || hairMaterials == null ||
                canonicalHair.subMeshCount != hairMaterials.Length ||
                (uint)headBone >= (uint)poses.BoneCount || poses.BoneName(headBone) != "Head")
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            this.headBone = headBone;
            hairRest = hairRestInUnityStage;
            normalToStage = (poses.CoordinateBasis * capturedBodyMeshWorld).inverse.transpose;
            try
            {
                var diagnostic = new Material(existingDiagnosticShader);
                ownedMaterials.Add(diagnostic);
                body = new MobileDqPrototype(poses, sources, stage, diagnostic, trianglePatch);
                normalBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured,
                    normals.VectorCount, 12);
                otherNormalBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, otherNormals.VectorCount, 12);
                int otherCornerOffset = 0;
                for (int index = 0; index < 25; index++)
                {
                    MeshRenderer renderer = body.Renderer(index);
                    Material[] source = canonicalMaterials[index];
                    if (source == null || source.Length != renderer.sharedMaterials.Length)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                    var replacements = new Material[source.Length];
                    for (int slot = 0; slot < source.Length; slot++)
                    {
                        Material material = source[slot];
                        if (material == null || material.shader == null ||
                            material.shader.name != "Dvoroviki/ImpulseNeutralPBR" ||
                            material.GetFloat("_UseNormalMap") > .5f ||
                            material.GetFloat("_HairMode") > .5f)
                            throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                        replacements[slot] = new Material(material) { shader = productionShader };
                        ownedMaterials.Add(replacements[slot]);
                    }
                    renderer.sharedMaterials = replacements;
                    renderer.gameObject.layer = stage.gameObject.layer;
                    renderer.GetPropertyBlock(properties);
                    properties.SetFloat("_Home33PostNormals", 1f);
                    properties.SetMatrix("_Home33PostNormalBasis", index == 0 ? normalToStage : otherNormalToStage[index - 1]);
                    // Always bind valid buffers; mobile drivers may validate inactive branches.
                    properties.SetBuffer("_Home33Normals", index == 0 ? normalBuffer : otherNormalBuffer);
                    renderer.SetPropertyBlock(properties);
                    Mesh partMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Home33NormalFrames field = index == 0 ? normals : otherNormals;
                    int offset = index == 0 ? 0 : otherCornerOffset;
                    var normalSelection = new List<Vector2>(partMesh.vertexCount);
                    for (int corner = 0; corner < partMesh.vertexCount; corner++)
                        normalSelection.Add(new Vector2(field.VectorIndex(offset + corner), 0));
                    partMesh.SetUVs(3, normalSelection);
                    if (index > 0) otherCornerOffset += partMesh.vertexCount;
                }
                if (otherCornerOffset != otherNormals.CornerCount)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                Mesh mesh = body.Renderer(0).GetComponent<MeshFilter>().sharedMesh;
                if (mesh.vertexCount != normals.CornerCount)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                foreach (Material material in hairMaterials)
                    if (material == null || material.shader == null || !material.shader.isSupported)
                        throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                hair = new GameObject("Home33CanonicalHair", typeof(MeshFilter), typeof(MeshRenderer));
                hair.transform.SetParent(stage, false);
                hair.layer = stage.gameObject.layer;
                hair.GetComponent<MeshFilter>().sharedMesh = canonicalHair;
                var ownedHairMaterials = new Material[hairMaterials.Length];
                for (int slot = 0; slot < hairMaterials.Length; slot++)
                {
                    ownedHairMaterials[slot] = new Material(hairMaterials[slot]) { shader = hairShader };
                    ownedMaterials.Add(ownedHairMaterials[slot]);
                }
                HairRenderer.sharedMaterials = ownedHairMaterials;
                HairRenderer.localBounds = fullLoopBounds; // Shader-deformed mesh: never mutate source bounds.
                ApplyFrame(0);
            }
            catch { Dispose(); throw; }
        }

        public void ApplyFrame(int ordinal)
        {
            if (disposed) throw new ObjectDisposedException(nameof(Home33DqActor));
            if (ordinal == appliedOrdinal) return;
            try
            {
                body!.ApplyFrame(ordinal);
                Matrix4x4 basis = poses.CoordinateBasis;
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                Vector3[] normalFrame = normals.Decode(ordinal);
                Vector3[] otherFrame = otherNormals.Decode(ordinal);
                long decoded = System.Diagnostics.Stopwatch.GetTimestamp();
                normalBuffer!.SetData(normalFrame);
                otherNormalBuffer!.SetData(otherFrame);
                long uploaded = System.Diagnostics.Stopwatch.GetTimestamp();
                LastDecodeMilliseconds = (decoded - started) * 1000d / System.Diagnostics.Stopwatch.Frequency;
                LastUploadMilliseconds = (uploaded - decoded) * 1000d / System.Diagnostics.Stopwatch.Frequency;
                Matrix4x4 stageNormal = stage.localToWorldMatrix.inverse.transpose;
                for (int index = 0; index < 25; index++)
                {
                    body.Renderer(index).GetPropertyBlock(properties);
                    properties.SetMatrix("_Home33StageNormal", stageNormal);
                    body.Renderer(index).SetPropertyBlock(properties);
                }
                poses.CopyRigPalette(ordinal, palette);
                Matrix4x4 pose = basis * poses.RootWorld(ordinal) * palette[headBone] *
                    basis.inverse * hairRest;
                // Supplied canonical hair is in Unity stage rest coordinates; reject shear/stretch.
                MobileDualQuaternion.FromNearRigid(pose, .0001f, out _);
                HairRenderer.GetPropertyBlock(properties);
                properties.SetMatrix("_Home33HairMatrix", pose);
                properties.SetMatrix("_Home33HairNormal", pose.inverse.transpose);
                HairRenderer.SetPropertyBlock(properties); // Preserve all matrix components, no TRS approximation.
                appliedOrdinal = ordinal;
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                if (hair != null) { hair.SetActive(false); DestroyOwned(hair); hair = null; }
                body?.Dispose();
                body = null;
            }
            finally
            {
                normalBuffer?.Dispose();
                normalBuffer = null;
                otherNormalBuffer?.Dispose(); otherNormalBuffer = null;
                foreach (Material material in ownedMaterials) DestroyOwned(material);
                ownedMaterials.Clear();
            }
        }
        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
