#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using NUnit.Framework;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobilePinnedSidecarInputTests
    {
        private const string TriangleSha =
            "a9ba4458389ab7b8876471d9a57b0808ad7af3b5a65deecfeea2d4987ae8ddbe";
        private const string TriangleRawSha =
            "57594ce696b7431560babbdde04dba39d408be0ded5321dcb522f87e0c6005fb";
        private const string NeutralSha =
            "a472403714b82e1dbe7e39c70963184eddde92b502d9267402cf4a194c01dfdb";
        private const string NeutralRawSha =
            "8286187e316faea5369c77abf41e99addd5f02d212cfc7aec29ecb2c62bfa8e2";
        private const string PostSha =
            "1521ea23b244c0086968d1739de8522f82dc7f65d6f548bcef23c39aea3e3b92";
        private const string PostRawSha =
            "b755ddb658e2f8f66b1684c2e2cd9ddbc973fc8b34011c60e1b1ad32ce4e630f";

        private readonly struct Case
        {
            public Case(string root, string file, int cap, int rawBytes,
                string compressedSha, string rawSha)
            { Root = root; File = file; Cap = cap; RawBytes = rawBytes;
                CompressedSha = compressedSha; RawSha = rawSha; }
            public string Root { get; }
            public string File { get; }
            public int Cap { get; }
            public int RawBytes { get; }
            public string CompressedSha { get; }
            public string RawSha { get; }
        }

        [Test]
        public void AllThreeFrozenSidecarsAreExactlyOneVerifiedMember()
        {
            foreach (Case item in Cases())
            {
                byte[] compressed = MobilePinnedSidecarInput.ReadPinnedFile(
                    item.Root, item.File, item.Cap, item.CompressedSha);
                byte[] raw = MobilePinnedSidecarInput.InflateSingleMember(
                    compressed, item.RawBytes);
                Assert.AreEqual(item.RawBytes, raw.Length);
                Assert.AreEqual(item.RawSha, Sha(raw));
            }
        }

        [Test]
        public void RepinnedTrailingAndSecondMemberStillFailForEverySidecar()
        {
            byte[] second = SmallGzip();
            foreach (Case item in Cases())
            {
                byte[] original = MobilePinnedSidecarInput.ReadPinnedFile(
                    item.Root, item.File, item.Cap, item.CompressedSha);
                byte[] trailing = Join(original, new byte[] { 0x14, 0x27, 0x51 });
                byte[] twoMembers = Join(original, second);
                foreach (byte[] mutated in new[] { trailing, twoMembers })
                {
                    using var stream = new MemoryStream(mutated, false);
                    byte[] repinned = MobilePinnedSidecarInput.ReadBoundedStream(
                        stream, item.Cap, Sha(mutated));
                    Assert.AreEqual(mutated.Length, repinned.Length,
                        "The negative payload is self-consistently repinned first.");
                    Assert.Throws<MobilePackageException>(() =>
                        MobilePinnedSidecarInput.InflateSingleMember(repinned, item.RawBytes));
                }
            }
            Case first = Cases()[0];
            byte[] originalTriangle = MobilePinnedSidecarInput.ReadPinnedFile(
                first.Root, first.File, first.Cap, first.CompressedSha);
            byte[] badCrc = (byte[])originalTriangle.Clone();
            badCrc[badCrc.Length - 8] ^= 1;
            Assert.Throws<MobilePackageException>(() =>
                MobilePinnedSidecarInput.InflateSingleMember(badCrc, first.RawBytes));
            byte[] badSize = (byte[])originalTriangle.Clone();
            badSize[badSize.Length - 4] ^= 1;
            Assert.Throws<MobilePackageException>(() =>
                MobilePinnedSidecarInput.InflateSingleMember(badSize, first.RawBytes));
            byte[] badHeader = (byte[])originalTriangle.Clone();
            badHeader[2] = 0;
            Assert.Throws<MobilePackageException>(() =>
                MobilePinnedSidecarInput.InflateSingleMember(badHeader, first.RawBytes));
        }

        [Test]
        public void OneBoundedHandleRejectsGrowthTruncationAndMutation()
        {
            byte[] original = { 1, 2, 3, 4 };
            using var growth = new ControlledLengthStream(
                new byte[] { 1, 2, 3, 4, 5, 6 }, 4);
            var exception = Assert.Throws<MobilePackageException>(() =>
                MobilePinnedSidecarInput.ReadBoundedStream(growth, 4, Sha(original)));
            Assert.AreEqual(MobileLoadFailure.FileSize, exception!.Code);
            Assert.AreEqual(4, growth.MaximumBufferLengthSeen,
                "Allocation is capped by the first same-handle length.");
            using var oversized = new ControlledLengthStream(new byte[] { 1, 2, 3, 4, 5 }, 5);
            exception = Assert.Throws<MobilePackageException>(() =>
                MobilePinnedSidecarInput.ReadBoundedStream(oversized, 4, Sha(original)));
            Assert.AreEqual(MobileLoadFailure.FileSize, exception!.Code);
            Assert.AreEqual(0, oversized.ReadCalls);
            using var truncated = new ControlledLengthStream(new byte[] { 1, 2 }, 4);
            exception = Assert.Throws<MobilePackageException>(() =>
                MobilePinnedSidecarInput.ReadBoundedStream(truncated, 4, Sha(original)));
            Assert.AreEqual(MobileLoadFailure.FileSize, exception!.Code);
            using var changed = new MemoryStream(new byte[] { 1, 2, 3, 9 }, false);
            exception = Assert.Throws<MobilePackageException>(() =>
                MobilePinnedSidecarInput.ReadBoundedStream(changed, 4, Sha(original)));
            Assert.AreEqual(MobileLoadFailure.HashMismatch, exception!.Code);
        }

        private static Case[] Cases()
        {
            string? triangle = Environment.GetEnvironmentVariable(
                "DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            string? post = Environment.GetEnvironmentVariable("DV_IMPULSE_POST_NORMAL_ROOT");
            Assert.IsNotNull(triangle);
            Assert.IsNotNull(post);
            return new[]
            {
                new Case(triangle!, "triangle-patches.u32.gz", 128 * 1024,
                    782144, TriangleSha, TriangleRawSha),
                new Case(triangle!, "neutral-pre-normals.u32-f32.gz", 256 * 1024,
                    326288, NeutralSha, NeutralRawSha),
                new Case(post!, "native-post-normals.f32.gz", 2 * 1024 * 1024,
                    5790240, PostSha, PostRawSha)
            };
        }

        private static byte[] SmallGzip()
        {
            using var stream = new MemoryStream();
            using (var gzip = new GZipStream(stream, CompressionLevel.Optimal, true))
                gzip.WriteByte(0x5a);
            return stream.ToArray();
        }

        private static byte[] Join(byte[] first, byte[] second)
        {
            var result = new byte[first.Length + second.Length];
            Buffer.BlockCopy(first, 0, result, 0, first.Length);
            Buffer.BlockCopy(second, 0, result, first.Length, second.Length);
            return result;
        }

        private static string Sha(byte[] bytes)
        {
            using SHA256 sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes))
                .Replace("-", string.Empty).ToLowerInvariant();
        }

        private sealed class ControlledLengthStream : Stream
        {
            private readonly byte[] bytes;
            private readonly int reportedLength;
            private int cursor;
            public ControlledLengthStream(byte[] bytes, int reportedLength)
            { this.bytes = bytes; this.reportedLength = reportedLength; }
            public int MaximumBufferLengthSeen { get; private set; }
            public int ReadCalls { get; private set; }
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => reportedLength;
            public override long Position
            { get => cursor; set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count)
            {
                ReadCalls++;
                if (buffer.Length > MaximumBufferLengthSeen)
                    MaximumBufferLengthSeen = buffer.Length;
                int available = Math.Min(count, bytes.Length - cursor);
                if (available <= 0) return 0;
                Buffer.BlockCopy(bytes, cursor, buffer, offset, available);
                cursor += available;
                return available;
            }
            public override int ReadByte() => cursor < bytes.Length ? bytes[cursor++] : -1;
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) =>
                throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) =>
                throw new NotSupportedException();
        }
    }
}
