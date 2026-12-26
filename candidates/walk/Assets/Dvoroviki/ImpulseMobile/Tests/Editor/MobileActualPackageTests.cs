#nullable enable
using System;
using NUnit.Framework;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobileActualPackageTests
    {
        [Test]
        public void CommittedOriginalGeometryAndSkeletonRemainCompleteAndBounded()
        {
            string? root=Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string? pin=Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_MANIFEST_SHA256");
            Assert.IsNotNull(root,"An exact committed package root is required.");
            Assert.IsNotNull(pin,"An exact committed manifest SHA256 is required.");
            MobilePosePackage poses=MobilePoseLoader.LoadInterchange(root!,pin!);
            using MobileGeometryPackage geometry=MobileGeometryReader.Open(root!,pin!);
            Assert.AreEqual(120,poses.FrameCount);
            Assert.AreEqual(41,poses.BoneCount);
            Assert.AreEqual(25,geometry.MeshCount);
            Assert.AreEqual(525,geometry.BufferCount);
            Assert.IsTrue(geometry.HasNativeTrianglesForAllOriginalMeshes);
            CollectionAssert.IsEmpty(geometry.CopyMissingNativeTriangles());

            int vertices=0;
            int corners=0;
            int triangles=0;
            int auxiliary=0;
            for(int mesh=0;mesh<geometry.MeshCount;mesh++)
            {
                MobileMeshSource source=MobileMeshSourceReader.Load(geometry,mesh);
                vertices+=source.SourceVertexCount;
                corners+=source.CornerCount;
                triangles+=source.TriangleCount;
                auxiliary+=source.AuxiliaryEntries;
                Assert.AreEqual(source.Descriptor.Vertices,source.SourceVertexCount);
                Assert.AreEqual(source.Descriptor.Corners,source.CornerCount);
            }
            Assert.AreEqual(95796,vertices);
            Assert.AreEqual(401261,corners);
            Assert.AreEqual(140681,triangles);
            Assert.AreEqual(55325,auxiliary);
            Assert.AreEqual(86374,poses.SourceVertexCount);
        }
    }
}
