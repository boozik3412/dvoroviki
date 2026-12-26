#nullable enable
using System;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobileSkinnedSourceTests
    {
        private const string ManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";

        [Test]
        public void OriginalAllMeshRigKeepsBoneWeightsBindposesAndSourceData()
        {
            string? root=Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            Assert.IsNotNull(root,"The committed original package is required.");
            MobilePosePackage poses=MobilePoseLoader.LoadInterchange(root!,ManifestPin);
            using MobileGeometryPackage geometry=MobileGeometryReader.Open(root!,ManifestPin);
            Assert.IsTrue(geometry.HasNativeTrianglesForAllOriginalMeshes);
            var sources=new MobileMeshSource[geometry.MeshCount];
            for(int index=0;index<sources.Length;index++)
                sources[index]=MobileMeshSourceReader.Load(geometry,index);
            var parent=new GameObject("MOBILE001SkinnedEditorFixture");
            Material? material=null;
            MobileSkinnedPrototype? candidate=null;
            try
            {
                Shader? shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Unlit/Color");
                Assert.IsNotNull(shader);
                material=new Material(shader!);
                candidate=new MobileSkinnedPrototype(poses,sources,parent.transform,material);
                Assert.AreEqual(25,candidate.MeshCount);
                SkinnedMeshRenderer body=candidate.Renderer(0);
                Assert.AreEqual("Impulse_Base",body.gameObject.name);
                Assert.AreEqual(41,body.bones.Length);
                Assert.AreEqual(SkinQuality.Bone4,body.quality);
                Mesh mesh=body.sharedMesh;
                Assert.AreEqual(354188,mesh.vertexCount);
                Assert.AreEqual(41,mesh.bindposes.Length);
                Assert.AreEqual(354188,mesh.boneWeights.Length);
                Assert.AreEqual(55325,sources[0].AuxiliaryEntries);
                MobileSkinnedFrameTiming timing=candidate.ApplyFrame(36);
                Assert.GreaterOrEqual(timing.PoseMilliseconds,0d);
                Assert.GreaterOrEqual(timing.TransformMilliseconds,0d);
                candidate.ApplyFrame(119);
                candidate.ApplyFrame(0);
                Assert.AreEqual(25,geometry.MeshCount);
            }
            finally
            {
                candidate?.Dispose();
                if(material!=null)UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }
    }
}
