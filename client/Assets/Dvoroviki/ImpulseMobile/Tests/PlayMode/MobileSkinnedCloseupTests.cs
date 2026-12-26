#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobileSkinnedCloseupTests
    {
        private const string ManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";

        [UnityTest]
        public IEnumerator MatchedProtectedHeadNeckAndHandViewsKeepCameraAndLightFixed()
        {
            string? package=Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string? output=Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_RUNTIME02_OUTPUT_ROOT");
            Assert.IsNotNull(package);
            Assert.IsNotNull(output);
            Assert.IsTrue(Path.IsPathFullyQualified(package!));
            Assert.IsTrue(Path.IsPathFullyQualified(output!));
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string ownedParent=Path.Combine(repo,"builds","DV-IMPULSE-MOBILE001-UNITY","runtime02");
            output=Path.GetFullPath(output!);
            Assert.IsTrue(output.StartsWith(ownedParent+Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(Directory.Exists(output));
            Assert.AreEqual(ManifestPin,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));

            MobilePosePackage poses=MobilePoseLoader.LoadInterchange(package!,ManifestPin);
            using MobileGeometryPackage geometry=MobileGeometryReader.Open(package!,ManifestPin);
            var sources=new MobileMeshSource[25];
            for(int mesh=0;mesh<sources.Length;mesh++)
                sources[mesh]=MobileMeshSourceReader.Load(geometry,mesh);
            var cpuRoot=new GameObject("MOBILE001CloseupCpu");
            var skinnedRoot=new GameObject("MOBILE001CloseupSkinned");
            var cameraObject=new GameObject("MOBILE001CloseupCamera",typeof(Camera));
            var lightObject=new GameObject("MOBILE001CloseupLight",typeof(Light));
            MobileCpuPrototype? cpu=null;
            MobileSkinnedPrototype? skinned=null;
            RenderTexture? target=null;
            Material? material=null;
            try
            {
                Shader? shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Unlit/Color");
                Assert.IsNotNull(shader);
                material=new Material(shader!);
                Color color=new Color(0.68f,0.79f,0.94f,1f);
                if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",color);
                else material.color=color;
                cpu=new MobileCpuPrototype(poses,sources,cpuRoot.transform,material);
                skinned=new MobileSkinnedPrototype(poses,sources,skinnedRoot.transform,material);
                MeshRenderer[] originalRenderers=cpuRoot.GetComponentsInChildren<MeshRenderer>();
                Assert.AreEqual(25,originalRenderers.Length);
                Bounds body=originalRenderers[0].bounds;
                for(int index=1;index<originalRenderers.Length;index++)
                    body.Encapsulate(originalRenderers[index].bounds);
                cpuRoot.SetActive(false);
                skinnedRoot.SetActive(true);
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
                skinned.ApplyFrame(36);
                float distance=Mathf.Max(3f,body.size.magnitude*1.5f);
                Directory.CreateDirectory(output);

                var views=new List<string>();
                CapturePair("head-front-037",36,24,0.16f,new Vector3(0f,0f,1f),
                    false,cpu,skinned,cpuRoot,skinnedRoot,camera,light,target,body,distance,output,views);
                CapturePair("head-three-quarter-037",36,24,0.16f,new Vector3(0.7f,0.08f,0.7f),
                    false,cpu,skinned,cpuRoot,skinnedRoot,camera,light,target,body,distance,output,views);
                CapturePair("neck-front-038",37,23,0.14f,new Vector3(0f,0f,1f),
                    false,cpu,skinned,cpuRoot,skinnedRoot,camera,light,target,body,distance,output,views);
                CapturePair("left-hand-039",38,30,0.11f,new Vector3(0f,0f,1f),
                    false,cpu,skinned,cpuRoot,skinnedRoot,camera,light,target,body,distance,output,views);
                CapturePair("right-hand-041",40,40,0.11f,new Vector3(0f,0f,1f),
                    false,cpu,skinned,cpuRoot,skinnedRoot,camera,light,target,body,distance,output,views);
                CapturePair("head-grazing-side-037",36,24,0.17f,new Vector3(1f,0f,0f),
                    true,cpu,skinned,cpuRoot,skinnedRoot,camera,light,target,body,distance,output,views);
                WriteTextNew(Path.Combine(output,"matched-views.json"),
                    "{\"state\":\"MATCHED_TECHNICAL_CLOSEUPS_NOT_ART_APPROVAL\","+
                    "\"material\":\"same neutral URP Lit\",\"views\":["+
                    string.Join(",",views)+"]}");
            }
            finally
            {
                skinned?.Dispose();
                cpu?.Dispose();
                if(target!=null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture=null;
                    target.Release();
                    UnityEngine.Object.Destroy(target);
                }
                if(material!=null)UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(lightObject);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(cpuRoot);
                UnityEngine.Object.Destroy(skinnedRoot);
            }
            yield return null;
        }

        private static void CapturePair(string label,int ordinal,int bone,float sizeRatio,
            Vector3 direction,bool grazing,MobileCpuPrototype cpu,
            MobileSkinnedPrototype skinned,GameObject cpuRoot,GameObject skinnedRoot,
            Camera camera,Light light,RenderTexture target,Bounds body,float distance,
            string output,List<string> views)
        {
            skinned.ApplyFrame(ordinal);
            Vector3 center=skinned.Renderer(0).bones[bone].position;
            camera.orthographicSize=Mathf.Max(0.08f,body.size.y*sizeRatio);
            camera.transform.position=center+direction.normalized*distance;
            camera.transform.LookAt(center);
            light.transform.rotation=grazing ? Quaternion.Euler(15f,80f,0f) :
                Quaternion.Euler(38f,-25f,0f);
            skinnedRoot.SetActive(false);
            cpuRoot.SetActive(true);
            cpu.ApplyFrame(ordinal);
            Capture(camera,target,Path.Combine(output,"cpu-"+label+".png"));
            cpuRoot.SetActive(false);
            skinnedRoot.SetActive(true);
            skinned.ApplyFrame(ordinal);
            Capture(camera,target,Path.Combine(output,"skinned-"+label+".png"));
            views.Add("{\"label\":\""+label+"\",\"frame\":"+(ordinal+1)+
                ",\"bone\":"+bone+",\"ortho_size\":"+
                camera.orthographicSize.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+
                ",\"grazing_light\":"+(grazing?"true":"false")+"}");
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
                Assert.Greater(colors.Count,12,"Protected closeup did not show a visible surface.");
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
    }
}
