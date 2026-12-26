#nullable enable
using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Dvoroviki.ImpulseMotion.Tests.Editor
{
    public sealed class ImpulseMotionReaderTests
    {
        [TestCase("raw_gzip")]
        [TestCase("shuffle_gzip")]
        [TestCase("xor_gzip")]
        [TestCase("xor_shuffle_gzip")]
        public void FourStrategiesReconstructIndependentFloatAndIndexBytes(string strategy)
        {
            using var fixture=new MotionFixture(strategy);
            using ImpulseMotionReader reader=Open(fixture);
            foreach (int ordinal in new[] {0,1,7,8,15})
            {
                Assert.IsTrue(reader.TrySeek(ordinal,out ImpulseMotionFrame? frame,
                    out ImpulseMotionError error),error.ToString());
                byte[][] expected=MotionFixture.RawFrame(ordinal);
                CollectionAssert.AreEqual(expected[0],frame!.PositionsFloat32x3);
                CollectionAssert.AreEqual(expected[1],frame.CornerNormalsFloat32x3);
                CollectionAssert.AreEqual(expected[2],frame.TriangleCornersUInt32);
                Assert.AreEqual(ordinal,frame.Ordinal);
            }
            Assert.AreEqual(0,BitConverter.ToInt32(MotionFixture.RawFrame(0)[0],0));
            Assert.AreEqual(unchecked((int)0x80000000),
                BitConverter.ToInt32(MotionFixture.RawFrame(1)[0],0));
            Assert.IsTrue(reader.TrySeek(0,out _,out ImpulseMotionError restart),
                restart.ToString());
            Assert.IsTrue(reader.TryAdvanceOne(out ImpulseMotionFrame? next,
                out ImpulseMotionError advance),advance.ToString());
            CollectionAssert.AreEqual(MotionFixture.RawFrame(1)[0],
                next!.PositionsFloat32x3);
            Assert.AreEqual(1,reader.LastDecodedRecords);
        }

        [Test]
        public void SeekUsesOnlyNearestRequiredCheckpointAndAtMostEightRecords()
        {
            using var fixture=new MotionFixture();
            using ImpulseMotionReader reader=Open(fixture);
            foreach (var row in new[] {(0,1),(7,8),(8,1),(15,8)})
            {
                Assert.IsTrue(reader.TrySeek(row.Item1,out _,out ImpulseMotionError error),
                    error.ToString());
                Assert.AreEqual(row.Item2,reader.LastDecodedRecords);
            }
        }

        [Test]
        public void ExpectedWholeFileShaIsIndependentAndRequired()
        {
            using var fixture=new MotionFixture();
            RefusesOpen(fixture,new ImpulseMotionExpectedPin(new string('0',64)),
                ImpulseMotionError.ExternalHashMismatch);
            RefusesOpen(fixture,new ImpulseMotionExpectedPin(string.Empty),
                ImpulseMotionError.InvalidArgument);
        }

        [Test]
        public void BadHeaderRefusesWithMatchingExternalHash()
        {
            using var fixture=new MotionFixture(); fixture.CorruptByte(0);
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.HeaderInvalid);
        }

        [Test]
        public void FooterTruncationAndTrailingRefuse()
        {
            using var truncated=new MotionFixture(); truncated.Truncate();
            RefusesOpen(truncated,truncated.Pin,ImpulseMotionError.FooterInvalid);
            using var trailing=new MotionFixture(); trailing.Append(0x7f);
            RefusesOpen(trailing,trailing.Pin,ImpulseMotionError.FooterInvalid);
        }

        [Test]
        public void IndexHashCannotBeSelfDeclaredAfterCorruption()
        {
            using var fixture=new MotionFixture();
            fixture.CorruptByte(new FileInfo(fixture.FilePath).Length-1);
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.IndexHashMismatch);
        }

        [Test]
        public void DuplicateJsonKeyAndUnknownSchemaRefuse()
        {
            using var duplicate=new MotionFixture();
            duplicate.ReplaceIndex("\"schema\":\"DV-IMPULSE-MOTION-CANDIDATE-001\"",
                "\"schema\":\"DV-IMPULSE-MOTION-CANDIDATE-001\",\"schema\":\"duplicate\"");
            RefusesOpen(duplicate,duplicate.Pin,ImpulseMotionError.IndexJson);
            using var unknown=new MotionFixture();
            unknown.ReplaceIndex("DV-IMPULSE-MOTION-CANDIDATE-001","future-schema");
            RefusesOpen(unknown,unknown.Pin,ImpulseMotionError.IndexSchema);
        }

        [Test]
        public void MissingMandatoryCheckpointRefusesAtIndexValidation()
        {
            using var fixture=new MotionFixture();
            fixture.ReplaceIndex("\"op\":\"key\"","\"op\":\"xor_prev\"");
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.FrameReference);
        }

        [Test]
        public void ImpossiblePlainChunkSizeRefusesBeforeAllocation()
        {
            using var fixture=new MotionFixture();
            fixture.ReplaceIndex("\"plain_bytes\":12,","\"plain_bytes\":8388609,");
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.CountLimit);
        }

        [Test]
        public void AggregateFrameOverEightMiBRefusesBeforeReadingChunks()
        {
            using var fixture=new MotionFixture("raw_gzip",frameCount:1);
            string json=fixture.IndexText.Replace("\"vertex_count\":1,\"corner_count\":3",
                "\"vertex_count\":200000,\"corner_count\":600000")
                .Replace("\"raw_total_bytes\":72","\"raw_total_bytes\":12000012")
                .Replace("\"positions\":{\"chunk\":1,\"op\":\"key\",\"raw_bytes\":12",
                    "\"positions\":{\"chunk\":1,\"op\":\"key\",\"raw_bytes\":2400000")
                .Replace("\"normals\":{\"chunk\":2,\"op\":\"key\",\"raw_bytes\":36",
                    "\"normals\":{\"chunk\":2,\"op\":\"key\",\"raw_bytes\":7200000");
            json=ReplaceChunkPlain(json,0,12,2400000);
            json=ReplaceChunkPlain(json,1,12,2400000);
            json=ReplaceChunkPlain(json,2,36,7200000);
            fixture.RewriteIndex(json);
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.CountLimit);
        }

        [Test]
        public void DeclaredRawTotalOverOneGiBRefusesBeforeChunkRead()
        {
            using var fixture=new MotionFixture();
            fixture.ReplaceIndex("\"raw_total_bytes\":972",
                "\"raw_total_bytes\":1073741825");
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.CountLimit);
        }

        [Test]
        public void OversizedIndexRefusesBeforeJsonAllocation()
        {
            using var fixture=new MotionFixture();
            fixture.ReplaceIndex("\"dataset\":\"synthetic\"",
                "\"dataset\":\""+new string('a',2*1024*1024)+"\"");
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.FooterInvalid);
        }

        [Test]
        public void ChunkHashDriftRefusesEvenIfExternalShaMatchesMutatedFile()
        {
            using var fixture=new MotionFixture(); fixture.CorruptByte(20);
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.ChunkHashMismatch);
        }

        [Test]
        public void ExtraGzipMemberInsideClaimedSliceRefuses()
        {
            using var fixture=new MotionFixture(); fixture.DuplicateGzipMemberInsideFirstSlice();
            RefusesOpen(fixture,fixture.Pin,ImpulseMotionError.GzipInvalid);
        }

        [Test]
        public void FiniteAndTopologyIndicesAreCheckedBeforeFrameIssue()
        {
            using var nonfinite=new MotionFixture(nonfinitePosition:true);
            using (ImpulseMotionReader reader=Open(nonfinite))
            { Assert.IsFalse(reader.TrySeek(0,out _,out ImpulseMotionError error));
              Assert.AreEqual(ImpulseMotionError.NonFinite,error); }
            using var corner=new MotionFixture(invalidCorner:true);
            RefusesOpen(corner,corner.Pin,ImpulseMotionError.IndexOutOfRange);
            using var triangle=new MotionFixture(invalidTriangle:true);
            using (ImpulseMotionReader reader=Open(triangle))
            { Assert.IsFalse(reader.TrySeek(0,out _,out ImpulseMotionError error));
              Assert.AreEqual(ImpulseMotionError.IndexOutOfRange,error); }
        }

        [Test]
        public void BadFrameHashLeavesLastPublishedFrameUnchanged()
        {
            using var fixture=new MotionFixture();
            string rawSha=MotionFixture.Sha(MotionFixture.RawFrame(1)[0]);
            fixture.ReplaceIndex(rawSha,new string('0',64));
            using ImpulseMotionReader reader=Open(fixture);
            Assert.IsTrue(reader.TrySeek(0,out ImpulseMotionFrame? accepted,
                out ImpulseMotionError initial),initial.ToString());
            Assert.IsFalse(reader.TrySeek(1,out ImpulseMotionFrame? refused,
                out ImpulseMotionError failure));
            Assert.AreEqual(ImpulseMotionError.FrameHashMismatch,failure);
            Assert.IsNull(refused);
            Assert.AreSame(accepted,reader.CurrentFrame);
            Assert.AreEqual(1,reader.LastDecodedRecords);
        }

        [Test]
        public void OutOfRangeSeekAndDisposedReaderRefuse()
        {
            using var fixture=new MotionFixture();
            ImpulseMotionReader reader=Open(fixture);
            Assert.IsFalse(reader.TrySeek(-1,out _,out ImpulseMotionError negative));
            Assert.AreEqual(ImpulseMotionError.SeekOutOfRange,negative);
            Assert.IsFalse(reader.TrySeek(16,out _,out ImpulseMotionError upper));
            Assert.AreEqual(ImpulseMotionError.SeekOutOfRange,upper);
            reader.Dispose();
            Assert.IsFalse(reader.TrySeek(0,out _,out ImpulseMotionError disposed));
            Assert.AreEqual(ImpulseMotionError.Disposed,disposed);
        }

        [Test]
        public void ControlsAreNotAConsecutiveTimelineForThePreviewHost()
        {
            using var fixture=new MotionFixture(consecutive:false);
            using var host=new ImpulseMotionPreviewHost();
            Assert.IsFalse(host.TryAttach(fixture.FilePath,fixture.Pin,
                out ImpulseMotionError error));
            Assert.AreEqual(ImpulseMotionError.NotConsecutiveTimeline,error);
            Assert.IsNull(host.CurrentMesh);
        }

        [Test]
        public void ExplicitPreviewRunsOneHundredTwentyFramesOnceAndHoldsLast()
        {
            using var fixture=new MotionFixture(frameCount:120,consecutive:true);
            using var host=new ImpulseMotionPreviewHost();
            Assert.IsTrue(host.TryAttach(fixture.FilePath,fixture.Pin,
                out ImpulseMotionError error),error.ToString());
            Assert.AreEqual(0,host.CurrentOrdinal);
            Assert.IsTrue(host.TrySetTime(7.25d/30d,out error),error.ToString());
            Assert.AreEqual(7,host.CurrentOrdinal);
            Assert.IsTrue(host.TrySetTime(8.25d/30d,out error),error.ToString());
            Assert.AreEqual(8,host.CurrentOrdinal);
            Assert.IsTrue(host.TrySetTime(4d,out error),error.ToString());
            Assert.IsTrue(host.IsAtLastFrame);
            Assert.AreEqual(119,host.CurrentOrdinal);
            Assert.IsTrue(host.TryAdvance(4d,out error),error.ToString());
            Assert.AreEqual(119,host.CurrentOrdinal); // No invented 120→1 bridge.
            Assert.IsFalse(host.TrySetTime(-.1d,out error));
            Assert.AreEqual(ImpulseMotionError.SeekOutOfRange,error);
            Assert.AreEqual(119,host.CurrentOrdinal);
        }

        [Test]
        public void FailedContainerSwitchRetainsPreviousOwnedMeshAndFrame()
        {
            using var timeline=new MotionFixture(frameCount:120,consecutive:true);
            using var controls=new MotionFixture(consecutive:false);
            using var host=new ImpulseMotionPreviewHost();
            Assert.IsTrue(host.TryAttach(timeline.FilePath,timeline.Pin,
                out ImpulseMotionError initial),initial.ToString());
            Assert.IsNotNull(host.CurrentMesh);
            var acceptedMesh=host.CurrentMesh;
            Assert.IsFalse(host.TryAttach(controls.FilePath,controls.Pin,
                out ImpulseMotionError refused));
            Assert.AreEqual(ImpulseMotionError.NotConsecutiveTimeline,refused);
            Assert.AreSame(acceptedMesh,host.CurrentMesh);
            Assert.AreEqual(0,host.CurrentOrdinal);
        }

        [Test]
        public void PinnedActualControlIsDataButNotASequentialMotion()
        {
            string path=@"X:\Workspace\Source\Дворовики\art\impulse_animation_v001\data_motion001_source\measure01\post6_controls\raw_gzip.dvm";
            var pin=new ImpulseMotionExpectedPin(
                "7a7fe02059957b875ac26490ebd38ebbdd2df6294b150dba0aab189a6d55a46f");
            Assert.IsTrue(ImpulseMotionReader.TryOpen(path,pin,
                out ImpulseMotionReader? reader,out ImpulseMotionError error),error.ToString());
            using (reader!)
            { Assert.AreEqual(6,reader.FrameCount); Assert.IsFalse(reader.ConsecutiveFrames); }
            using var host=new ImpulseMotionPreviewHost();
            Assert.IsFalse(host.TryAttach(path,pin,out error));
            Assert.AreEqual(ImpulseMotionError.NotConsecutiveTimeline,error);
        }

        private static ImpulseMotionReader Open(MotionFixture fixture)
        {
            Assert.IsTrue(ImpulseMotionReader.TryOpen(fixture.FilePath,fixture.Pin,
                out ImpulseMotionReader? reader,out ImpulseMotionError error),error.ToString());
            return reader!;
        }
        private static void RefusesOpen(MotionFixture fixture,
            ImpulseMotionExpectedPin pin,ImpulseMotionError expected)
        {
            Assert.IsFalse(ImpulseMotionReader.TryOpen(fixture.FilePath,pin,
                out ImpulseMotionReader? reader,out ImpulseMotionError error));
            Assert.IsNull(reader); Assert.AreEqual(expected,error);
        }
        private static string ReplaceChunkPlain(string json,int id,int before,int after)
        {
            string pattern="(\"id\":"+id+",[^}]*\"plain_bytes\":)"+before;
            Assert.AreEqual(1,Regex.Matches(json,pattern).Count);
            return Regex.Replace(json,pattern,
                match=>match.Groups[1].Value+after);
        }
    }
}
