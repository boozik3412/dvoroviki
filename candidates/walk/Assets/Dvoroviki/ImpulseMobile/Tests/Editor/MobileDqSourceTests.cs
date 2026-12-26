#nullable enable
using System;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobileDqSourceTests
    {
        private const string PackagePin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string CorrectivePin =
            "90d35f695fe6a212ac61ed4c7393b39414d5900b9d5c999c7557d1962b068874";

        [Test]
        public void RigidSingleBoneAntipodalBlendAndNonRigidFailClosed()
        {
            Matrix4x4 rigid = Matrix4x4.TRS(new Vector3(1f, 2f, 3f),
                Quaternion.Euler(0f, 0f, 90f), Vector3.one);
            MobileDualQuaternion first = MobileDualQuaternion.FromNearRigid(rigid,
                0.0001f, out float residual);
            Assert.Less(residual, 0.00001f);
            Vector3 point = new Vector3(1f, 0f, 0f);
            Assert.Less(Vector3.Distance(first.TransformPoint(point),
                rigid.MultiplyPoint3x4(point)), 0.00001f);
            Assert.Less(Vector3.Angle(first.TransformNormal(Vector3.right),
                rigid.MultiplyVector(Vector3.right)), 0.001f);

            Quaternion real = first.Real;
            Quaternion dual = first.Dual;
            var antipodal = new MobileDualQuaternion(
                new Quaternion(-real.x, -real.y, -real.z, -real.w),
                new Quaternion(-dual.x, -dual.y, -dual.z, -dual.w));
            MobileDualQuaternion blended = MobileDualQuaternion.Blend(
                new[] { first, antipodal }, new byte[] { 0, 1 },
                new[] { 0.5f, 0.5f }, 0, 2);
            Assert.Less(Vector3.Distance(blended.TransformPoint(point),
                first.TransformPoint(point)), 0.00001f);
            Matrix4x4 scaled = Matrix4x4.TRS(Vector3.zero,
                Quaternion.identity, new Vector3(1.01f, 1f, 1f));
            var invalid = Assert.Throws<MobilePackageException>(() =>
                MobileDualQuaternion.FromNearRigid(scaled, 0.0001f, out _));
            Assert.AreEqual(MobileLoadFailure.InvalidMatrix, invalid!.Code);
            Matrix4x4 reflected = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            invalid = Assert.Throws<MobilePackageException>(() =>
                MobileDualQuaternion.FromNearRigid(reflected, 0.0001f, out _));
            Assert.AreEqual(MobileLoadFailure.InvalidMatrix, invalid!.Code);
            invalid = Assert.Throws<MobilePackageException>(() =>
                MobileDualQuaternion.Blend(new[] { first }, new byte[] { 2 },
                    new[] { 1f }, 0, 1));
            Assert.AreEqual(MobileLoadFailure.SchemaMismatch, invalid!.Code);
        }

        [Test]
        public void CommittedSparseTrianglesRestoreBaseAcrossSeeksAndKeepMaterialRows()
        {
            string? packageRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string? correctiveRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            Assert.IsNotNull(packageRoot);
            Assert.IsNotNull(correctiveRoot);
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot!, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot!, PackagePin);
            var sources = new MobileMeshSource[25];
            for (int index = 0; index < sources.Length; index++)
                sources[index] = MobileMeshSourceReader.Load(geometry, index);
            MobileSparseTrianglePatch patch = MobileSparseTrianglePatch.Open(correctiveRoot!,
                CorrectivePin, geometry, sources[0]);
            Assert.AreEqual(120, patch.VerifiedFrameCount);
            Assert.AreEqual(122852, patch.TriangleCount);
            var mismatch = Assert.Throws<MobilePackageException>(() =>
                MobileSparseTrianglePatch.Open(correctiveRoot!, new string('0', 64),
                    geometry, sources[0]));
            Assert.AreEqual(MobileLoadFailure.HashMismatch, mismatch!.Code);

            var parent = new GameObject("MOBILE001SparseTrianglesEditorFixture");
            Material? material = null;
            MobileSkinnedPrototype? skinned = null;
            try
            {
                Shader? shader = Shader.Find("Universal Render Pipeline/Lit") ??
                    Shader.Find("Unlit/Color");
                Assert.IsNotNull(shader);
                material = new Material(shader!);
                skinned = new MobileSkinnedPrototype(poses, sources,
                    parent.transform, material);
                MobileSparseTrianglePatch.State state = patch.Attach(
                    skinned.Renderer(0).sharedMesh,
                    poses.CoordinateBasis.determinant < 0f);
                foreach (int ordinal in new[] { 0, 36, 79, 119, 1, 119, 37, 0 })
                {
                    MobileTrianglePatchTiming timing = state.ApplyFrame(ordinal);
                    Assert.GreaterOrEqual(timing.Milliseconds, 0d);
                    Assert.LessOrEqual(timing.SubmittedIndexBytes, 122852 * 12);
                    byte[] reconstructed = state.CopyCurrentNativeTriangleBytes();
                    using SHA256 sha = SHA256.Create();
                    string actual = BitConverter.ToString(sha.ComputeHash(reconstructed))
                        .Replace("-", string.Empty).ToLowerInvariant();
                    Assert.AreEqual(patch.ExpectedTriangleSha(ordinal), actual);
                }
                Assert.Throws<ArgumentOutOfRangeException>(() => state.ApplyFrame(120));
                MobileTrianglePatchTiming repeat = state.ApplyFrame(0);
                Assert.AreEqual(0, repeat.SetIndexCalls);
            }
            finally
            {
                skinned?.Dispose();
                if (material != null) UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }
    }
}
