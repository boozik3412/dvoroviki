#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Dvoroviki.ImpulseMotion.Tests.Editor
{
    public sealed class ImpulseMotionBulkReadTests
    {
        private static readonly byte[] CornerRaw=new byte[12];

        [Test]
        public void StoredFixedAndDynamicBlocksMatchIndependentRawBytes()
        {
            byte[] small=Encoding.ASCII.GetBytes("A");
            byte[] fixedBlock={0x73,0x04,0x00}; // Independent fixed-Huffman DEFLATE for A.
            Assert.AreEqual(1,(fixedBlock[0]>>1)&3);
            CompareInflater(fixedBlock,small,false);
            CompareInflater(StoredBlocks(small,0),small,false);
            byte[] large=Enumerable.Range(0,180000)
                .Select(i=>(byte)('A'+(i*17+i/23)%23)).ToArray();
            CompareInflater(StoredBlocks(large,1800),large,true);
            byte[] dynamic=Deflate(large);
            Assert.AreEqual(2,(dynamic[0]>>1)&3,
                "This independent compressor sample must exercise a dynamic block.");
            CompareInflater(dynamic,large,true);
        }

        [Test]
        public void RehashedLargePrefixEofAndTrailingAtTailAndBufferBoundariesRefuse()
        {
            using var fixture=new MotionFixture("raw_gzip",frameCount:1);
            byte[] valid=GzipStored(CornerRaw,2200);
            using (ImpulseMotionReader opened=OpenFirst(fixture,valid))
                Assert.AreEqual(1,opened.FrameCount);
            foreach(int trailing in new[] {1,63,64,65,8191,8192,8193})
            {
                byte[] changed=InsertBeforeTrailer(valid,
                    Enumerable.Repeat((byte)0xA5,trailing).ToArray());
                AssertBulkPath(changed,CornerRaw.Length);
                RejectFirst(fixture,changed,"trailing="+trailing);
            }
            byte[] missingEnd=RemoveBodyBytes(valid,5);
            AssertBulkPath(missingEnd,CornerRaw.Length);
            RejectFirst(fixture,missingEnd,"EOF before final stored block");
        }

        [Test]
        public void RehashedSecondEmptyAndNonemptyGzipMembersStillRefuse()
        {
            using var fixture=new MotionFixture("raw_gzip",frameCount:1);
            byte[] first=GzipStored(CornerRaw,2200);
            foreach(byte[] second in new[] { GzipStored(Array.Empty<byte>(),0),
                GzipStored(Encoding.ASCII.GetBytes("second member"),0) })
            {
                byte[] combined=first.Concat(second).ToArray();
                AssertBulkPath(combined,CornerRaw.Length);
                RejectFirst(fixture,combined,"second member bytes="+second.Length);
            }
        }

        [Test]
        public void TruncatedBodyTrailerBadLengthsAndOverflowNeverPublish()
        {
            using var fixture=new MotionFixture("raw_gzip",frameCount:1);
            byte[] valid=GzipStored(CornerRaw,2200);
            foreach(int removed in new[] {1,4,8,12})
            {
                byte[] shortFile=valid.Take(valid.Length-removed).ToArray();
                AssertBulkPath(shortFile,CornerRaw.Length);
                RejectFirst(fixture,shortFile,"truncated="+removed);
            }
            RejectFirst(fixture,valid,"declared plain 11",11);
            RejectFirst(fixture,valid,"declared plain 1",1);
        }

        [Test]
        public void BoundedSliceMatchesOldOneByteReferenceAtReadSizeBoundaries()
        {
            byte[] data=Enumerable.Range(0,100123).Select(i=>(byte)(i*37)).ToArray();
            byte[] guarded=new byte[data.Length+6];
            Buffer.BlockCopy(data,0,guarded,3,data.Length);
            foreach(int size in new[] {1,2,7,63,64,65,8191,8192,8193})
            {
                using var current=new ImpulseMotionReader.SingleByteSlice(guarded,3,data.Length);
                using var old=new OneByteReference(guarded,3,data.Length);
                var a=new byte[data.Length];var b=new byte[data.Length];
                Assert.AreEqual(0,current.Read(a,0,0));
                Assert.AreEqual(0,old.Read(b,0,0));
                int ca=ReadToEnd(current,a,size),cb=ReadToEnd(old,b,size);
                Assert.AreEqual(data.Length,ca);Assert.AreEqual(ca,cb);
                CollectionAssert.AreEqual(data,a);
                CollectionAssert.AreEqual(b,a);
                Assert.AreEqual(data.Length,current.BytesRead);
                Assert.AreEqual(old.BytesRead,current.BytesRead);
                Assert.AreEqual(-1,current.ReadByte());
                Assert.AreEqual(0,current.Read(a,0,1));
                if(size>=2) Assert.Greater(current.BulkReadCalls,0);
                Assert.GreaterOrEqual(current.TailReadCalls,64);
                Assert.AreEqual(current.BytesRead,current.BulkBytes+current.TailReadCalls);
                if(size>1) Assert.Less(current.ReadCalls,old.ReadCalls);
            }
            using var mixed=new ImpulseMotionReader.SingleByteSlice(guarded,3,data.Length);
            Assert.AreEqual(data[0],mixed.ReadByte());
            var buffer=new byte[8192];
            Assert.Greater(mixed.Read(buffer,0,buffer.Length),1);
            Assert.AreEqual(data[1],buffer[0]);
        }

        [Test]
        public void RehashedCrcIsizeAndExistingHashFiniteIndexGuardsRefuse()
        {
            using var fixture=new MotionFixture("raw_gzip",frameCount:1);
            byte[] valid=GzipStored(CornerRaw,2200);
            byte[] crc=(byte[])valid.Clone();crc[crc.Length-8]^=1;
            AssertBulkPath(crc,CornerRaw.Length);
            RejectFirst(fixture,crc,"CRC");
            byte[] isize=(byte[])valid.Clone();isize[isize.Length-4]^=1;
            AssertBulkPath(isize,CornerRaw.Length);
            RejectFirst(fixture,isize,"ISIZE");
            fixture.CorruptByte(17);
            Assert.IsFalse(ImpulseMotionReader.TryOpen(fixture.FilePath,fixture.Pin,
                out ImpulseMotionReader? bad,out ImpulseMotionError error));
            Assert.IsNull(bad);Assert.AreEqual(ImpulseMotionError.ChunkHashMismatch,error);
            using var finite=new MotionFixture(nonfinitePosition:true);
            RejectSeek(finite,ImpulseMotionError.NonFinite);
            using var index=new MotionFixture(invalidTriangle:true);
            RejectSeek(index,ImpulseMotionError.IndexOutOfRange);
            using var corner=new MotionFixture(invalidCorner:true);
            Assert.IsFalse(ImpulseMotionReader.TryOpen(corner.FilePath,corner.Pin,
                out bad,out error));
            Assert.IsNull(bad);Assert.AreEqual(ImpulseMotionError.IndexOutOfRange,error);
        }

        private static void RejectSeek(MotionFixture fixture,ImpulseMotionError expected)
        {
            Assert.IsTrue(ImpulseMotionReader.TryOpen(fixture.FilePath,fixture.Pin,
                out ImpulseMotionReader? opened,out ImpulseMotionError error),error.ToString());
            using ImpulseMotionReader reader=opened!;
            Assert.IsFalse(reader.TrySeek(0,out ImpulseMotionFrame? frame,out error));
            Assert.IsNull(frame);Assert.AreEqual(expected,error);
        }
        private static ImpulseMotionReader OpenFirst(MotionFixture fixture,byte[] stored)
        {
            string path=RebuildFirst(fixture,stored,null);
            Assert.IsTrue(ImpulseMotionReader.TryOpen(path,
                new ImpulseMotionExpectedPin(MotionFixture.Sha(File.ReadAllBytes(path))),
                out ImpulseMotionReader? opened,out ImpulseMotionError error),error.ToString());
            return opened!;
        }
        private static void RejectFirst(MotionFixture fixture,byte[] stored,string label,
            int? declaredPlain=null)
        {
            string path=RebuildFirst(fixture,stored,declaredPlain);
            Assert.IsFalse(ImpulseMotionReader.TryOpen(path,
                new ImpulseMotionExpectedPin(MotionFixture.Sha(File.ReadAllBytes(path))),
                out ImpulseMotionReader? opened,out ImpulseMotionError error),label);
            opened?.Dispose();Assert.IsNull(opened,label);
            Assert.AreNotEqual(ImpulseMotionError.ExternalHashMismatch,error,label);
            Assert.AreNotEqual(ImpulseMotionError.ChunkHashMismatch,error,label);
        }
        private static string RebuildFirst(MotionFixture fixture,byte[] stored,int? declaredPlain)
        {
            byte[] original=File.ReadAllBytes(fixture.FilePath);
            int oldPrefix=checked((int)BitConverter.ToUInt64(original,original.Length-48));
            string index=fixture.IndexText;
            Match first=Regex.Match(index,
                "\\\"stored_bytes\\\":(\\d+),\\\"stored_sha256\\\":\\\"([0-9a-f]{64})\\\"");
            Assert.IsTrue(first.Success);
            int oldLength=int.Parse(first.Groups[1].Value);
            int delta=stored.Length-oldLength;
            var prefix=new byte[oldPrefix+delta];
            Buffer.BlockCopy(original,0,prefix,0,16);
            Buffer.BlockCopy(stored,0,prefix,16,stored.Length);
            Buffer.BlockCopy(original,16+oldLength,prefix,16+stored.Length,
                oldPrefix-16-oldLength);
            string replacement="\"stored_bytes\":"+stored.Length+
                ",\"stored_sha256\":\""+MotionFixture.Sha(stored)+"\"";
            index=index.Substring(0,first.Index)+replacement+
                index.Substring(first.Index+first.Length);
            int offsetNumber=0;
            index=Regex.Replace(index,"\\\"offset\\\":(\\d+)",match=>
            {
                int ordinal=offsetNumber++;
                long offset=long.Parse(match.Groups[1].Value);
                return "\"offset\":"+(ordinal==0 ? offset : offset+delta);
            });
            // Only the first plain_bytes belongs to the rewritten first chunk.
            if(declaredPlain.HasValue)
            {
                int marker=index.IndexOf("\"plain_bytes\":",StringComparison.Ordinal);
                int comma=index.IndexOf(',',marker);
                index=index.Substring(0,marker)+"\"plain_bytes\":"+declaredPlain.Value+
                    index.Substring(comma);
            }
            byte[] indexBytes=Encoding.UTF8.GetBytes(index);
            using var output=new MemoryStream();output.Write(prefix,0,prefix.Length);
            output.Write(indexBytes,0,indexBytes.Length);
            using(var writer=new BinaryWriter(output,Encoding.UTF8,true))
            {
                writer.Write(Encoding.ASCII.GetBytes("DVMIDX01"));
                writer.Write((ulong)prefix.Length);
                writer.Write((ulong)indexBytes.Length);
                using var sha=SHA256.Create();writer.Write(sha.ComputeHash(indexBytes));
            }
            string path=Path.Combine(fixture.Root,"bulk-"+Guid.NewGuid().ToString("N")+".dvm");
            File.WriteAllBytes(path,output.ToArray());return path;
        }
        private static void AssertBulkPath(byte[] gzip,int expected)
        {
            int body=gzip.Length-18;
            Assert.Greater(body,8192);
            using var slice=new ImpulseMotionReader.SingleByteSlice(gzip,10,body);
            using var inflate=new DeflateStream(slice,CompressionMode.Decompress,true);
            var data=new byte[expected];int total=0;
            try{while(total<data.Length){int n=inflate.Read(data,total,data.Length-total);
                    if(n==0)break;total+=n;}}
            catch(InvalidDataException) { }
            Assert.Greater(slice.BulkReadCalls,0,"negative must exercise bulk prefix");
        }
        private static void CompareInflater(byte[] deflate,byte[] expected,bool requireBulk)
        {
            using var current=new ImpulseMotionReader.SingleByteSlice(deflate,0,deflate.Length);
            using var old=new OneByteReference(deflate,0,deflate.Length);
            byte[] a=Inflate(current,expected.Length),b=Inflate(old,expected.Length);
            CollectionAssert.AreEqual(expected,a);
            CollectionAssert.AreEqual(expected,b);
            Assert.AreEqual(deflate.Length,current.BytesRead);
            Assert.AreEqual(old.BytesRead,current.BytesRead);
            if(requireBulk) Assert.Greater(current.BulkReadCalls,0);
        }
        private static byte[] Inflate(Stream input,int length)
        {
            using var deflate=new DeflateStream(input,CompressionMode.Decompress,true);
            var data=new byte[length];int total=0;
            while(total<data.Length){int n=deflate.Read(data,total,data.Length-total);
                if(n==0)Assert.Fail("Premature DEFLATE EOF");total+=n;}
            Assert.AreEqual(0,deflate.Read(new byte[1],0,1));
            return data;
        }
        private static int ReadToEnd(Stream source,byte[] output,int readSize)
        {
            int cursor=0;
            while(cursor<output.Length){int n=source.Read(output,cursor,
                    Math.Min(readSize,output.Length-cursor));
                if(n==0)break;cursor+=n;}
            return cursor;
        }
        private static byte[] InsertBeforeTrailer(byte[] gzip,byte[] trailing)
        {
            var output=new byte[gzip.Length+trailing.Length];
            Buffer.BlockCopy(gzip,0,output,0,gzip.Length-8);
            Buffer.BlockCopy(trailing,0,output,gzip.Length-8,trailing.Length);
            Buffer.BlockCopy(gzip,gzip.Length-8,output,gzip.Length-8+trailing.Length,8);
            return output;
        }
        private static byte[] RemoveBodyBytes(byte[] gzip,int count)
        {
            var output=new byte[gzip.Length-count];
            Buffer.BlockCopy(gzip,0,output,0,gzip.Length-8-count);
            Buffer.BlockCopy(gzip,gzip.Length-8,output,output.Length-8,8);
            return output;
        }
        private static byte[] Deflate(byte[] raw)
        {
            using var output=new MemoryStream();
            using(var compressor=new DeflateStream(output,CompressionLevel.Optimal,true))
                compressor.Write(raw,0,raw.Length);
            return output.ToArray();
        }
        private static byte[] GzipStored(byte[] raw,int emptyBlocks)
        {
            byte[] body=StoredBlocks(raw,emptyBlocks);
            using var output=new MemoryStream();
            output.Write(new byte[] {0x1f,0x8b,8,0,0,0,0,0,2,255},0,10);
            output.Write(body,0,body.Length);
            using(var writer=new BinaryWriter(output,Encoding.UTF8,true))
            { writer.Write(Crc(raw));writer.Write((uint)raw.Length); }
            return output.ToArray();
        }
        private static byte[] StoredBlocks(byte[] raw,int emptyBlocks)
        {
            using var output=new MemoryStream();
            for(int i=0;i<emptyBlocks;i++) WriteStored(output,Array.Empty<byte>(),false);
            int offset=0;
            do{
                int n=Math.Min(65535,raw.Length-offset);
                byte[] part=new byte[n];Buffer.BlockCopy(raw,offset,part,0,n);
                offset+=n;WriteStored(output,part,offset==raw.Length);
            }while(offset<raw.Length);
            return output.ToArray();
        }
        private static void WriteStored(Stream output,byte[] raw,bool final)
        {
            output.WriteByte(final ? (byte)1 : (byte)0);
            ushort n=(ushort)raw.Length,opposite=(ushort)~n;
            output.WriteByte((byte)n);output.WriteByte((byte)(n>>8));
            output.WriteByte((byte)opposite);output.WriteByte((byte)(opposite>>8));
            output.Write(raw,0,raw.Length);
        }
        private static uint Crc(byte[] bytes)
        {
            uint crc=0xffffffffu;
            foreach(byte b in bytes){crc^=b;for(int i=0;i<8;i++)
                crc=(crc&1)!=0 ? 0xedb88320u^(crc>>1) : crc>>1;}
            return ~crc;
        }
        private sealed class OneByteReference : Stream
        {
            private readonly byte[] data;private readonly int start,length;
            public OneByteReference(byte[] data,int start,int length)
            {this.data=data;this.start=start;this.length=length;}
            public int BytesRead {get;private set;}
            public int ReadCalls {get;private set;}
            public override int Read(byte[] buffer,int offset,int count)
            {if(count==0 || BytesRead==length)return 0;
                ReadCalls++;buffer[offset]=data[start+BytesRead++];return 1;}
            public override int ReadByte()
            {if(BytesRead==length)return -1;ReadCalls++;return data[start+BytesRead++];}
            public override bool CanRead=>true;public override bool CanSeek=>false;
            public override bool CanWrite=>false;public override long Length=>length;
            public override long Position{get=>BytesRead;set=>throw new NotSupportedException();}
            public override void Flush(){}
            public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
            public override void SetLength(long value)=>throw new NotSupportedException();
            public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        }
    }
}
