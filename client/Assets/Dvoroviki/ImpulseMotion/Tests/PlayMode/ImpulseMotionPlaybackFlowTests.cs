#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMotion.Tests.PlayMode
{
    public sealed class ImpulseMotionPlaybackFlowTests
    {
        private const string Primary=@"X:\Workspace\Source\Дворовики\art\impulse_animation_v001\data_motion001_source\native\attempt02\motion120.dvm";
        private const string PrimarySha=
            "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";
        private static readonly int[] Ordinals={0,36,79,119};
        private static readonly string[] Names={"Sequence1","Sequence37","Sequence80","Sequence120"};

        [UnityTest]
        public IEnumerator AllOneHundredTwentyFramesStepOnceAndFourPngsShowOwnedGeometry()
        {
            string source=ExactEnv("DV_IMPULSE_MOTION_PRIMARY",Primary);
            Assert.AreEqual(PrimarySha,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            string output=ExactOutput();
            using var host=new ImpulseMotionPreviewHost();
            var clock=Stopwatch.StartNew();
            Assert.IsTrue(host.TryAttach(source,new ImpulseMotionExpectedPin(PrimarySha),
                out ImpulseMotionError error),error.ToString());
            clock.Stop();
            double firstAttachMs=clock.Elapsed.TotalMilliseconds;
            Assert.AreEqual(0,host.CurrentOrdinal);
            Assert.IsNotNull(host.CurrentMesh);
            Bounds union=host.CurrentMesh!.bounds;
            var visited=new bool[120]; visited[0]=true;
            var updateMs=new double[119];
            long managedPeak=GC.GetTotalMemory(false);
            long allocatedPeak=Profiler.GetTotalAllocatedMemoryLong();
            var stepped=Stopwatch.StartNew();
            for (int ordinal=1;ordinal<120;ordinal++)
            {
                var step=Stopwatch.StartNew();
                Assert.IsTrue(host.TrySetTime((ordinal+.25d)/30d,out error),
                    "frame="+(ordinal+1)+"/"+error);
                step.Stop(); updateMs[ordinal-1]=step.Elapsed.TotalMilliseconds;
                Assert.AreEqual(ordinal,host.CurrentOrdinal);
                Mesh mesh=host.CurrentMesh!;
                Assert.AreEqual(354188,mesh.vertexCount);
                Assert.Greater(mesh.triangles.Length,0);
                Assert.AreEqual(0,mesh.triangles.Length%3);
                union.Encapsulate(mesh.bounds.min); union.Encapsulate(mesh.bounds.max);
                visited[ordinal]=true;
                managedPeak=Math.Max(managedPeak,GC.GetTotalMemory(false));
                allocatedPeak=Math.Max(allocatedPeak,Profiler.GetTotalAllocatedMemoryLong());
                yield return null; // Only owned previous Mesh is released by Unity each frame.
            }
            stepped.Stop();
            Assert.IsTrue(visited.All(x=>x));
            Assert.IsTrue(host.IsAtLastFrame);
            Assert.IsTrue(host.TryAdvance(4d,out error),error.ToString());
            Assert.AreEqual(119,host.CurrentOrdinal); // Never invent 120→1.
            double maxMs=updateMs.Max();
            int overBudget=updateMs.Count(x=>x>33.333333d);

            GameObject? head=null,cameraObject=null,lightObject=null;
            Material? material=null;RenderTexture? target=null;Texture2D? pixels=null;
            RenderTexture? previousTarget=RenderTexture.active;
            var captures=new List<CaptureLabel>();
            try
            {
                int layer=FreeLayer();
                head=new GameObject("DV owned motion geometry") {layer=layer};
                MeshFilter filter=head.AddComponent<MeshFilter>();
                MeshRenderer renderer=head.AddComponent<MeshRenderer>();
                Shader shader=Shader.Find("Universal Render Pipeline/Lit");
                Assert.IsNotNull(shader);
                material=new Material(shader) {color=new Color(.72f,.74f,.77f)};
                renderer.sharedMaterial=material;
                cameraObject=new GameObject("DV owned motion camera");
                Camera camera=cameraObject.AddComponent<Camera>();
                camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(.16f,.18f,.21f);
                camera.cullingMask=1<<layer;camera.orthographic=true;
                camera.allowHDR=false;camera.allowMSAA=false;
                lightObject=new GameObject("DV owned motion light") {layer=layer};
                Light light=lightObject.AddComponent<Light>();
                light.type=LightType.Directional;light.intensity=1.15f;
                light.color=Color.white;light.cullingMask=1<<layer;
                float extent=Mathf.Max(union.extents.x,union.extents.y,union.extents.z);
                Assert.Greater(extent,0f);
                camera.orthographicSize=Mathf.Max(union.extents.x,union.extents.y)*1.3f;
                camera.nearClipPlane=.01f;camera.farClipPlane=extent*10f+10f;
                cameraObject.transform.position=union.center+new Vector3(0f,0f,extent*3f+2f);
                cameraObject.transform.LookAt(union.center,Vector3.up);
                Vector3 keyTravel=(Vector3.back+Vector3.down*.45f+
                    cameraObject.transform.right*.2f).normalized;
                lightObject.transform.rotation=Quaternion.LookRotation(keyTravel,Vector3.up);
                RenderPipelineAsset? pipeline=GraphicsSettings.currentRenderPipeline;
                Assert.IsNotNull(pipeline,"Pinned URP pipeline required before Camera.Render.");
                string pipelineName=pipeline!.GetType().FullName ?? string.Empty;
                Assert.That(pipelineName,Does.Contain("UniversalRenderPipelineAsset"));
                target=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());camera.targetTexture=target;
                pixels=new Texture2D(512,512,TextureFormat.RGB24,false);
                Directory.CreateDirectory(output);

                renderer.enabled=false;
                yield return null;
                camera.Render();RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,512,512),0,0,false);
                pixels.Apply(false,false);
                Color32[] control=pixels.GetPixels32();
                Assert.AreEqual(512*512,control.Length);
                Assert.Greater(control[0].r+control[0].g+control[0].b,12);
                renderer.enabled=true;
                for (int i=0;i<Ordinals.Length;i++)
                {
                    int ordinal=Ordinals[i];
                    Assert.IsTrue(host.TrySetTime((ordinal+.25d)/30d,out error),
                        Names[i]+"/"+error);
                    Assert.AreEqual(ordinal,host.CurrentOrdinal);
                    filter.sharedMesh=host.CurrentMesh;
                    yield return null;
                    camera.Render();RenderTexture.active=target;
                    pixels.ReadPixels(new Rect(0,0,512,512),0,0,false);
                    pixels.Apply(false,false);
                    PixelMetrics metrics=Measure(control,pixels.GetPixels32());
                    Assert.That(metrics.foreground,Is.InRange(512*512/50,512*512*85/100),
                        Names[i]+"/foreground_vs_empty_control");
                    Assert.Greater(metrics.colors,8,Names[i]+"/blank_or_solid");
                    Assert.Less(metrics.pink,32,Names[i]+"/error_shader");
                    Assert.That(metrics.minX,Is.GreaterThanOrEqualTo(8),Names[i]+"/left_clip");
                    Assert.That(metrics.minY,Is.GreaterThanOrEqualTo(8),Names[i]+"/bottom_clip");
                    Assert.That(metrics.maxX,Is.LessThanOrEqualTo(503),Names[i]+"/right_clip");
                    Assert.That(metrics.maxY,Is.LessThanOrEqualTo(503),Names[i]+"/top_clip");
                    byte[] png=pixels.EncodeToPNG();
                    Assert.Greater(png.Length,1024);
                    string name=Names[i]+".png";
                    using (var file=new FileStream(Path.Combine(output,name),
                        FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {file.Write(png,0,png.Length);file.Flush(true);}
                    captures.Add(new CaptureLabel {name=name,frame=ordinal+1,
                        sha256=Hash(png),bytes=png.Length,foreground=metrics.foreground,
                        colors=metrics.colors,pink=metrics.pink,minX=metrics.minX,
                        minY=metrics.minY,maxX=metrics.maxX,maxY=metrics.maxY});
                    Save(output,new PlayEvidence {state="PARTIAL",captures=captures.ToArray(),
                        pipeline=pipelineName,controlR=control[0].r,
                        controlG=control[0].g,controlB=control[0].b,
                        firstAttachMs=firstAttachMs,steppedTotalMs=stepped.Elapsed.TotalMilliseconds,
                        updateMedianMs=Percentile(updateMs,.5),updateP95Ms=Percentile(updateMs,.95),
                        updateMaxMs=maxMs,overBudgetCount=overBudget,
                        updateRawMs=(double[])updateMs.Clone(),
                        updateOrdinals=Enumerable.Range(1,119).ToArray(),
                        timingMethod="Stopwatch.Elapsed.TotalMilliseconds around TrySetTime; one Unity frame yielded per step",
                        memorySamplingMethod="GC.GetTotalMemory(false) and Profiler.GetTotalAllocatedMemoryLong after each stepped frame; sampled peaks, not allocation deltas",
                        budgetState=maxMs<=33.333333d ? "MET" : "NOT_MET",
                        managedPeak=managedPeak,allocatedPeak=allocatedPeak });
                }
                Assert.AreEqual(4,captures.Count);
                Assert.IsTrue(host.TrySetTime(4d,out error),error.ToString());
                Assert.IsTrue(host.IsAtLastFrame);
                Save(output,new PlayEvidence {state="PASS_STEPPED_120_FOUR_GEOMETRY_PNGS",
                    captures=captures.ToArray(),pipeline=pipelineName,
                    controlR=control[0].r,controlG=control[0].g,controlB=control[0].b,
                    firstAttachMs=firstAttachMs,steppedTotalMs=stepped.Elapsed.TotalMilliseconds,
                    updateMedianMs=Percentile(updateMs,.5),updateP95Ms=Percentile(updateMs,.95),
                    updateMaxMs=maxMs,overBudgetCount=overBudget,
                    updateRawMs=(double[])updateMs.Clone(),
                    updateOrdinals=Enumerable.Range(1,119).ToArray(),
                    timingMethod="Stopwatch.Elapsed.TotalMilliseconds around TrySetTime; one Unity frame yielded per step",
                    memorySamplingMethod="GC.GetTotalMemory(false) and Profiler.GetTotalAllocatedMemoryLong after each stepped frame; sampled peaks, not allocation deltas",
                    budgetState=maxMs<=33.333333d ? "MET" : "NOT_MET",
                    managedPeak=managedPeak,allocatedPeak=allocatedPeak });
            }
            finally
            {
                RenderTexture.active=previousTarget;
                if (cameraObject!=null)
                {Camera? camera=cameraObject.GetComponent<Camera>();if(camera!=null)camera.targetTexture=null;}
                if(pixels!=null)UnityEngine.Object.DestroyImmediate(pixels);
                if(target!=null)UnityEngine.Object.DestroyImmediate(target);
                if(material!=null)UnityEngine.Object.DestroyImmediate(material);
                if(head!=null)UnityEngine.Object.DestroyImmediate(head);
                if(cameraObject!=null)UnityEngine.Object.DestroyImmediate(cameraObject);
                if(lightObject!=null)UnityEngine.Object.DestroyImmediate(lightObject);
                host.Dispose();
            }
            yield return null; // Complete own delayed Mesh destruction.
        }

        private static PixelMetrics Measure(Color32[] control,Color32[] image)
        {
            Assert.AreEqual(512*512,control.Length);
            Assert.AreEqual(control.Length,image.Length);
            var metric=new PixelMetrics {minX=512,minY=512,maxX=-1,maxY=-1};
            var distinct=new HashSet<int>();
            for (int i=0;i<image.Length;i++)
            {
                Color32 a=image[i],b=control[i];
                int difference=Math.Max(Math.Abs(a.r-b.r),
                    Math.Max(Math.Abs(a.g-b.g),Math.Abs(a.b-b.b)));
                if(difference<10)continue;
                metric.foreground++;
                int x=i%512,y=i/512;
                metric.minX=Math.Min(metric.minX,x);metric.minY=Math.Min(metric.minY,y);
                metric.maxX=Math.Max(metric.maxX,x);metric.maxY=Math.Max(metric.maxY,y);
                distinct.Add(a.r*65536+a.g*256+a.b);
                if(a.r>180 && a.b>180 && a.g<120)metric.pink++;
            }
            metric.colors=distinct.Count;return metric;
        }
        private static int FreeLayer()
        {
            var used=new HashSet<int>(UnityEngine.Object.FindObjectsByType<Renderer>(
                FindObjectsSortMode.None).Select(x=>x.gameObject.layer));
            for (int layer=30;layer>=8;layer--)if(!used.Contains(layer))return layer;
            throw new InvalidOperationException("No free owned preview layer.");
        }
        private static string ExactEnv(string name,string expected)
        {
            string? value=Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value),Path.GetFullPath(expected),
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact pinned primary path required: "+name);
            return Path.GetFullPath(value);
        }
        private static string ExactOutput()
        {
            string? value=Environment.GetEnvironmentVariable("DV_IMPULSE_MOTION_OUTPUT_ROOT");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string expected=Path.Combine(repo,"builds","DV-IMPULSE-MOTION001-PERF001-RUNTIME01",
                "png","attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value),expected,
                    StringComparison.OrdinalIgnoreCase) || Directory.Exists(expected))
                throw new IOException("Fresh owned PNG output required.");
            return expected;
        }
        private static void Save(string output,PlayEvidence evidence) =>
            File.WriteAllText(Path.Combine(output,"play-evidence.json"),
                JsonUtility.ToJson(evidence,true));
        private static string Hash(byte[] value)
        {using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","").ToLowerInvariant();}
        private static double Percentile(double[] input,double q)
        {
            double[] values=(double[])input.Clone();Array.Sort(values);
            return values[Math.Min(values.Length-1,Math.Max(0,(int)Math.Ceiling(values.Length*q)-1))];
        }
        private sealed class PixelMetrics
        {public int foreground,colors,pink,minX,minY,maxX,maxY;}
        [Serializable] private sealed class CaptureLabel
        {public string name=string.Empty,sha256=string.Empty;public int frame,bytes,foreground,colors,pink,minX,minY,maxX,maxY;}
        [Serializable] private sealed class PlayEvidence
        {
            public string state=string.Empty,pipeline=string.Empty,budgetState=string.Empty;
            public CaptureLabel[] captures=Array.Empty<CaptureLabel>();
            public int controlR,controlG,controlB,overBudgetCount;
            public double firstAttachMs,steppedTotalMs,updateMedianMs,updateP95Ms,updateMaxMs;
            public double[] updateRawMs=Array.Empty<double>();
            public int[] updateOrdinals=Array.Empty<int>();
            public string timingMethod=string.Empty,memorySamplingMethod=string.Empty;
            public long managedPeak,allocatedPeak;
        }
    }
}
