#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobileSkinnedFlowTests
    {
        private const string ManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private static readonly int[] DiagnosticOrdinals = {0,36,37,38,40,79,119};

        [UnityTest]
        public IEnumerator StandardSkinnedRendererMatchesCpuSceneAndMeasures120Frames()
        {
            string root=RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string output=OwnedOutput();
            Assert.AreEqual(ManifestPin,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.IsFalse(Directory.Exists(output));
            long managedBefore=GC.GetTotalMemory(false);
            long profilerBefore=Profiler.GetTotalAllocatedMemoryLong();
            long inputStart=Stopwatch.GetTimestamp();
            MobilePosePackage poses=MobilePoseLoader.LoadInterchange(root,ManifestPin);
            using MobileGeometryPackage geometry=MobileGeometryReader.Open(root,ManifestPin);
            Assert.IsTrue(geometry.HasNativeTrianglesForAllOriginalMeshes);
            var sources=new MobileMeshSource[25];
            for(int index=0;index<sources.Length;index++)
                sources[index]=MobileMeshSourceReader.Load(geometry,index);
            long inputEnd=Stopwatch.GetTimestamp();
            long managedAfterInput=GC.GetTotalMemory(false);
            long profilerAfterInput=Profiler.GetTotalAllocatedMemoryLong();

            var cpuRoot=new GameObject("MOBILE001MatchedCpu");
            var gpuRoot=new GameObject("MOBILE001MatchedSkinned");
            var cameraObject=new GameObject("MOBILE001MatchedCamera",typeof(Camera));
            var lightObject=new GameObject("MOBILE001MatchedLight",typeof(Light));
            Material? material=null;
            RenderTexture? texture=null;
            MobileCpuPrototype? cpu=null;
            MobileSkinnedPrototype? skinned=null;
            try
            {
                Shader? shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Unlit/Color");
                Assert.IsNotNull(shader);
                material=new Material(shader!);
                Color color=new Color(0.68f,0.79f,0.94f,1f);
                if(material.HasProperty("_BaseColor")) material.SetColor("_BaseColor",color);
                else material.color=color;
                long cpuBuildStart=Stopwatch.GetTimestamp();
                cpu=new MobileCpuPrototype(poses,sources,cpuRoot.transform,material);
                long cpuBuildEnd=Stopwatch.GetTimestamp();
                long managedAfterCpu=GC.GetTotalMemory(false);
                long profilerAfterCpu=Profiler.GetTotalAllocatedMemoryLong();
                skinned=new MobileSkinnedPrototype(poses,sources,gpuRoot.transform,material);
                long gpuBuildEnd=Stopwatch.GetTimestamp();
                long managedAfterSkinned=GC.GetTotalMemory(false);
                long profilerAfterSkinned=Profiler.GetTotalAllocatedMemoryLong();
                Assert.AreEqual(25,cpu.MeshCount);
                Assert.AreEqual(25,skinned.MeshCount);
                gpuRoot.SetActive(false);

                MeshRenderer[] cpuRenderers=cpuRoot.GetComponentsInChildren<MeshRenderer>();
                Assert.AreEqual(25,cpuRenderers.Length);
                Bounds bounds=cpuRenderers[0].bounds;
                foreach(MeshRenderer renderer in cpuRenderers.Skip(1))bounds.Encapsulate(renderer.bounds);
                float distance=Mathf.Max(3f,bounds.size.magnitude*1.5f);
                Camera camera=cameraObject.GetComponent<Camera>();
                camera.enabled=false;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(0.025f,0.035f,0.055f);
                camera.orthographic=true;
                camera.orthographicSize=Mathf.Max(bounds.extents.y,bounds.extents.x)*1.4f;
                camera.nearClipPlane=0.01f;
                camera.farClipPlane=10000f;
                camera.transform.position=bounds.center+new Vector3(0f,0f,distance);
                camera.transform.LookAt(bounds.center);
                texture=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);
                Assert.IsTrue(texture.Create());
                camera.targetTexture=texture;
                Light light=lightObject.GetComponent<Light>();
                light.type=LightType.Directional;
                light.intensity=1.4f;
                light.transform.rotation=Quaternion.Euler(38f,-25f,0f);

                var cpuSkin=new double[120];
                var cpuUpload=new double[120];
                var cpuWhole=new double[120];
                var gpuPose=new double[120];
                var gpuTransform=new double[120];
                var gpuWhole=new double[120];
                var cpuHeap=new long[120];
                var gpuHeap=new long[120];
                var cpuProfiler=new long[120];
                var gpuProfiler=new long[120];
                var cpuGenZero=new int[120];
                var gpuGenZero=new int[120];
                for(int ordinal=0;ordinal<120;ordinal++)
                {
                    long start=Stopwatch.GetTimestamp();
                    MobileCpuFrameTiming timing=cpu.ApplyFrame(ordinal);
                    camera.Render();
                    long end=Stopwatch.GetTimestamp();
                    cpuSkin[ordinal]=timing.SkinMilliseconds;
                    cpuUpload[ordinal]=timing.UploadMilliseconds;
                    cpuWhole[ordinal]=(end-start)*1000d/Stopwatch.Frequency;
                    cpuHeap[ordinal]=GC.GetTotalMemory(false);
                    cpuProfiler[ordinal]=Profiler.GetTotalAllocatedMemoryLong();
                    cpuGenZero[ordinal]=GC.CollectionCount(0);
                    if(ordinal%16==15)yield return null;
                }
                double cpuGpuSample=TryGpuFrameSample();
                cpuRoot.SetActive(false);
                gpuRoot.SetActive(true);
                for(int ordinal=0;ordinal<120;ordinal++)
                {
                    long start=Stopwatch.GetTimestamp();
                    MobileSkinnedFrameTiming timing=skinned.ApplyFrame(ordinal);
                    camera.Render();
                    long end=Stopwatch.GetTimestamp();
                    gpuPose[ordinal]=timing.PoseMilliseconds;
                    gpuTransform[ordinal]=timing.TransformMilliseconds;
                    gpuWhole[ordinal]=(end-start)*1000d/Stopwatch.Frequency;
                    gpuHeap[ordinal]=GC.GetTotalMemory(false);
                    gpuProfiler[ordinal]=Profiler.GetTotalAllocatedMemoryLong();
                    gpuGenZero[ordinal]=GC.CollectionCount(0);
                    if(ordinal%16==15)yield return null;
                }
                double skinnedGpuSample=TryGpuFrameSample();
                Directory.CreateDirectory(output);
                WriteTextNew(Path.Combine(output,"matched-metrics.json"),MetricsJson(
                    inputStart,inputEnd,cpuBuildStart,cpuBuildEnd,gpuBuildEnd,
                    cpuSkin,cpuUpload,cpuWhole,gpuPose,gpuTransform,gpuWhole,
                    cpuHeap,gpuHeap,cpuProfiler,gpuProfiler,cpuGenZero,gpuGenZero,
                    managedBefore,managedAfterInput,managedAfterCpu,managedAfterSkinned,
                    profilerBefore,profilerAfterInput,profilerAfterCpu,profilerAfterSkinned,
                    cpuGpuSample,skinnedGpuSample));

                byte[] loopBytes=geometry.CopyBuffer("Impulse_Base/loop_vertices");
                var cpuPositions=new Vector3[86374];
                var cpuNormals=new Vector3[354188];
                var comparison=new List<string>();
                var baked=new Mesh();
                try
                {
                    foreach(int ordinal in DiagnosticOrdinals)
                    {
                        cpuRoot.SetActive(true);gpuRoot.SetActive(false);
                        cpu.ApplyFrame(ordinal);
                        Capture(camera,texture,Path.Combine(output,
                            "cpu-frame-"+(ordinal+1).ToString("D3")+".png"));
                        cpu.CopySourcePositions(0,cpuPositions);
                        cpu.CopyCornerNormals(0,cpuNormals);
                        cpuRoot.SetActive(false);gpuRoot.SetActive(true);
                        skinned.ApplyFrame(ordinal);
                        Capture(camera,texture,Path.Combine(output,
                            "skinned-frame-"+(ordinal+1).ToString("D3")+".png"));
                        baked.Clear();
                        skinned.Renderer(0).BakeMesh(baked);
                        Vector3[] bakedPositions=baked.vertices;
                        Vector3[] bakedNormals=baked.normals;
                        Assert.AreEqual(354188,bakedPositions.Length);
                        Assert.AreEqual(354188,bakedNormals.Length);
                        double maxDistance=0d;
                        double sumDistance=0d;
                        double maxAngle=0d;
                        for(int corner=0;corner<bakedPositions.Length;corner++)
                        {
                            int vertex=BitConverter.ToInt32(loopBytes,corner*4);
                            double distanceError=Vector3.Distance(cpuPositions[vertex],
                                bakedPositions[corner]);
                            double angle=Vector3.Angle(cpuNormals[corner],bakedNormals[corner]);
                            if(distanceError>maxDistance)maxDistance=distanceError;
                            if(angle>maxAngle)maxAngle=angle;
                            sumDistance+=distanceError;
                        }
                        comparison.Add("{\"frame\":"+(ordinal+1)+
                            ",\"max_position_error\":"+Number(maxDistance)+
                            ",\"mean_position_error\":"+
                                Number(sumDistance/bakedPositions.Length)+
                            ",\"max_normal_angle_degrees\":"+Number(maxAngle)+"}");
                    }
                    WriteTextNew(Path.Combine(output,"baked-comparison.json"),
                        "{\"state\":\"MATCHED_CPU_VS_STANDARD_SKINNED_BAKE\","+
                        "\"frames\":["+string.Join(",",comparison)+"]}");
                }
                finally {UnityEngine.Object.Destroy(baked);}

                camera.transform.position=bounds.center+new Vector3(distance,0f,0f);
                camera.transform.LookAt(bounds.center);
                cpuRoot.SetActive(true);gpuRoot.SetActive(false);
                cpu.ApplyFrame(36);
                Capture(camera,texture,Path.Combine(output,"cpu-side-037.png"));
                cpuRoot.SetActive(false);gpuRoot.SetActive(true);
                skinned.ApplyFrame(36);
                Capture(camera,texture,Path.Combine(output,"skinned-side-037.png"));
                Assert.Greater(Percentile(cpuWhole,0.5),0d);
                Assert.Greater(Percentile(gpuWhole,0.5),0d);
            }
            finally
            {
                skinned?.Dispose();
                cpu?.Dispose();
                if(texture!=null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture=null;
                    texture.Release();
                    UnityEngine.Object.Destroy(texture);
                }
                if(material!=null)UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(lightObject);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(cpuRoot);
                UnityEngine.Object.Destroy(gpuRoot);
            }
            yield return null;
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
                Assert.Greater(colors.Count,12);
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

        private static string MetricsJson(long inputStart,long inputEnd,
            long cpuBuildStart,long cpuBuildEnd,long gpuBuildEnd,
            double[] cpuSkin,double[] cpuUpload,double[] cpuWhole,
            double[] gpuPose,double[] gpuTransform,double[] gpuWhole,
            long[] cpuHeap,long[] gpuHeap,long[] cpuProfiler,long[] gpuProfiler,
            int[] cpuGenZero,int[] gpuGenZero,long managedBefore,long managedAfterInput,
            long managedAfterCpu,long managedAfterSkinned,long profilerBefore,
            long profilerAfterInput,long profilerAfterCpu,long profilerAfterSkinned,
            double cpuGpuSample,double skinnedGpuSample)
        {
            double factor=1000d/Stopwatch.Frequency;
            return "{\"state\":\"MATCHED_STEPPED_RENDERER_NOT_FPS_OR_GPU_FRAME_TIME\","+
                "\"frames\":120,\"meshes\":25,\"package_bytes\":27813536,"+
                "\"startup_input_ms\":"+Number((inputEnd-inputStart)*factor)+
                ",\"startup_cpu_mesh_ms\":"+Number((cpuBuildEnd-cpuBuildStart)*factor)+
                ",\"startup_skinned_mesh_ms\":"+Number((gpuBuildEnd-cpuBuildEnd)*factor)+
                ",\"managed_before_bytes\":"+managedBefore+
                ",\"managed_after_input_bytes\":"+managedAfterInput+
                ",\"managed_after_cpu_build_bytes\":"+managedAfterCpu+
                ",\"managed_after_skinned_build_bytes\":"+managedAfterSkinned+
                ",\"profiler_before_bytes\":"+profilerBefore+
                ",\"profiler_after_input_bytes\":"+profilerAfterInput+
                ",\"profiler_after_cpu_build_bytes\":"+profilerAfterCpu+
                ",\"profiler_after_skinned_build_bytes\":"+profilerAfterSkinned+
                ",\"cpu_skin_median_ms\":"+Number(Percentile(cpuSkin,0.5))+
                ",\"cpu_skin_p95_ms\":"+Number(Percentile(cpuSkin,0.95))+
                ",\"cpu_upload_median_ms\":"+Number(Percentile(cpuUpload,0.5))+
                ",\"cpu_upload_p95_ms\":"+Number(Percentile(cpuUpload,0.95))+
                ",\"cpu_whole_median_ms\":"+Number(Percentile(cpuWhole,0.5))+
                ",\"cpu_whole_p95_ms\":"+Number(Percentile(cpuWhole,0.95))+
                ",\"skinned_pose_median_ms\":"+Number(Percentile(gpuPose,0.5))+
                ",\"skinned_pose_p95_ms\":"+Number(Percentile(gpuPose,0.95))+
                ",\"skinned_transform_median_ms\":"+Number(Percentile(gpuTransform,0.5))+
                ",\"skinned_transform_p95_ms\":"+Number(Percentile(gpuTransform,0.95))+
                ",\"skinned_whole_median_ms\":"+Number(Percentile(gpuWhole,0.5))+
                ",\"skinned_whole_p95_ms\":"+Number(Percentile(gpuWhole,0.95))+
                ",\"cpu_gpu_frame_sample_ms\":"+GpuField(cpuGpuSample)+
                ",\"skinned_gpu_frame_sample_ms\":"+GpuField(skinnedGpuSample)+
                ",\"gpu_samples_are_not_full_series\":true,"+
                "\"cpu_skin_series_ms\":["+Numbers(cpuSkin)+"],"+
                "\"cpu_upload_series_ms\":["+Numbers(cpuUpload)+"],"+
                "\"cpu_whole_series_ms\":["+Numbers(cpuWhole)+"],"+
                "\"skinned_pose_series_ms\":["+Numbers(gpuPose)+"],"+
                "\"skinned_transform_series_ms\":["+Numbers(gpuTransform)+"],"+
                "\"skinned_whole_series_ms\":["+Numbers(gpuWhole)+"],"+
                "\"cpu_heap_samples_bytes\":["+string.Join(",",cpuHeap)+"],"+
                "\"skinned_heap_samples_bytes\":["+string.Join(",",gpuHeap)+"],"+
                "\"cpu_profiler_samples_bytes\":["+string.Join(",",cpuProfiler)+"],"+
                "\"skinned_profiler_samples_bytes\":["+string.Join(",",gpuProfiler)+"],"+
                "\"cpu_gen0_samples\":["+string.Join(",",cpuGenZero)+"],"+
                "\"skinned_gen0_samples\":["+string.Join(",",gpuGenZero)+"]}";
        }

        private static double Percentile(double[] values,double quantile)
        {
            double[] sorted=(double[])values.Clone();
            Array.Sort(sorted);
            return sorted[(int)Math.Ceiling((sorted.Length-1)*quantile)];
        }

        private static string Numbers(double[] values) => string.Join(",",values.Select(Number));
        private static string GpuField(double value) => value>0d
            ? Number(value) : "\"NOT_AVAILABLE_IN_BATCH_CAPTURE\"";
        private static double TryGpuFrameSample()
        {
            try
            {
                FrameTimingManager.CaptureFrameTimings();
                var timings=new FrameTiming[1];
                uint count=FrameTimingManager.GetLatestTimings(1,timings);
                return count>0 && timings[0].gpuFrameTime>0d ? timings[0].gpuFrameTime : -1d;
            }
            catch(Exception) {return -1d;}
        }
        private static string Number(double value)
        {
            if(double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidDataException("Finite metric required.");
            return value.ToString("R",CultureInfo.InvariantCulture);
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
