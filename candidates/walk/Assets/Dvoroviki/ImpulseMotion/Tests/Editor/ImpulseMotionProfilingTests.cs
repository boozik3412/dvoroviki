#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;

namespace Dvoroviki.ImpulseMotion.Tests.Editor
{
    public sealed class ImpulseMotionProfilingTests
    {
        private const string Artist=@"X:\Workspace\Source\Дворовики";
        private const string Primary=Artist+
            @"\art\impulse_animation_v001\data_motion001_source\native\attempt02\motion120.dvm";
        private const string Journal=Artist+
            @"\reports\DV-ANIM001-DATA-MOTION001-SOURCE\native\attempt02\frames.jsonl";
        private const string PrimarySha="27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";
        private const string JournalSha="6bb327683dce6e0b477062625e752e03d226d095ca9f21818f2c4f9c74a08a78";
        private static readonly int[] Ordinals={0,1,6,7,8,36,79,119};
        private static readonly string[] Phases={"disk_read","stored_hash","gzip_deflate",
            "transformed_hash","unshuffle_xor","reconstructed_hash","finite_index_validation",
            "public_copies","expand_basis","mesh_setters_bounds","whole_file_open_hash"};

        [Test]
        public void ProfileFrozenSelectedFrames()
        {
            string primary=ExactEnv("DV_IMPULSE_MOTION_PRIMARY",Primary);
            string journal=ExactEnv("DV_IMPULSE_MOTION_JOURNAL",Journal);
            Assert.AreEqual(PrimarySha,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            Assert.AreEqual(JournalSha,Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_JOURNAL_SHA256"));
            Assert.AreEqual(Artist,ExactEnv("DV_IMPULSE_MOTION_REFERENCE_ROOT",Artist));
            string output=ExactOutput();
            byte[] journalBytes=File.ReadAllBytes(journal);
            Assert.AreEqual(74532,journalBytes.Length);
            Assert.AreEqual(JournalSha,Hash(journalBytes));
            string[] lines=System.Text.Encoding.UTF8.GetString(journalBytes)
                .Split(new[] {'\n'},StringSplitOptions.RemoveEmptyEntries);
            Assert.AreEqual(120,lines.Length);
            var native=new JournalFrame[120];
            for(int i=0;i<120;i++) native[i]=JsonUtility.FromJson<JournalFrame>(lines[i]);
            var warmup=Stopwatch.StartNew();
            Assert.IsTrue(ImpulseMotionReader.TryOpen(primary,
                new ImpulseMotionExpectedPin(PrimarySha),out ImpulseMotionReader? opened,
                out ImpulseMotionError error),error.ToString());
            using(ImpulseMotionReader warmReader=opened!)
                Assert.IsTrue(warmReader.TrySeek(0,
                    out ImpulseMotionFrame? _,out error),error.ToString());
            warmup.Stop();
            var passes=new PassRecord[4];
            bool[] order={false,true,true,false};
            for(int i=0;i<order.Length;i++)
                passes[i]=RunPass(primary,native,i/2,i%2,order[i]);
            ImpulseMotionProfileProbe.Reset(false);
            Directory.CreateDirectory(output);
            var evidence=new Evidence {state="PASS_SELECTED_8_NATIVE_HASHES_PAIRED_PROFILE",
                primarySha256=PrimarySha,journalSha256=JournalSha,
                selectedOrdinals=(int[])Ordinals.Clone(),phaseNames=Phases,
                stopwatchFrequency=Stopwatch.Frequency,warmupMs=warmup.Elapsed.TotalMilliseconds,
                passes=passes,
                timingMethod="Stopwatch around TryOpen/TrySeek/TryAdvanceOne/TryAttach/TrySetTime; coarse phase timestamps only when enabled",
                memoryMethod="GC.GetTotalMemory(false) and Profiler.GetTotalAllocatedMemoryLong after each operation; sampled host heap, not per-frame allocations or device RSS",
                overlapMethod="Phase ticks are exclusive boundaries within each operation except open hash is separately measured; residual is outer elapsed minus sum of phase ticks, with public copies separately outside reader decode"};
            using var file=new FileStream(Path.Combine(output,"profile.json"),FileMode.CreateNew,
                FileAccess.Write,FileShare.None);
            using var writer=new StreamWriter(file,System.Text.Encoding.UTF8);
            writer.Write(JsonUtility.ToJson(evidence,true));writer.Flush();file.Flush(true);
        }

        private static PassRecord RunPass(string primary,JournalFrame[] native,
            int pair,int order,bool enabled)
        {
            var pass=new PassRecord {pair=pair,order=order,probesEnabled=enabled,
                readerRows=new Sample[8],hostRows=new Sample[8]};
            ImpulseMotionProfileProbe.Reset(enabled);
            var clock=Stopwatch.StartNew();
            Assert.IsTrue(ImpulseMotionReader.TryOpen(primary,
                new ImpulseMotionExpectedPin(PrimarySha),out ImpulseMotionReader? opened,
                out ImpulseMotionError error),error.ToString());
            clock.Stop();pass.readerOpen=SampleOf(-1,"reader_open",clock.Elapsed.TotalMilliseconds);
            using(ImpulseMotionReader reader=opened!)
            {
                Assert.AreEqual(120,reader.FrameCount);
                for(int i=0;i<Ordinals.Length;i++)
                {
                    int ordinal=Ordinals[i];
                    ImpulseMotionProfileProbe.Reset(enabled);
                    clock.Restart();
                    ImpulseMotionFrame? frame;
                    bool okay=reader.CurrentFrame?.Ordinal==ordinal-1 ?
                        reader.TryAdvanceOne(out frame,out error) :
                        reader.TrySeek(ordinal,out frame,out error);
                    clock.Stop();Assert.IsTrue(okay,$"reader/{ordinal}/{error}");
                    Assert.AreEqual(ordinal,frame!.Ordinal);
                    Sample row=SampleOf(ordinal,"reader",clock.Elapsed.TotalMilliseconds);
                    row.lastDecodedRecords=reader.LastDecodedRecords;
                    row.retainedFrames=reader.CurrentFrame==null ? 0 : 1;
                    Assert.That(row.lastDecodedRecords,Is.InRange(1,8));
                    Assert.AreEqual(ordinal+1,native[ordinal].frame);
                    var copyClock=Stopwatch.StartNew();
                    long copies=ImpulseMotionProfileProbe.Start();
                    var positions=frame.PositionsFloat32x3;
                    var normals=frame.CornerNormalsFloat32x3;
                    var triangles=frame.TriangleCornersUInt32;
                    ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.PublicCopies,copies);
                    copyClock.Stop();row.copyMs=copyClock.Elapsed.TotalMilliseconds;
                    Assert.AreEqual(native[ordinal].stream_sha256.positions,Hash(positions));
                    Assert.AreEqual(native[ordinal].stream_sha256.normals,Hash(normals));
                    Assert.AreEqual(native[ordinal].stream_sha256.triangles,Hash(triangles));
                    row.publicCopyBytes=(long)positions.Length+normals.Length+triangles.Length;
                    RefreshProfile(row);
                    pass.readerRows[i]=row;
                }
            }
            using(var host=new ImpulseMotionPreviewHost())
            {
                ImpulseMotionProfileProbe.Reset(enabled);
                clock.Restart();
                Assert.IsTrue(host.TryAttach(primary,new ImpulseMotionExpectedPin(PrimarySha),
                    out error),error.ToString());
                clock.Stop();
                pass.hostRows[0]=SampleOf(0,"host_attach",clock.Elapsed.TotalMilliseconds);
                StampHost(pass.hostRows[0],host);
                for(int i=1;i<Ordinals.Length;i++)
                {
                    int ordinal=Ordinals[i];
                    ImpulseMotionProfileProbe.Reset(enabled);
                    clock.Restart();
                    Assert.IsTrue(host.TrySetTime((ordinal+.25d)/30d,out error),
                        $"host/{ordinal}/{error}");
                    clock.Stop();
                    var row=SampleOf(ordinal,"host_update",clock.Elapsed.TotalMilliseconds);
                    StampHost(row,host);pass.hostRows[i]=row;
                }
            }
            return pass;
        }
        private static void StampHost(Sample row,ImpulseMotionPreviewHost host)
        {
            Assert.AreEqual(row.ordinal,host.CurrentOrdinal);
            Assert.IsNotNull(host.CurrentMesh);
            Assert.AreEqual(354188,host.CurrentMesh!.vertexCount);
            row.lastDecodedRecords=host.LastDecodedRecordsForTest;
            row.retainedFrames=host.DecodedOrdinalForTest<0 ? 0 : 1;
            row.ownedMeshes=host.OwnedMeshCountForProfile;
            row.scratchBytes=host.ScratchBytesForProfile;
            Assert.That(row.lastDecodedRecords,Is.InRange(1,8));
            Assert.AreEqual(2,row.ownedMeshes);
            RefreshProfile(row);
        }
        private static Sample SampleOf(int ordinal,string operation,double elapsedMs)
        {
            var probe=ImpulseMotionProfileProbe.Capture();
            return new Sample {ordinal=ordinal,operation=operation,elapsedMs=elapsedMs,
                phaseTicks=probe.phaseTicks,bytesRead=probe.bytesRead,readCalls=probe.readCalls,
                inflationInputBytes=probe.inflationInputBytes,
                inflationOutputBytes=probe.inflationOutputBytes,
                inflationReadCalls=probe.inflationReadCalls,
                inflationInputReadCalls=probe.inflationInputReadCalls,
                inflationBulkReadCalls=probe.inflationBulkReadCalls,
                inflationBulkBytes=probe.inflationBulkBytes,
                inflationTailReadCalls=probe.inflationTailReadCalls,
                decodedRecords=probe.decodedRecords,inflations=probe.inflations,
                managedBytes=GC.GetTotalMemory(false),
                allocatedBytes=Profiler.GetTotalAllocatedMemoryLong()};
        }
        private static void RefreshProfile(Sample row)
        {
            var probe=ImpulseMotionProfileProbe.Capture();
            row.phaseTicks=probe.phaseTicks;
            row.inflationInputReadCalls=probe.inflationInputReadCalls;
            row.inflationBulkReadCalls=probe.inflationBulkReadCalls;
            row.inflationBulkBytes=probe.inflationBulkBytes;
            row.inflationTailReadCalls=probe.inflationTailReadCalls;
            row.managedBytes=GC.GetTotalMemory(false);
            row.allocatedBytes=Profiler.GetTotalAllocatedMemoryLong();
        }
        private static string ExactEnv(string name,string expected)
        {
            string? value=Environment.GetEnvironmentVariable(name);
            if(string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value),Path.GetFullPath(expected),
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact pinned input required: "+name);
            return Path.GetFullPath(value);
        }
        private static string ExactOutput()
        {
            string? root=Environment.GetEnvironmentVariable("DV_IMPULSE_MOTION_OUTPUT_ROOT");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string expected=Path.Combine(repo,"builds","DV-IMPULSE-MOTION001-BULK001",
                "actual-evidence","attempt02");
            if(string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) ||
                !string.Equals(Path.GetFullPath(root),expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Fresh exact PROFILE001 output required.");
            return expected;
        }
        private static string Hash(byte[] bytes)
        {using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes))
            .Replace("-","").ToLowerInvariant();}
        [Serializable] private sealed class StreamHashes
        {public string positions=string.Empty,normals=string.Empty,triangles=string.Empty;}
        [Serializable] private sealed class JournalFrame
        {public int frame;public StreamHashes stream_sha256=new StreamHashes();}
        [Serializable] private sealed class Sample
        {
            public int ordinal,lastDecodedRecords,retainedFrames,ownedMeshes;
            public string operation=string.Empty;
            public double elapsedMs,copyMs;
            public long[] phaseTicks=Array.Empty<long>();
            public long bytesRead,readCalls,inflationInputBytes,inflationOutputBytes,
                inflationReadCalls,inflationInputReadCalls,inflationBulkReadCalls,
                inflationBulkBytes,inflationTailReadCalls,decodedRecords,inflations,publicCopyBytes,
                scratchBytes,managedBytes,allocatedBytes;
        }
        [Serializable] private sealed class PassRecord
        {
            public int pair,order;public bool probesEnabled;
            public Sample readerOpen=new Sample();
            public Sample[] readerRows=Array.Empty<Sample>(),hostRows=Array.Empty<Sample>();
        }
        [Serializable] private sealed class Evidence
        {
            public string state=string.Empty,primarySha256=string.Empty,journalSha256=string.Empty;
            public int[] selectedOrdinals=Array.Empty<int>();
            public string[] phaseNames=Array.Empty<string>();
            public long stopwatchFrequency;
            public double warmupMs;
            public PassRecord[] passes=Array.Empty<PassRecord>();
            public string timingMethod=string.Empty,memoryMethod=string.Empty,
                overlapMethod=string.Empty;
        }
    }
}
