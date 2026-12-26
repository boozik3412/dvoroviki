#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseMotion.Tests.Editor
{
    public sealed class ImpulseMotionPerformanceTests
    {
        [Test]
        public void SequentialRandomBackwardAndCheckpointKeepIndependentBytes()
        {
            using var fixture=new MotionFixture();
            Assert.IsTrue(ImpulseMotionReader.TryOpen(fixture.FilePath,fixture.Pin,
                out ImpulseMotionReader? opened,out ImpulseMotionError error),error.ToString());
            using ImpulseMotionReader reader=opened!;
            Assert.IsTrue(reader.TrySeek(0,out _,out error),error.ToString());
            for (int ordinal=1;ordinal<=9;ordinal++)
            {
                Assert.IsTrue(reader.TryAdvanceOne(out ImpulseMotionFrame? frame,out error),
                    error.ToString());
                CollectionAssert.AreEqual(MotionFixture.RawFrame(ordinal)[0],
                    frame!.PositionsFloat32x3);
                Assert.AreEqual(1,reader.LastDecodedRecords);
            }
            Assert.IsTrue(reader.TrySeek(15,out ImpulseMotionFrame? last,out error),
                error.ToString());
            Assert.AreEqual(8,reader.LastDecodedRecords);
            CollectionAssert.AreEqual(MotionFixture.RawFrame(15)[0],last!.PositionsFloat32x3);
            Assert.IsTrue(reader.TrySeek(8,out ImpulseMotionFrame? backward,out error),
                error.ToString());
            Assert.AreEqual(1,reader.LastDecodedRecords);
            CollectionAssert.AreEqual(MotionFixture.RawFrame(8)[0],backward!.PositionsFloat32x3);
            Assert.IsTrue(reader.TryAdvanceOne(out ImpulseMotionFrame? afterReset,out error),
                error.ToString());
            CollectionAssert.AreEqual(MotionFixture.RawFrame(9)[0],afterReset!.PositionsFloat32x3);
        }

        [Test]
        public void FailedAdvanceKeepsPublishedFrameAndLaterCheckpointIndependent()
        {
            using var fixture=new MotionFixture();
            string changed=MotionFixture.Sha(MotionFixture.RawFrame(1)[0]);
            fixture.ReplaceIndex(changed,new string('0',64));
            Assert.IsTrue(ImpulseMotionReader.TryOpen(fixture.FilePath,fixture.Pin,
                out ImpulseMotionReader? opened,out ImpulseMotionError error),error.ToString());
            using ImpulseMotionReader reader=opened!;
            Assert.IsTrue(reader.TrySeek(0,out ImpulseMotionFrame? accepted,out error),
                error.ToString());
            Assert.IsFalse(reader.TryAdvanceOne(out ImpulseMotionFrame? rejected,out error));
            Assert.AreEqual(ImpulseMotionError.FrameHashMismatch,error);
            Assert.IsNull(rejected);
            Assert.AreSame(accepted,reader.CurrentFrame);
            Assert.AreEqual(1,reader.LastDecodedRecords);
            Assert.IsTrue(reader.TrySeek(8,out ImpulseMotionFrame? checkpoint,out error),
                error.ToString());
            CollectionAssert.AreEqual(MotionFixture.RawFrame(8)[0],checkpoint!.PositionsFloat32x3);
            Assert.IsTrue(reader.TryAdvanceOne(out ImpulseMotionFrame? next,out error),
                error.ToString());
            CollectionAssert.AreEqual(MotionFixture.RawFrame(9)[0],next!.PositionsFloat32x3);
        }

        [Test]
        public void HostAlternatesAtMostTwoOwnedMeshesAndRetainsLastOnFailedSwitch()
        {
            using var timeline=new MotionFixture(frameCount:120,consecutive:true);
            using var controls=new MotionFixture(consecutive:false);
            using var host=new ImpulseMotionPreviewHost();
            Assert.IsTrue(host.TryAttach(timeline.FilePath,timeline.Pin,
                out ImpulseMotionError error),error.ToString());
            Mesh first=host.CurrentMesh!;
            float firstX=first.vertices[0].x;
            Assert.IsTrue(host.TrySetTime(1.25d/30d,out error),error.ToString());
            Mesh second=host.CurrentMesh!;
            Assert.AreNotSame(first,second);
            Assert.IsTrue(host.TrySetTime(2.25d/30d,out error),error.ToString());
            Assert.AreSame(first,host.CurrentMesh);
            Assert.AreNotEqual(firstX,first.vertices[0].x);
            Assert.AreEqual(2,host.CurrentOrdinal);
            Assert.IsFalse(host.TrySetTime(-1d,out error));
            Assert.AreEqual(ImpulseMotionError.SeekOutOfRange,error);
            Assert.AreSame(first,host.CurrentMesh);
            Assert.IsFalse(host.TryAttach(controls.FilePath,controls.Pin,out error));
            Assert.AreEqual(ImpulseMotionError.NotConsecutiveTimeline,error);
            Assert.AreSame(first,host.CurrentMesh);
            Assert.AreEqual(2,host.CurrentOrdinal);
            host.Dispose();
            Assert.IsNull(host.CurrentMesh);
        }

        [Test]
        public void DecodedMeshCommitFailureRetriesExactAdjacentAndCheckpointFrame()
        {
            using var timeline=new MotionFixture(frameCount:120,consecutive:true);
            using var host=new ImpulseMotionPreviewHost();
            Assert.IsTrue(host.TryAttach(timeline.FilePath,timeline.Pin,
                out ImpulseMotionError error),error.ToString());
            Assert.IsTrue(host.TrySetTime(7.25d/30d,out error),error.ToString());
            Mesh oldMesh=host.CurrentMesh!;
            float oldX=oldMesh.vertices[0].x;
            double oldTime=host.ElapsedSeconds;

            host.InjectMeshCommitFailureOnceForTest();
            Assert.IsFalse(host.TrySetTime(8.25d/30d,out error));
            Assert.AreEqual(ImpulseMotionError.FrameReference,error);
            Assert.AreEqual(8,host.DecodedOrdinalForTest);
            Assert.AreEqual(7,host.CurrentOrdinal);
            Assert.AreEqual(oldTime,host.ElapsedSeconds);
            Assert.AreSame(oldMesh,host.CurrentMesh);
            Assert.AreEqual(oldX,oldMesh.vertices[0].x);
            Assert.IsTrue(host.TrySetTime(8.25d/30d,out error),error.ToString());
            Assert.AreEqual(8,host.CurrentOrdinal);
            Assert.AreEqual(8,host.DecodedOrdinalForTest);
            Assert.AreEqual(1,host.LastDecodedRecordsForTest); // Checkpoint 8, not 9.
            Assert.That(host.CurrentMesh!.vertices[0].x,
                Is.EqualTo((float)(-0.9929071134682557d*8d)).Within(1e-5f));
            Assert.IsTrue(host.TrySetTime(9.25d/30d,out error),error.ToString());
            Assert.AreEqual(9,host.CurrentOrdinal);
            Assert.AreEqual(1,host.LastDecodedRecordsForTest);
            Assert.That(host.CurrentMesh!.vertices[0].x,
                Is.EqualTo((float)(-0.9929071134682557d*9d)).Within(1e-5f));

            oldMesh=host.CurrentMesh!;oldX=oldMesh.vertices[0].x;
            oldTime=host.ElapsedSeconds;
            host.InjectMeshCommitFailureOnceForTest();
            Assert.IsFalse(host.TrySetTime(10.25d/30d,out error));
            Assert.AreEqual(ImpulseMotionError.FrameReference,error);
            Assert.AreEqual(10,host.DecodedOrdinalForTest);
            Assert.AreEqual(9,host.CurrentOrdinal);
            Assert.AreEqual(oldTime,host.ElapsedSeconds);
            Assert.AreSame(oldMesh,host.CurrentMesh);
            Assert.AreEqual(oldX,oldMesh.vertices[0].x);
            Assert.IsTrue(host.TrySetTime(10.25d/30d,out error),error.ToString());
            Assert.AreEqual(10,host.CurrentOrdinal);
            Assert.AreEqual(3,host.LastDecodedRecordsForTest); // Seek 8→9→10.
            Assert.That(host.CurrentMesh!.vertices[0].x,
                Is.EqualTo((float)(-0.9929071134682557d*10d)).Within(1e-5f));
            Assert.IsTrue(host.TrySetTime(11.25d/30d,out error),error.ToString());
            Assert.AreEqual(11,host.CurrentOrdinal);
            Assert.AreEqual(1,host.LastDecodedRecordsForTest);
            Assert.That(host.CurrentMesh!.vertices[0].x,
                Is.EqualTo((float)(-0.9929071134682557d*11d)).Within(1e-5f));
        }

        [Test]
        public void RepeatedSeekExposesDefensiveBytesWithoutRetainingFrameHistory()
        {
            using var fixture=new MotionFixture();
            Assert.IsTrue(ImpulseMotionReader.TryOpen(fixture.FilePath,fixture.Pin,
                out ImpulseMotionReader? opened,out ImpulseMotionError error),error.ToString());
            ImpulseMotionReader reader=opened!;
            Assert.IsTrue(reader.TrySeek(0,out ImpulseMotionFrame? first,out error),error.ToString());
            byte[] exposed=first!.PositionsFloat32x3; exposed[0]=99;
            Assert.AreNotEqual(99,reader.CurrentFrame!.PositionsFloat32x3[0]);
            Assert.IsTrue(reader.TrySeek(0,out ImpulseMotionFrame? repeated,out error),
                error.ToString());
            Assert.AreNotSame(first,repeated);
            Assert.IsTrue(reader.TrySeek(15,out _,out error),error.ToString());
            Assert.AreEqual(8,reader.LastDecodedRecords);
            reader.Dispose();
            Assert.IsFalse(reader.TrySeek(0,out _,out error));
            Assert.AreEqual(ImpulseMotionError.Disposed,error);
        }

        [Test]
        public void OptimizedInflateStillRejectsExtraMemberAndCorrectlyPinnedBadCrc()
        {
            using (var extra=new MotionFixture())
            {
                extra.DuplicateGzipMemberInsideFirstSlice();
                Assert.IsFalse(ImpulseMotionReader.TryOpen(extra.FilePath,extra.Pin,
                    out _,out ImpulseMotionError extraError));
                Assert.AreEqual(ImpulseMotionError.GzipInvalid,extraError);
            }
            using var crc=new MotionFixture("raw_gzip",frameCount:1);
            byte[] content=File.ReadAllBytes(crc.FilePath); // Tiny owned fixture, never actual payload.
            int footer=content.Length-56;
            int indexOffset=checked((int)BitConverter.ToUInt64(content,footer+8));
            int indexLength=checked((int)BitConverter.ToUInt64(content,footer+16));
            string json=Encoding.UTF8.GetString(content,indexOffset,indexLength);
            Match size=Regex.Match(json,"\\\"id\\\":0,[^}]*\\\"stored_bytes\\\":([0-9]+)");
            Assert.IsTrue(size.Success);
            int stored=int.Parse(size.Groups[1].Value);
            var before=new byte[stored]; Buffer.BlockCopy(content,16,before,0,stored);
            string oldSha=Hash(before);
            StringAssert.Contains(oldSha,json);
            content[16+stored-8]^=1; // Corrupt gzip CRC, not deflate or index.
            var after=new byte[stored]; Buffer.BlockCopy(content,16,after,0,stored);
            string updated=json.Replace(oldSha,Hash(after));
            Assert.AreEqual(json.Length,updated.Length);
            byte[] encoded=Encoding.UTF8.GetBytes(updated);
            Assert.AreEqual(indexLength,encoded.Length);
            Buffer.BlockCopy(encoded,0,content,indexOffset,encoded.Length);
            byte[] indexHash;
            using (var sha=SHA256.Create()) indexHash=sha.ComputeHash(encoded);
            Buffer.BlockCopy(indexHash,0,content,footer+24,indexHash.Length);
            File.WriteAllBytes(crc.FilePath,content);
            Assert.IsFalse(ImpulseMotionReader.TryOpen(crc.FilePath,
                new ImpulseMotionExpectedPin(Hash(content)),out _,
                out ImpulseMotionError crcError));
            Assert.AreEqual(ImpulseMotionError.GzipInvalid,crcError);
        }

        private static string Hash(byte[] bytes)
        {
            using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")
                .ToLowerInvariant();
        }
    }
}
