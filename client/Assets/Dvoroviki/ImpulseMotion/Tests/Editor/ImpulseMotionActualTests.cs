#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.Profiling;

namespace Dvoroviki.ImpulseMotion.Tests.Editor
{
    public sealed class ImpulseMotionActualTests
    {
        private const string ArtistRoot=@"X:\Workspace\Source\Дворовики";
        private const string Primary=ArtistRoot+
            @"\art\impulse_animation_v001\data_motion001_source\native\attempt02\motion120.dvm";
        private const string Journal=ArtistRoot+
            @"\reports\DV-ANIM001-DATA-MOTION001-SOURCE\native\attempt02\frames.jsonl";
        private const string PrimarySha=
            "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";
        private const string JournalSha=
            "6bb327683dce6e0b477062625e752e03d226d095ca9f21818f2c4f9c74a08a78";
        private const string HeadContractPath=
            "reports/DV-ANIM001/idle004_unity_export/normal_mapper01/fan_source01/proof01/head-capture-contract.json";
        private const string HeadContractSha=
            "68c68bcc14c5d15e24efd191c823f7d41d9c3a7edc622748ef6209fe98960f38";
        private static readonly string[] ControlNames={
            "raw_gzip","shuffle_gzip","xor_gzip","xor_shuffle_gzip" };
        private static readonly string[] ControlSha={
            "7a7fe02059957b875ac26490ebd38ebbdd2df6294b150dba0aab189a6d55a46f",
            "7df3cf146b70c27d7cd23303f24561a325d37278062a524af0e035b88a38f89b",
            "07e2fcb36b18afcb8c9365a7365b1a96bb0295ae8c8776bc0bd8e97a25314ce5",
            "092d4b8b916fbb90b5d7e8ac2b2735d14857d4a8960807a6d390747229212a5b" };
        private static readonly string[] ReferenceIds={
            "P0N-post","P0F-post","P1N-post","P1F-post","P2N-post","P2F-post" };
        private static readonly string[] TriangleSha={
            "4069956d1fea0056f97a7502246b3557638fa30010fd521fe919b695b052dcb3",
            "5ff1d874c40a5a5bdc76e237d4d0c86e5e4d0aa71958205a59341671e1a744ae",
            "206d24ed26a3ab3d825bc36d9f29333bd194e0e7b5d36a0974efa211bfabc9fd",
            "b940f5bc8a2ae2e566c51dea0a14f4cc4226985f1f303149049a46dad591cb00",
            "dd873c4a4b8a1b8b8c6ea7185a4189303f38a948b2ab0b8269eb685555016e9c",
            "5c87d9f150cb74f5479a7cf3b44cd60b06a8151fbdc22487a848f020061e537c" };

        [Test]
        public void FourFrozenControlsMatchSixIndependentNativePostStates()
        {
            string artist=ExactEnv("DV_IMPULSE_MOTION_REFERENCE_ROOT",ArtistRoot);
            string output=ExactOutput("actual-evidence");
            HeadContract head=Head(artist);
            var records=new List<ControlRecord>();
            for (int strategy=0;strategy<ControlNames.Length;strategy++)
            {
                string path=Path.Combine(artist,"art","impulse_animation_v001",
                    "data_motion001_source","measure01","post6_controls",
                    ControlNames[strategy]+".dvm");
                Assert.IsTrue(ImpulseMotionReader.TryOpen(path,
                    new ImpulseMotionExpectedPin(ControlSha[strategy]),
                    out ImpulseMotionReader? opened,out ImpulseMotionError error),error.ToString());
                using ImpulseMotionReader reader=opened!;
                Assert.AreEqual(ControlNames[strategy],reader.Strategy);
                Assert.AreEqual(6,reader.FrameCount);
                Assert.IsFalse(reader.ConsecutiveFrames,
                    "Measured controls must not be promoted to a timeline.");
                for (int ordinal=0;ordinal<6;ordinal++)
                {
                    ImpulseMotionFrame? first;
                    bool result=ordinal==0 ? reader.TrySeek(0,
                        out first,out error) :
                        reader.TryAdvanceOne(out first,out error);
                    Assert.IsTrue(result,ControlNames[strategy]+"/"+ordinal+"/"+error);
                    ImpulseMotionFrame frame=first!;
                    Assert.AreEqual(ReferenceIds[ordinal],frame.Label.Id);
                    HeadCapture capture=FindCapture(head,frame.Label.Id);
                    byte[] source=ReadPinned(artist,capture.binary_pin.path,
                        capture.binary_pin.bytes,capture.binary_pin.sha256);
                    CompareSlice(frame.PositionsFloat32x3,source,capture.positions,
                        frame.Label.Id+"/positions");
                    CompareSlice(frame.CornerNormalsFloat32x3,source,
                        capture.independent_native_expected,frame.Label.Id+"/normals");
                    string trianglePath="art/impulse_animation_v001/data_pilot001/"+
                        "triangles01/native/attempt01/"+frame.Label.Id+"-triangles.u32";
                    byte[] expectedTriangles=ReadPinned(artist,trianglePath,1474224,
                        TriangleSha[ordinal]);
                    CollectionAssert.AreEqual(expectedTriangles,frame.TriangleCornersUInt32,
                        frame.Label.Id+"/native_triangles");
                    records.Add(new ControlRecord { strategy=ControlNames[strategy],
                        ordinal=ordinal,id=frame.Label.Id,
                        positionsSha256=Hash(frame.PositionsFloat32x3),
                        normalsSha256=Hash(frame.CornerNormalsFloat32x3),
                        trianglesSha256=Hash(frame.TriangleCornersUInt32) });
                }
            }
            Assert.AreEqual(24,records.Count);
            Save(output,"controls.json",new ControlsEvidence {
                state="PASS_4_STRATEGIES_6_INDEPENDENT_POST_STATES",
                records=records.ToArray() });
        }

        [Test]
        public void PrimaryOneHundredTwentyFramesMatchNativeJournalAndFrameThirtySeven()
        {
            string artist=ExactEnv("DV_IMPULSE_MOTION_REFERENCE_ROOT",ArtistRoot);
            string primary=ExactEnv("DV_IMPULSE_MOTION_PRIMARY",Primary);
            string journal=ExactEnv("DV_IMPULSE_MOTION_JOURNAL",Journal);
            string output=ExactOutput("actual-evidence");
            Assert.AreEqual(PrimarySha,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            Assert.AreEqual(JournalSha,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_JOURNAL_SHA256"));
            byte[] journalBytes=ReadPinnedAbsolute(journal,74532,JournalSha);
            string[] lines=System.Text.Encoding.UTF8.GetString(journalBytes)
                .Split(new[] {'\n'},StringSplitOptions.RemoveEmptyEntries);
            Assert.AreEqual(120,lines.Length);
            var native=new JournalFrame[120];
            for (int i=0;i<native.Length;i++)
            {
                native[i]=JsonUtility.FromJson<JournalFrame>(lines[i]);
                Assert.AreEqual(i+1,native[i].frame);
                Assert.IsTrue(native[i].post);
            }
            long managedBefore=GC.GetTotalMemory(false);
            long allocatedBefore=Profiler.GetTotalAllocatedMemoryLong();
            var clock=Stopwatch.StartNew();
            Assert.IsTrue(ImpulseMotionReader.TryOpen(primary,
                new ImpulseMotionExpectedPin(PrimarySha),
                out ImpulseMotionReader? opened,out ImpulseMotionError error),error.ToString());
            clock.Stop();
            long firstOpenMs=clock.ElapsedMilliseconds;
            using ImpulseMotionReader reader=opened!;
            Assert.IsTrue(reader.ConsecutiveFrames);
            Assert.AreEqual(120,reader.FrameCount);
            Assert.AreEqual(8,reader.KeyInterval);
            Assert.AreEqual("xor_gzip",reader.Strategy);
            Assert.AreEqual(86374,reader.VertexCount);
            Assert.AreEqual(354188,reader.CornerCount);
            var records=new List<FrameRecord>();
            var sequentialMs=new long[120];
            long managedPeak=managedBefore,allocatedPeak=allocatedBefore;
            clock.Restart();
            for (int ordinal=0;ordinal<120;ordinal++)
            {
                var step=Stopwatch.StartNew();
                ImpulseMotionFrame? frame;
                bool ok=ordinal==0 ? reader.TrySeek(0,
                    out frame,out error) :
                    reader.TryAdvanceOne(out frame,out error);
                step.Stop();
                Assert.IsTrue(ok,"frame="+(ordinal+1)+" "+error);
                sequentialMs[ordinal]=step.ElapsedMilliseconds;
                Assert.AreEqual(ordinal+1,frame!.Label.Frame);
                Assert.AreEqual("Impulse_Idle003_Sequence",frame.Label.Action);
                Assert.AreEqual("post",frame.Label.Stage);
                Assert.AreEqual(122852,native[ordinal].triangle_count);
                string positions=Hash(frame.PositionsFloat32x3),
                    normals=Hash(frame.CornerNormalsFloat32x3),
                    triangles=Hash(frame.TriangleCornersUInt32);
                Assert.AreEqual(native[ordinal].stream_sha256.positions,positions,
                    "frame="+(ordinal+1)+"/native_positions");
                Assert.AreEqual(native[ordinal].stream_sha256.normals,normals,
                    "frame="+(ordinal+1)+"/native_normals");
                Assert.AreEqual(native[ordinal].stream_sha256.triangles,triangles,
                    "frame="+(ordinal+1)+"/native_triangles");
                records.Add(new FrameRecord { frame=ordinal+1,positionsSha256=positions,
                    normalsSha256=normals,trianglesSha256=triangles });
                managedPeak=Math.Max(managedPeak,GC.GetTotalMemory(false));
                allocatedPeak=Math.Max(allocatedPeak,Profiler.GetTotalAllocatedMemoryLong());
            }
            clock.Stop();
            long sequentialTotalMs=clock.ElapsedMilliseconds;
            Assert.AreEqual(120,records.Count);
            HeadCapture overlap=FindCapture(Head(artist),"P0N-post");
            Assert.IsTrue(reader.TrySeek(36,out ImpulseMotionFrame? thirtySeven,
                out error),error.ToString());
            byte[] source=ReadPinned(artist,overlap.binary_pin.path,
                overlap.binary_pin.bytes,overlap.binary_pin.sha256);
            CompareSlice(thirtySeven!.PositionsFloat32x3,source,overlap.positions,
                "Sequence37/P0N-post/positions");
            CompareSlice(thirtySeven.CornerNormalsFloat32x3,source,
                overlap.independent_native_expected,"Sequence37/P0N-post/normals");
            byte[] nativeTriangles=ReadPinned(artist,
                "art/impulse_animation_v001/data_pilot001/triangles01/native/attempt01/P0N-post-triangles.u32",
                1474224,TriangleSha[0]);
            CollectionAssert.AreEqual(nativeTriangles,thirtySeven.TriangleCornersUInt32,
                "Sequence37/P0N-post/triangles");

            int[] seeks={0,7,8,15,16,31,36,37,79,80,111,119};
            var seekMs=new long[seeks.Length];
            for (int i=0;i<seeks.Length;i++)
            {
                var timer=Stopwatch.StartNew();
                Assert.IsTrue(reader.TrySeek(seeks[i],out ImpulseMotionFrame? selected,
                    out error),error.ToString());
                timer.Stop(); seekMs[i]=timer.ElapsedMilliseconds;
                Assert.That(reader.LastDecodedRecords,Is.InRange(1,8));
                Assert.AreEqual(native[seeks[i]].stream_sha256.positions,
                    Hash(selected!.PositionsFloat32x3));
                Assert.AreEqual(native[seeks[i]].stream_sha256.normals,
                    Hash(selected.CornerNormalsFloat32x3));
                Assert.AreEqual(native[seeks[i]].stream_sha256.triangles,
                    Hash(selected.TriangleCornersUInt32));
            }
            Save(output,"primary120.json",new PrimaryEvidence {
                state="PASS_120_FRAMES_360_NATIVE_HASHES_FRAME37_BIT_EXACT",
                records=records.ToArray(),firstOpenMs=firstOpenMs,
                sequentialTotalMs=sequentialTotalMs,
                sequentialMedianMs=Percentile(sequentialMs,.5),
                sequentialP95Ms=Percentile(sequentialMs,.95),
                sequentialMaxMs=sequentialMs.Max(),
                sequentialRawMs=(long[])sequentialMs.Clone(),
                sequentialFrames=Enumerable.Range(1,120).ToArray(),
                seekMedianMs=Percentile(seekMs,.5),
                seekP95Ms=Percentile(seekMs,.95),seekMaxMs=seekMs.Max(),
                seekOrdinals=(int[])seeks.Clone(),seekRawMs=(long[])seekMs.Clone(),
                timingMethod="Stopwatch.ElapsedMilliseconds per reader decode call",
                memorySamplingMethod="GC.GetTotalMemory(false) and Profiler.GetTotalAllocatedMemoryLong before open and after each decoded frame; sampled peaks, not allocation deltas",
                managedBefore=managedBefore,managedPeak=managedPeak,
                allocatedBefore=allocatedBefore,allocatedPeak=allocatedPeak });
        }

        [Test]
        public void ActualPlayerCompilationAndLoadedAssembliesExcludeOldFanRuntime()
        {
            string output=ExactOutput("actual-evidence");
            UnityEditor.Compilation.Assembly[] graph=CompilationPipeline.GetAssemblies(
                AssembliesType.Player);
            Assert.IsTrue(graph.Any(x=>x.name=="Dvoroviki.ImpulseMotion.Client"));
            var records=new List<AssemblyRecord>();
            foreach (UnityEditor.Compilation.Assembly assembly in graph)
            {
                string[] references=assembly.assemblyReferences==null ? Array.Empty<string>() :
                    assembly.assemblyReferences.Select(x=>x.name).ToArray();
                string[] compiled=assembly.compiledAssemblyReferences ?? Array.Empty<string>();
                string[] sources=assembly.sourceFiles ?? Array.Empty<string>();
                Assert.IsFalse(Forbidden(assembly.name),assembly.name);
                foreach (string value in references.Concat(compiled).Concat(sources))
                    Assert.IsFalse(Forbidden(value),value);
                records.Add(new AssemblyRecord {name=assembly.name,
                    references=references,compiledReferences=compiled,sourceFiles=sources});
            }
            string[] loaded=AppDomain.CurrentDomain.GetAssemblies()
                .Select(x=>x.GetName().Name ?? string.Empty).OrderBy(x=>x).ToArray();
            foreach (string name in loaded) Assert.IsFalse(Forbidden(name),name);
            string library=Path.GetFullPath(Path.Combine(Application.dataPath,
                "..","Library","ScriptAssemblies"));
            string[] stale=Directory.Exists(library) ? Directory.GetFiles(library,
                "*ImpulseAnimation*.dll",SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName).OrderBy(x=>x).ToArray() : Array.Empty<string>();
            Save(output,"assembly-audit.json",new AssemblyEvidence {
                state="PASS_EDITOR_GRAPH_ONLY",player=records.ToArray(),
                loaded=loaded,staleLibraryFiles=stale });
        }

        private static bool Forbidden(string value) =>
            value.IndexOf("ImpulseAnimation",StringComparison.OrdinalIgnoreCase)>=0 ||
            value.IndexOf("Normals/Fans",StringComparison.OrdinalIgnoreCase)>=0 ||
            value.IndexOf("Normals\\Fans",StringComparison.OrdinalIgnoreCase)>=0;
        private static string ExactEnv(string name,string expected)
        {
            string? value=Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value),Path.GetFullPath(expected),
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact pinned input required: "+name);
            return Path.GetFullPath(value);
        }
        private static string ExactOutput(string folder)
        {
            string? root=Environment.GetEnvironmentVariable("DV_IMPULSE_MOTION_OUTPUT_ROOT");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
                throw new IOException("Exact owned output root required.");
            string expected=Path.Combine(repo,"builds","DV-IMPULSE-MOTION001-PERF001-RUNTIME01",
                folder,"attempt01");
            if (!string.Equals(Path.GetFullPath(root),expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Output escaped current stage.");
            Directory.CreateDirectory(expected); return expected;
        }
        private static byte[] ReadPinned(string root,string relative,int bytes,string sha)
        {
            string path=Path.GetFullPath(Path.Combine(root,
                relative.Replace('/',Path.DirectorySeparatorChar)));
            if (relative.Contains("..") || !path.StartsWith(Path.GetFullPath(root)+
                    Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Reference path escaped artist root.");
            return ReadPinnedAbsolute(path,bytes,sha);
        }
        private static byte[] ReadPinnedAbsolute(string path,int bytes,string sha)
        {
            if (new FileInfo(path).Length!=bytes) throw new IOException("Pinned numeric size drift.");
            byte[] value=File.ReadAllBytes(path);
            Assert.AreEqual(sha,Hash(value),path);
            return value;
        }
        private static HeadContract Head(string artist)
        {
            byte[] data=ReadPinned(artist,HeadContractPath,33331,HeadContractSha);
            HeadContract head=JsonUtility.FromJson<HeadContract>(
                System.Text.Encoding.UTF8.GetString(data));
            Assert.AreEqual(13,head.captures.Length);
            return head;
        }
        private static HeadCapture FindCapture(HeadContract head,string id)
        {
            foreach (HeadCapture row in head.captures) if (row.id==id) return row;
            throw new IOException("Missing pinned capture "+id);
        }
        private static void CompareSlice(byte[] actual,byte[] binary,Slice slice,string label)
        {
            Assert.AreEqual(slice.bytes,actual.Length,label+"/bytes");
            Assert.That(slice.offset,Is.InRange(0,binary.Length-actual.Length));
            using var sha=SHA256.Create();
            string pin=BitConverter.ToString(sha.ComputeHash(binary,
                slice.offset,slice.bytes)).Replace("-","").ToLowerInvariant();
            Assert.AreEqual(slice.sha256,pin,label+"/independent_slice_sha");
            for (int i=0;i<actual.Length;i++)
                if (actual[i]!=binary[slice.offset+i])
                    Assert.Fail(label+"/byte/"+i+" actual="+actual[i]+
                        " independent="+binary[slice.offset+i]);
        }
        private static string Hash(byte[] value)
        {
            using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","")
                .ToLowerInvariant();
        }
        private static long Percentile(long[] samples,double q)
        {
            long[] ordered=(long[])samples.Clone(); Array.Sort(ordered);
            return ordered[Math.Min(ordered.Length-1,
                Math.Max(0,(int)Math.Ceiling(q*ordered.Length)-1))];
        }
        private static void Save(string root,string name,object value)
        {
            string path=Path.Combine(root,name);
            using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            using var writer=new StreamWriter(file,System.Text.Encoding.UTF8);
            writer.Write(JsonUtility.ToJson(value,true)); writer.Flush(); file.Flush(true);
        }

        [Serializable] private sealed class Pin
        { public string path=string.Empty,sha256=string.Empty;public int bytes; }
        [Serializable] private sealed class Slice
        { public int bytes,offset;public string sha256=string.Empty; }
        [Serializable] private sealed class HeadCapture
        {
            public string id=string.Empty;public Pin binary_pin=new Pin();
            public Slice positions=new Slice(),independent_native_expected=new Slice();
        }
        [Serializable] private sealed class HeadContract
        { public HeadCapture[] captures=Array.Empty<HeadCapture>(); }
        [Serializable] private sealed class StreamHashes
        { public string positions=string.Empty,normals=string.Empty,triangles=string.Empty; }
        [Serializable] private sealed class JournalFrame
        { public int frame,triangle_count;public bool post;public StreamHashes stream_sha256=new StreamHashes(); }
        [Serializable] private sealed class ControlRecord
        {
            public string strategy=string.Empty,id=string.Empty;
            public int ordinal;public string positionsSha256=string.Empty;
            public string normalsSha256=string.Empty,trianglesSha256=string.Empty;
        }
        [Serializable] private sealed class ControlsEvidence
        { public string state=string.Empty;public ControlRecord[] records=Array.Empty<ControlRecord>(); }
        [Serializable] private sealed class FrameRecord
        {
            public int frame;public string positionsSha256=string.Empty;
            public string normalsSha256=string.Empty,trianglesSha256=string.Empty;
        }
        [Serializable] private sealed class PrimaryEvidence
        {
            public string state=string.Empty;public FrameRecord[] records=Array.Empty<FrameRecord>();
            public long firstOpenMs,sequentialTotalMs,sequentialMedianMs,sequentialP95Ms,sequentialMaxMs;
            public long seekMedianMs,seekP95Ms,seekMaxMs;
            public long[] sequentialRawMs=Array.Empty<long>(),seekRawMs=Array.Empty<long>();
            public int[] sequentialFrames=Array.Empty<int>(),seekOrdinals=Array.Empty<int>();
            public string timingMethod=string.Empty,memorySamplingMethod=string.Empty;
            public long managedBefore,managedPeak,allocatedBefore,allocatedPeak;
        }
        [Serializable] private sealed class AssemblyRecord
        {
            public string name=string.Empty;public string[] references=Array.Empty<string>();
            public string[] compiledReferences=Array.Empty<string>();
            public string[] sourceFiles=Array.Empty<string>();
        }
        [Serializable] private sealed class AssemblyEvidence
        {
            public string state=string.Empty;public AssemblyRecord[] player=Array.Empty<AssemblyRecord>();
            public string[] loaded=Array.Empty<string>(),staleLibraryFiles=Array.Empty<string>();
        }
    }
}
