#nullable enable
using System;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobilePostNormalDiagnosticTests
    {
        private const string PackagePin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string PostPin =
            "46419bc5806e9e311ca62487076f465c63599fe55b0ed066c921fcd192ae8ccd";

        [Test]
        public void PinnedSelectionAndEveryFrameRejectUndefinedNativeDirections()
        {
            string? packageRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string? postRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_POST_NORMAL_ROOT");
            Assert.IsNotNull(packageRoot);
            Assert.IsNotNull(postRoot);
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot!, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot!, PackagePin);
            MobileMeshSource body = MobileMeshSourceReader.Load(geometry, 0);
            MobilePostNormalDiagnostic diagnostic = MobilePostNormalDiagnostic.Open(
                postRoot!, PostPin, body, poses);
            Assert.IsFalse(diagnostic.EnabledByDefault);
            Assert.AreEqual(4021, diagnostic.SelectedCornerCount);
            Assert.AreEqual(6, diagnostic.UnsupportedFrameCount);
            Assert.Less(diagnostic.UnselectedMaximumDegrees, 15f);
            int[] selection = diagnostic.CopySelectionByCorner();
            Assert.AreEqual(354188, selection.Length);
            int selected = 0;
            foreach (int value in selection) if (value >= 0) selected++;
            Assert.AreEqual(4021, selected);
            Assert.GreaterOrEqual(selection[76664], 0);
            Assert.GreaterOrEqual(selection[6711], 0);
            selection[76664] = -1;
            Assert.GreaterOrEqual(diagnostic.CopySelectionByCorner()[76664], 0,
                "Caller mutation must not change the verified selection.");
            int zeros = 0;
            for (int ordinal = 0; ordinal < 120; ordinal++)
            {
                zeros += diagnostic.ZeroCount(ordinal);
                bool expectedUnsupported = ordinal == 55 || ordinal == 56 ||
                    ordinal == 58 || ordinal == 59 || ordinal == 60 || ordinal == 61;
                Assert.AreEqual(!expectedUnsupported, diagnostic.SupportsOrdinal(ordinal));
            }
            Assert.AreEqual(30, zeros);
            var normals = new Vector3[4021];
            diagnostic.FillUnityWorldNormals(23, normals);
            foreach (Vector3 normal in normals)
                Assert.That(normal.magnitude, Is.InRange(0.99f, 1.01f));
            for (int index = 0; index < normals.Length; index++)
                normals[index] = Vector3.one;
            var unsupported = Assert.Throws<MobilePackageException>(() =>
                diagnostic.FillUnityWorldNormals(55, normals));
            Assert.AreEqual(MobileLoadFailure.InvalidMask, unsupported!.Code);
            Assert.AreEqual(Vector3.one, normals[0],
                "Unsupported frame must be rejected before partial writes.");
            Assert.AreEqual(Vector3.one, normals[normals.Length - 1]);
        }

        [Test]
        public void WrongManifestPinAndUnsafePathFailBeforePayloadUse()
        {
            string? packageRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string? postRoot = Environment.GetEnvironmentVariable("DV_IMPULSE_POST_NORMAL_ROOT");
            Assert.IsNotNull(packageRoot);
            Assert.IsNotNull(postRoot);
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot!, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot!, PackagePin);
            MobileMeshSource body = MobileMeshSourceReader.Load(geometry, 0);
            var wrong = Assert.Throws<MobilePackageException>(() =>
                MobilePostNormalDiagnostic.Open(postRoot!, new string('0', 64), body, poses));
            Assert.AreEqual(MobileLoadFailure.HashMismatch, wrong!.Code);
            wrong = Assert.Throws<MobilePackageException>(() =>
                MobilePostNormalDiagnostic.Open("relative/not-allowed", PostPin, body, poses));
            Assert.AreEqual(MobileLoadFailure.InvalidArgument, wrong!.Code);
        }
    }
}
