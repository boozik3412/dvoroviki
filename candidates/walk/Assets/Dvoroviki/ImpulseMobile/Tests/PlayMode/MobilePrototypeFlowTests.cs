#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.ImpulseMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobilePrototypeFlowTests
    {
        private const string ManifestPin = "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string ReferencePin = "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";

        [UnityTest]
        public IEnumerator OriginalAllMeshCandidateRendersMeasuresAndCompares120Frames()
        {
            string packageRoot=RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string referencePath=RequiredAbsolute("DV_IMPULSE_MOTION_PRIMARY");
            string output=OwnedOutput();
            Assert.AreEqual(ManifestPin,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.AreEqual(ReferencePin,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            Assert.IsFalse(Directory.Exists(output),"A fresh owned attempt path is required.");

            long managedBefore=GC.GetTotalMemory(false);
            long profilerBefore=Profiler.GetTotalAllocatedMemoryLong();
            long loadStart=Stopwatch.GetTimestamp();
            MobilePosePackage poses=MobilePoseLoader.LoadInterchange(packageRoot,ManifestPin);
            using MobileGeometryPackage geometry=MobileGeometryReader.Open(packageRoot,ManifestPin);
            Assert.IsTrue(geometry.HasNativeTrianglesForAllOriginalMeshes);
            Assert.AreEqual(25,geometry.MeshCount);
            var sources=new MobileMeshSource[25];
            int auxiliary=0;
            for(int mesh=0;mesh<sources.Length;mesh++)
            {
                sources[mesh]=MobileMeshSourceReader.Load(geometry,mesh);
                auxiliary+=sources[mesh].AuxiliaryEntries;
            }
            Assert.AreEqual("Impulse_Base",sources[0].Descriptor.Name);
            Assert.AreEqual(55325,auxiliary);
            long loaded=Stopwatch.GetTimestamp();
            long managedLoaded=GC.GetTotalMemory(false);
            long profilerLoaded=Profiler.GetTotalAllocatedMemoryLong();

            var root=new GameObject("MOBILE001OriginalGeometryPrototype");
            var cameraObject=new GameObject("MOBILE001OwnedCamera",typeof(Camera));
            var lightObject=new GameObject("MOBILE001OwnedLight",typeof(Light));
            RenderTexture? target=null;
            Material? material=null;
            MobileCpuPrototype? prototype=null;
            try
            {
                Shader? shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Unlit/Color");
                Assert.IsNotNull(shader,"A pinned Unity renderer shader is required.");
                material=new Material(shader!);
                Color color=new Color(0.68f,0.79f,0.94f,1f);
                if(material.HasProperty("_BaseColor")) material.SetColor("_BaseColor",color);
                else material.color=color;
                prototype=new MobileCpuPrototype(poses,sources,root.transform,material);
                long built=Stopwatch.GetTimestamp();
                long managedBuilt=GC.GetTotalMemory(false);
                long profilerBuilt=Profiler.GetTotalAllocatedMemoryLong();
                MeshRenderer[] renderers=root.GetComponentsInChildren<MeshRenderer>();
                Assert.AreEqual(25,renderers.Length);
                Bounds bounds=renderers[0].bounds;
                foreach(MeshRenderer renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                Assert.Greater(bounds.size.magnitude,0.01f);

                Camera camera=cameraObject.GetComponent<Camera>();
                camera.enabled=false;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(0.025f,0.035f,0.055f);
                camera.orthographic=true;
                camera.orthographicSize=Mathf.Max(bounds.extents.y,
                    bounds.extents.x)*1.4f;
                camera.nearClipPlane=0.01f;
                camera.farClipPlane=10000f;
                float distance=Mathf.Max(3f,bounds.size.magnitude*1.5f);
                camera.transform.position=bounds.center+new Vector3(0f,0f,distance);
                camera.transform.LookAt(bounds.center);
                target=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());
                camera.targetTexture=target;
                Light light=lightObject.GetComponent<Light>();
                light.type=LightType.Directional;
                light.intensity=1.4f;
                light.transform.rotation=Quaternion.Euler(38f,-25f,0f);

                var skin=new double[120];
                var upload=new double[120];
                var whole=new double[120];
                var managedHeap=new long[120];
                var profilerAllocated=new long[120];
                var genZero=new int[120];
                for(int ordinal=0;ordinal<120;ordinal++)
                {
                    long start=Stopwatch.GetTimestamp();
                    MobileCpuFrameTiming timing=prototype.ApplyFrame(ordinal);
                    camera.Render();
                    long end=Stopwatch.GetTimestamp();
                    skin[ordinal]=timing.SkinMilliseconds;
                    upload[ordinal]=timing.UploadMilliseconds;
                    whole[ordinal]=(end-start)*1000d/Stopwatch.Frequency;
                    managedHeap[ordinal]=GC.GetTotalMemory(false);
                    profilerAllocated[ordinal]=Profiler.GetTotalAllocatedMemoryLong();
                    genZero[ordinal]=GC.CollectionCount(0);
                    if(ordinal%16==15) yield return null;
                }
                double gpuSample=-1d;
                try
                {
                    FrameTimingManager.CaptureFrameTimings();
                    var frameTimings=new FrameTiming[1];
                    uint samples=FrameTimingManager.GetLatestTimings(1,frameTimings);
                    if(samples>0 && frameTimings[0].gpuFrameTime>0d)
                        gpuSample=frameTimings[0].gpuFrameTime;
                }
                catch(Exception) { gpuSample=-1d; }
                Directory.CreateDirectory(output);
                foreach(int ordinal in new[]{0,36,79,119})
                {
                    prototype.ApplyFrame(ordinal);
                    Capture(camera,target,Path.Combine(output,
                        "original-frame-"+(ordinal+1).ToString("D3")+".png"));
                }
                camera.transform.position=bounds.center+new Vector3(distance,0f,0f);
                camera.transform.LookAt(bounds.center);
                prototype.ApplyFrame(36);
                Capture(camera,target,Path.Combine(output,"original-side-frame-037.png"));

                WriteTextNew(Path.Combine(output,"metrics.json"),MetricsJson(
                    loadStart,loaded,built,skin,upload,whole,managedHeap,
                    profilerAllocated,genZero,gpuSample,managedBefore,managedLoaded,
                    managedBuilt,profilerBefore,profilerLoaded,profilerBuilt));
                ReferenceComparison(prototype,poses,geometry,referencePath,output);
                Assert.Greater(Percentile(whole,0.5),0d);
            }
            finally
            {
                if(prototype!=null)prototype.Dispose();
                if(target!=null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture=null;
                    target.Release();
                    UnityEngine.Object.Destroy(target);
                }
                if(material!=null)UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(lightObject);
                UnityEngine.Object.Destroy(root);
            }
            yield return null;
        }

        private static void ReferenceComparison(MobileCpuPrototype prototype,
            MobilePosePackage poses,MobileGeometryPackage geometry,
            string referencePath,string output)
        {
            Assert.IsTrue(ImpulseMotionReader.TryOpen(referencePath,
                new ImpulseMotionExpectedPin(ReferencePin),
                out ImpulseMotionReader? reference,out ImpulseMotionError openError),
                "Pinned reference open failed: "+openError);
            using(reference!)
            {
                int[] cornerVertices=reference!.CornerVertexIndices;
                byte[] mask=poses.CopyProtectedMask();
                Matrix4x4 nativeToUnity=poses.CoordinateBasis;
                Matrix4x4 normalToUnity=nativeToUnity.inverse.transpose;
                byte[] staticTriangles=geometry.CopyBuffer("Impulse_Base/triangles_frame1");
                var positions=new Vector3[86374];
                var normals=new Vector3[354188];
                var maxProtectedPosition=new double[120];
                var meanProtectedPosition=new double[120];
                var maxProtectedNormalDegrees=new double[120];
                var headPosition=new double[120];
                var leftHandPosition=new double[120];
                var rightHandPosition=new double[120];
                var headNormal=new double[120];
                var leftHandNormal=new double[120];
                var rightHandNormal=new double[120];
                var triangleEqual=new bool[120];
                int protectedVertices=mask.Count(bits=>bits!=0);
                int protectedCorners=cornerVertices.Count(vertex=>mask[vertex]!=0);
                Assert.Greater(protectedVertices,0);
                Assert.Greater(protectedCorners,0);
                for(int ordinal=0;ordinal<120;ordinal++)
                {
                    ImpulseMotionFrame? decoded;
                    ImpulseMotionError readError;
                    bool accepted=ordinal==0
                        ? reference.TrySeek(0,out decoded,out readError)
                        : reference.TryAdvanceOne(out decoded,out readError);
                    Assert.IsTrue(accepted,"Reference frame "+ordinal+" failed: "+readError);
                    ImpulseMotionFrame frame=decoded!;
                    prototype.ApplyFrame(ordinal);
                    prototype.CopySourcePositions(0,positions);
                    prototype.CopyCornerNormals(0,normals);
                    byte[] referencePositions=frame.PositionsFloat32x3;
                    byte[] referenceNormals=frame.CornerNormalsFloat32x3;
                    byte[] referenceTriangles=frame.TriangleCornersUInt32;
                    Assert.AreEqual(positions.Length*12,referencePositions.Length);
                    Assert.AreEqual(normals.Length*12,referenceNormals.Length);
                    Assert.AreEqual(staticTriangles.Length,referenceTriangles.Length);
                    triangleEqual[ordinal]=staticTriangles.SequenceEqual(referenceTriangles);
                    double positionSum=0d;
                    for(int vertex=0;vertex<positions.Length;vertex++)
                    {
                        if(mask[vertex]==0)continue;
                        int offset=vertex*12;
                        var nativePosition=new Vector3(BitConverter.ToSingle(referencePositions,offset),
                            BitConverter.ToSingle(referencePositions,offset+4),
                            BitConverter.ToSingle(referencePositions,offset+8));
                        Vector3 expected=nativeToUnity.MultiplyPoint3x4(nativePosition);
                        double distance=Vector3.Distance(positions[vertex],expected);
                        if(distance>maxProtectedPosition[ordinal])maxProtectedPosition[ordinal]=distance;
                        byte bits=mask[vertex];
                        if((bits&1)!=0 && distance>headPosition[ordinal])headPosition[ordinal]=distance;
                        if((bits&2)!=0 && distance>leftHandPosition[ordinal])leftHandPosition[ordinal]=distance;
                        if((bits&4)!=0 && distance>rightHandPosition[ordinal])rightHandPosition[ordinal]=distance;
                        positionSum+=distance;
                    }
                    meanProtectedPosition[ordinal]=positionSum/protectedVertices;
                    for(int corner=0;corner<normals.Length;corner++)
                    {
                        if(mask[cornerVertices[corner]]==0)continue;
                        int offset=corner*12;
                        var nativeNormal=new Vector3(BitConverter.ToSingle(referenceNormals,offset),
                            BitConverter.ToSingle(referenceNormals,offset+4),
                            BitConverter.ToSingle(referenceNormals,offset+8));
                        Vector3 expected=normalToUnity.MultiplyVector(nativeNormal).normalized;
                        double angle=Vector3.Angle(normals[corner],expected);
                        if(angle>maxProtectedNormalDegrees[ordinal])
                            maxProtectedNormalDegrees[ordinal]=angle;
                        byte bits=mask[cornerVertices[corner]];
                        if((bits&1)!=0 && angle>headNormal[ordinal])headNormal[ordinal]=angle;
                        if((bits&2)!=0 && angle>leftHandNormal[ordinal])leftHandNormal[ordinal]=angle;
                        if((bits&4)!=0 && angle>rightHandNormal[ordinal])rightHandNormal[ordinal]=angle;
                    }
                }
                WriteTextNew(Path.Combine(output,"reference-comparison.json"),
                    ComparisonJson(maxProtectedPosition,meanProtectedPosition,
                        maxProtectedNormalDegrees,headPosition,leftHandPosition,
                        rightHandPosition,headNormal,leftHandNormal,rightHandNormal,
                        triangleEqual,protectedVertices,protectedCorners));
            }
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
                Assert.Greater(colors.Count,12,"The technical renderer capture is not visible.");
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

        private static string MetricsJson(long loadStart,long loaded,long built,
            double[] skin,double[] upload,double[] whole,long[] heap,long[] native,
            int[] genZero,double gpuSample,long managedBefore,long managedLoaded,
            long managedBuilt,long profilerBefore,long profilerLoaded,long profilerBuilt)
        {
            double factor=1000d/Stopwatch.Frequency;
            return "{\"state\":\"MEASURED_EDITOR_STEPPED_RENDERER_NOT_DEVICE_FPS\","+
                "\"frames\":120,\"meshes\":25,\"source_vertices\":95796,"+
                "\"expanded_corners\":401261,\"triangles_frame1\":140681,"+
                "\"committed_package_bytes\":27813536,"+
                "\"startup_input_ms\":"+Number((loaded-loadStart)*factor)+
                ",\"startup_mesh_ms\":"+Number((built-loaded)*factor)+
                ",\"managed_heap_before_bytes\":"+managedBefore+
                ",\"managed_heap_after_load_bytes\":"+managedLoaded+
                ",\"managed_heap_after_mesh_bytes\":"+managedBuilt+
                ",\"profiler_allocated_before_bytes\":"+profilerBefore+
                ",\"profiler_allocated_after_load_bytes\":"+profilerLoaded+
                ",\"profiler_allocated_after_mesh_bytes\":"+profilerBuilt+
                ",\"cpu_skin_median_ms\":"+Number(Percentile(skin,0.5))+
                ",\"cpu_skin_p95_ms\":"+Number(Percentile(skin,0.95))+
                ",\"upload_median_ms\":"+Number(Percentile(upload,0.5))+
                ",\"upload_p95_ms\":"+Number(Percentile(upload,0.95))+
                ",\"cpu_render_call_median_ms\":"+Number(Percentile(whole,0.5))+
                ",\"cpu_render_call_p95_ms\":"+Number(Percentile(whole,0.95))+
                ",\"prior_host_update_median_ms\":202.3615,"+
                "\"prior_scenario_directly_comparable\":false,"+
                "\"gpu_frame_time_ms\":"+
                    (gpuSample>0d ? Number(gpuSample) : "\"NOT_AVAILABLE_IN_BATCH_CAPTURE\"")+","+
                "\"skin_series_ms\":["+Numbers(skin)+"],"+
                "\"upload_series_ms\":["+Numbers(upload)+"],"+
                "\"cpu_render_call_series_ms\":["+Numbers(whole)+"],"+
                "\"managed_heap_samples_bytes\":["+string.Join(",",heap)+"],"+
                "\"profiler_allocated_samples_bytes\":["+string.Join(",",native)+"],"+
                "\"gen0_collection_samples\":["+string.Join(",",genZero)+"]}";
        }

        private static string ComparisonJson(double[] maxPosition,double[] meanPosition,
            double[] maxNormal,double[] headPosition,double[] leftHandPosition,
            double[] rightHandPosition,double[] headNormal,double[] leftHandNormal,
            double[] rightHandNormal,bool[] triangleEqual,int protectedVertices,
            int protectedCorners) =>
            "{\"state\":\"MEASURED_LBS_VS_FROZEN_DQ_REFERENCE\","+
            "\"frames\":120,\"protected_vertices\":"+protectedVertices+
            ",\"protected_corners\":"+protectedCorners+
            ",\"max_position_error\":"+Number(maxPosition.Max())+
            ",\"max_normal_angle_degrees\":"+Number(maxNormal.Max())+
            ",\"triangle_equal_frames\":"+triangleEqual.Count(value=>value)+
            ",\"max_position_by_frame\":["+Numbers(maxPosition)+"],"+
            "\"mean_position_by_frame\":["+Numbers(meanPosition)+"],"+
            "\"max_normal_angle_by_frame\":["+Numbers(maxNormal)+"],"+
            "\"head_position_max_by_frame\":["+Numbers(headPosition)+"],"+
            "\"left_hand_position_max_by_frame\":["+Numbers(leftHandPosition)+"],"+
            "\"right_hand_position_max_by_frame\":["+Numbers(rightHandPosition)+"],"+
            "\"head_normal_angle_max_by_frame\":["+Numbers(headNormal)+"],"+
            "\"left_hand_normal_angle_max_by_frame\":["+Numbers(leftHandNormal)+"],"+
            "\"right_hand_normal_angle_max_by_frame\":["+Numbers(rightHandNormal)+"],"+
            "\"triangle_equal_by_frame\":["+
                string.Join(",",triangleEqual.Select(value=>value?"true":"false"))+"]}";

        private static double Percentile(double[] values,double quantile)
        {
            double[] sorted=(double[])values.Clone();
            Array.Sort(sorted);
            int index=(int)Math.Ceiling((sorted.Length-1)*quantile);
            return sorted[index];
        }

        private static string Numbers(double[] values) =>
            string.Join(",",values.Select(Number));
        private static string Number(double value)
        {
            if(double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidDataException("A finite metric is required.");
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
                throw new IOException("An exact absolute input is required: "+name);
            return Path.GetFullPath(value);
        }

        private static string OwnedOutput()
        {
            string output=RequiredAbsolute("DV_IMPULSE_MOBILE_OUTPUT_ROOT");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string parent=Path.Combine(repo,"builds","DV-IMPULSE-MOBILE001-UNITY","runtime");
            if(!output.StartsWith(parent+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Output escaped the MOBILE001 owned runtime root.");
            return output;
        }
    }
}
