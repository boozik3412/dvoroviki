#nullable enable
using System;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobileNeutralNormalCorrectionTests
    {
        private const string ManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string CompressedSha =
            "a472403714b82e1dbe7e39c70963184eddde92b502d9267402cf4a194c01dfdb";
        private const string RawSha =
            "8286187e316faea5369c77abf41e99addd5f02d212cfc7aec29ecb2c62bfa8e2";
        private const string BaseSha =
            "24b8980fc956b7e977883f3fdcef8b41b503b312c11547c2e376f84cca76aec6";
        private const string TargetSha =
            "31266d3feb52a0490bb17e112b94d3d7674ba35ac95148231abd72eec5739ed4";

        [Test]
        public void BoundedNeutralPreNormalsArePinnedAndRemainAnOptionalAlternative()
        {
            string? packageRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string? correctiveRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            Assert.IsNotNull(packageRoot);
            Assert.IsNotNull(correctiveRoot);
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot!, ManifestPin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot!, ManifestPin);
            var sources = new MobileMeshSource[25];
            for (int mesh = 0; mesh < sources.Length; mesh++)
                sources[mesh] = MobileMeshSourceReader.Load(geometry, mesh);
            byte[] frozen = geometry.CopyBuffer("Impulse_Base/corner_normals");
            Vector3[] corrected = MobileNeutralNormalCorrection.LoadRigNormals(correctiveRoot!,
                CompressedSha, RawSha, BaseSha, TargetSha, geometry, sources[0]);
            Assert.AreEqual(MobileNeutralNormalCorrection.BaseCorners, corrected.Length);
            CollectionAssert.AreEqual(frozen, geometry.CopyBuffer("Impulse_Base/corner_normals"),
                "The frozen package must not be mutated.");
            var wrong = Assert.Throws<MobilePackageException>(() =>
                MobileNeutralNormalCorrection.LoadRigNormals(correctiveRoot!,
                    new string('0', 64), RawSha, BaseSha, TargetSha, geometry, sources[0]));
            Assert.AreEqual(MobileLoadFailure.HashMismatch, wrong!.Code);
            wrong = Assert.Throws<MobilePackageException>(() =>
                MobileNeutralNormalCorrection.LoadRigNormals(correctiveRoot!,
                    CompressedSha, RawSha, BaseSha, new string('0', 64), geometry, sources[0]));
            Assert.AreEqual(MobileLoadFailure.HashMismatch, wrong!.Code);

            var parent = new GameObject("MOBILE001OptionalNormalFixture");
            Material? material = null;
            MobileSkinnedPrototype? baseline = null;
            MobileSkinnedPrototype? candidate = null;
            try
            {
                Shader? shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Unlit/Color");
                Assert.IsNotNull(shader);
                material = new Material(shader!);
                baseline = new MobileSkinnedPrototype(poses, sources, parent.transform, material);
                candidate = new MobileSkinnedPrototype(poses, sources, parent.transform,
                    material, corrected);
                Assert.AreEqual(25, candidate.MeshCount);
                Assert.AreEqual(354188, candidate.Renderer(0).sharedMesh.vertexCount);
                Vector3[] baseNormals = baseline.Renderer(0).sharedMesh.normals;
                Vector3[] alternativeNormals = candidate.Renderer(0).sharedMesh.normals;
                int altered = 0;
                for (int corner = 0; corner < baseNormals.Length; corner++)
                    if (Vector3.Distance(baseNormals[corner], alternativeNormals[corner]) > 0.000001f)
                        altered++;
                Assert.Greater(altered, 0);
                Assert.Throws<MobilePackageException>(() =>
                    new MobileSkinnedPrototype(poses, sources, parent.transform,
                        material, new Vector3[1]));
            }
            finally
            {
                candidate?.Dispose();
                baseline?.Dispose();
                if (material != null) UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }
    }
}
