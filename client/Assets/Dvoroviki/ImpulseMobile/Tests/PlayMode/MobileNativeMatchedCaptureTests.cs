#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Dvoroviki.ImpulseMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobileNativeMatchedCaptureTests
    {
        private const string ManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string ReferencePin =
            "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";

        [UnityTest]
        public IEnumerator NativeBaseAndCandidateUseOneCameraMaterialLightForSixPairs()
        {
            string package=RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string referencePath=RequiredAbsolute("DV_IMPULSE_MOTION_PRIMARY");
            string output=OwnedOutput();
            Assert.AreEqual(ManifestPin,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.AreEqual(ReferencePin,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            Assert.IsFalse(Directory.Exists(output));
            MobilePosePackage poses=MobilePoseLoader.LoadInterchange(package,ManifestPin);
            using MobileGeometryPackage geometry=MobileGeometryReader.Open(package,ManifestPin);
            var sources=new MobileMeshSource[25];
            for(int index=0;index<sources.Length;index++)
                sources[index]=MobileMeshSourceReader.Load(geometry,index);
            var candidateRoot=new GameObject("MOBILE001CandidateBaseWithContextHidden");
            var referenceRoot=new GameObject("MOBILE001NativeBaseReference");
            var cameraObject=new GameObject("MOBILE001NativeMatchedCamera",typeof(Camera));
            var lightObject=new GameObject("MOBILE001NativeMatchedLight",typeof(Light));
            Material? material=null;
            RenderTexture? target=null;
            MobileSkinnedPrototype? candidate=null;
            ImpulseMotionPreviewHost? native=null;
            try
            {
                Shader? shader=Shader.Find("Universal Render Pipeline/Lit");
                Assert.IsNotNull(shader,"This matched capture requires the same URP Lit shader.");
                material=new Material(shader!);
                Color color=new Color(0.68f,0.79f,0.94f,1f);
                if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",color);
                else material.color=color;
                candidate=new MobileSkinnedPrototype(poses,sources,candidateRoot.transform,material);
                Assert.AreEqual(25,candidate.MeshCount);
                for(int index=1;index<25;index++)candidate.Renderer(index).enabled=false;
                native=new ImpulseMotionPreviewHost();
                Assert.IsTrue(native.TryAttach(referencePath,
                    new ImpulseMotionExpectedPin(ReferencePin),out ImpulseMotionError attachError),
                    "Native Base attach failed: "+attachError);
                var referenceRenderer=referenceRoot.AddComponent<MeshRenderer>();
                var referenceFilter=referenceRoot.AddComponent<MeshFilter>();
                referenceRenderer.sharedMaterial=material;
                referenceFilter.sharedMesh=native.CurrentMesh;
                referenceRoot.SetActive(false);

                Camera camera=cameraObject.GetComponent<Camera>();
                camera.enabled=false;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(0.025f,0.035f,0.055f);
                camera.orthographic=true;
                camera.nearClipPlane=0.01f;
                camera.farClipPlane=10000f;
                target=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());
                camera.targetTexture=target;
                Light light=lightObject.GetComponent<Light>();
                light.type=LightType.Directional;
                light.intensity=1.4f;
                light.transform.rotation=Quaternion.Euler(38f,-25f,0f);
                candidate.ApplyFrame(0);
                Bounds body=native.CurrentMesh!.bounds;
                float distance=Mathf.Max(3f,body.size.magnitude*1.5f);
                Directory.CreateDirectory(output);
                var views=new List<string>();
                CapturePair("full-001",0,-1,1.4f,new Vector3(0f,0f,1f),
                    candidate,native,candidateRoot,referenceRoot,referenceFilter,
                    camera,light,target,body,distance,output,views);
                CapturePair("head-front-024",23,24,0.16f,new Vector3(0f,0f,1f),
                    candidate,native,candidateRoot,referenceRoot,referenceFilter,
                    camera,light,target,body,distance,output,views);
                CapturePair("head-front-058",57,24,0.16f,new Vector3(0f,0f,1f),
                    candidate,native,candidateRoot,referenceRoot,referenceFilter,
                    camera,light,target,body,distance,output,views);
                CapturePair("head-profile-037",36,24,0.17f,new Vector3(1f,0f,0f),
                    candidate,native,candidateRoot,referenceRoot,referenceFilter,
                    camera,light,target,body,distance,output,views);
                CapturePair("left-hand-041",40,30,0.11f,new Vector3(0f,0f,1f),
                    candidate,native,candidateRoot,referenceRoot,referenceFilter,
                    camera,light,target,body,distance,output,views);
                CapturePair("right-hand-041",40,40,0.11f,new Vector3(0f,0f,1f),
                    candidate,native,candidateRoot,referenceRoot,referenceFilter,
                    camera,light,target,body,distance,output,views);
                WriteTextNew(Path.Combine(output,"capture-manifest.json"),
                    "{\"state\":\"SIX_MATCHED_NATIVE_BASE_VS_SKINNED_BASE_PAIRS\","+
                    "\"reference_domain\":\"Impulse_Base only\","+
                    "\"other_24_meshes\":\"hidden in both views\","+
                    "\"material\":\"same neutral URP Lit technical material\","+
                    "\"source_reference_sha256\":\""+ReferencePin+"\","+
                    "\"package_manifest_sha256\":\""+ManifestPin+"\","+
                    "\"views\":["+string.Join(",",views)+"]}");
            }
            finally
            {
                referenceRoot.SetActive(false);
                native?.Dispose();
                candidate?.Dispose();
                if(target!=null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture=null;
                    target.Release();
                    UnityEngine.Object.Destroy(target);
                }
                if(material!=null)UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(referenceRoot);
                UnityEngine.Object.Destroy(candidateRoot);
                UnityEngine.Object.Destroy(lightObject);
                UnityEngine.Object.Destroy(cameraObject);
            }
            yield return null;
        }

        private static void CapturePair(string label,int ordinal,int bone,float sizeRatio,
            Vector3 direction,MobileSkinnedPrototype candidate,ImpulseMotionPreviewHost native,
            GameObject candidateRoot,GameObject referenceRoot,MeshFilter referenceFilter,
            Camera camera,Light light,RenderTexture target,Bounds body,float distance,
            string output,List<string> views)
        {
            candidate.ApplyFrame(ordinal);
            Vector3 center=bone<0 ? body.center : candidate.Renderer(0).bones[bone].position;
            camera.orthographicSize=bone<0 ? Mathf.Max(body.extents.y,body.extents.x)*sizeRatio :
                Mathf.Max(0.08f,body.size.y*sizeRatio);
            camera.transform.position=center+direction.normalized*distance;
            camera.transform.LookAt(center);
            light.transform.rotation=Quaternion.Euler(38f,-25f,0f);
            Assert.IsTrue(native.TrySetTime((ordinal+0.25d)/30d,out ImpulseMotionError error),
                "Native frame "+(ordinal+1)+" failed: "+error);
            referenceFilter.sharedMesh=native.CurrentMesh;
            candidateRoot.SetActive(false);
            referenceRoot.SetActive(true);
            Capture(camera,target,Path.Combine(output,"ref-"+label+".png"));
            referenceRoot.SetActive(false);
            candidateRoot.SetActive(true);
            Capture(camera,target,Path.Combine(output,"candidate-"+label+".png"));
            views.Add("{\"label\":\""+label+"\",\"frame\":"+(ordinal+1)+
                ",\"bone\":"+bone+",\"ortho_size\":"+
                camera.orthographicSize.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+
                ",\"reference_ordinal\":"+native.CurrentOrdinal+"}");
        }

        private static void Capture(Camera camera,RenderTexture target,string path)
        {
            RenderTexture? previous=RenderTexture.active;
            Texture2D? pixels=null;
            try
            {
                camera.Render();
                RenderTexture.active=target;
                pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                pixels.Apply(false,false);
                var colors=new HashSet<int>();
                foreach(Color32 color in pixels.GetPixels32())
                    colors.Add(color.r*65536+color.g*256+color.b);
                Assert.Greater(colors.Count,12,"Matched surface is not visible.");
                byte[] png=pixels.EncodeToPNG();
                Assert.Greater(png.Length,1024);
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                file.Write(png,0,png.Length);
                file.Flush(true);
            }
            finally
            {
                RenderTexture.active=previous;
                if(pixels!=null)UnityEngine.Object.Destroy(pixels);
            }
        }

        private static void WriteTextNew(string path,string value)
        {
            using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            byte[] bytes=new UTF8Encoding(false,true).GetBytes(value+"\n");
            file.Write(bytes,0,bytes.Length);
            file.Flush(true);
        }

        private static string RequiredAbsolute(string name)
        {
            string? value=Environment.GetEnvironmentVariable(name);
            if(string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new IOException("Exact absolute input required: "+name);
            return Path.GetFullPath(value);
        }

        private static string OwnedOutput()
        {
            string output=RequiredAbsolute("DV_IMPULSE_MOBILE_RUNTIME02_OUTPUT_ROOT");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string parent=Path.Combine(repo,"builds","DV-IMPULSE-MOBILE001-UNITY","runtime02");
            if(!output.StartsWith(parent+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Runtime02 output escaped the owned root.");
            return output;
        }
    }
}
