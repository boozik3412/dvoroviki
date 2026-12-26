#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
#if UNITY_EDITOR
using System.Diagnostics;
#endif

namespace Dvoroviki.ImpulseMotion
{
    /// <summary>
    /// Owned, read-only DVMOT001 stream. One external whole-file SHA is mandatory;
    /// a seek decodes at most eight records and publishes only a completely checked frame.
    /// </summary>
    public sealed class ImpulseMotionReader : IDisposable
    {
        private const long MaxContainer = 1024L * 1024L * 1024L;
        private const int MaxIndex = 2 * 1024 * 1024;
        private static readonly byte[] HeaderMagic = Encoding.ASCII.GetBytes("DVMOT001");
        private static readonly byte[] FooterMagic = Encoding.ASCII.GetBytes("DVMIDX01");
        private static readonly uint[] CrcTable = MakeCrcTable();
        private readonly FileStream source;
        private readonly MotionIndex index;
        private readonly int[] cornerVertices;
        private bool disposed;
        private ImpulseMotionFrame? current;
        private int lastDecodedRecords;

        private ImpulseMotionReader(FileStream source, MotionIndex index,
            int[] cornerVertices)
        { this.source=source; this.index=index; this.cornerVertices=cornerVertices; }

        public static bool TryOpen(string path, ImpulseMotionExpectedPin pin,
            out ImpulseMotionReader? reader, out ImpulseMotionError error)
        {
            reader=null; error=ImpulseMotionError.None;
            FileStream? file=null;
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                    !IsSha(pin.FileSha256)) throw MotionFailure.Of(ImpulseMotionError.InvalidArgument);
                string full=Path.GetFullPath(path);
                CheckNoReparse(full);
                if (!File.Exists(full)) throw MotionFailure.Of(ImpulseMotionError.MissingFile);
                file=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read);
                long length=file.Length;
                if (length<=72 || length>MaxContainer)
                    throw MotionFailure.Of(ImpulseMotionError.ContainerLimit);
                using (var sha=SHA256.Create())
                {
#if UNITY_EDITOR
                    long phase=ImpulseMotionProfileProbe.Start();
#endif
                    string actual=Hex(sha.ComputeHash(file));
#if UNITY_EDITOR
                    ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.OpenHash,phase);
#endif
                    if (!string.Equals(actual,pin.FileSha256,StringComparison.Ordinal))
                        throw MotionFailure.Of(ImpulseMotionError.ExternalHashMismatch);
                }
                file.Position=0;
                using var binary=new BinaryReader(file,Encoding.UTF8,true);
                if (!Same(binary.ReadBytes(8),HeaderMagic) || binary.ReadUInt32()!=1 ||
                    binary.ReadUInt32()!=0) throw MotionFailure.Of(ImpulseMotionError.HeaderInvalid);
                file.Position=length-56;
                if (!Same(binary.ReadBytes(8),FooterMagic))
                    throw MotionFailure.Of(ImpulseMotionError.FooterInvalid);
                ulong offset=binary.ReadUInt64(), bytes=binary.ReadUInt64();
                byte[] indexHash=binary.ReadBytes(32);
                ulong expectedEnd=(ulong)(length-56);
                if (offset<16 || offset>expectedEnd || bytes==0 || bytes>MaxIndex ||
                    offset+bytes!=expectedEnd || indexHash.Length!=32)
                    throw MotionFailure.Of(ImpulseMotionError.FooterInvalid);
                file.Position=(long)offset;
                byte[] indexBytes=ReadExact(file,(int)bytes);
                using (var sha=SHA256.Create())
                    if (!Same(sha.ComputeHash(indexBytes),indexHash))
                        throw MotionFailure.Of(ImpulseMotionError.IndexHashMismatch);
                MotionIndex index=ImpulseMotionIndex.Read(indexBytes,(long)offset);
                byte[] map=ReadPlain(file,index.Chunks[index.CornerChunk]);
                if (map.Length!=(long)index.CornerCount*4)
                    throw MotionFailure.Of(ImpulseMotionError.FrameReference);
                var vertices=new int[index.CornerCount];
                for (int i=0;i<vertices.Length;i++)
                {
                    uint value=UInt32(map,i*4);
                    if (value>=index.VertexCount)
                        throw MotionFailure.Of(ImpulseMotionError.IndexOutOfRange);
                    vertices[i]=(int)value;
                }
                reader=new ImpulseMotionReader(file,index,vertices);
                file=null; return true;
            }
            catch (MotionFailure failure)
            { error=failure.Code; return false; }
            catch (Exception failure) when (failure is IOException ||
                                            failure is UnauthorizedAccessException)
            { error=ImpulseMotionError.IoFailure; return false; }
            catch (Exception failure) when (failure is ArgumentException ||
                                            failure is OverflowException ||
                                            failure is EndOfStreamException)
            { error=ImpulseMotionError.FooterInvalid; return false; }
            finally { file?.Dispose(); }
        }

        public int FrameCount => index.Frames.Length;
        public int KeyInterval => index.KeyInterval;
        public string Strategy => index.Strategy;
        public bool ConsecutiveFrames => index.ConsecutiveFrames;
        public int VertexCount => index.VertexCount;
        public int CornerCount => index.CornerCount;
        public int[] CornerVertexIndices
        {
            get
            {
#if UNITY_EDITOR
                long phase=ImpulseMotionProfileProbe.Start();
#endif
                int[] copy=(int[])cornerVertices.Clone();
#if UNITY_EDITOR
                ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.PublicCopies,phase);
#endif
                return copy;
            }
        }
        public ImpulseMotionFrame? CurrentFrame => current;
        public int LastDecodedRecords => lastDecodedRecords;

        public bool TrySeek(int ordinal, out ImpulseMotionFrame? frame,
            out ImpulseMotionError error)
        {
            frame=null; error=ImpulseMotionError.None;
            if (disposed) { error=ImpulseMotionError.Disposed; return false; }
            if (ordinal<0 || ordinal>=index.Frames.Length)
            { error=ImpulseMotionError.SeekOutOfRange; return false; }
            try
            {
                int start=ordinal-ordinal%index.KeyInterval;
                byte[][] previous=new byte[3][];
                int decoded=0;
                for (int i=start;i<=ordinal;i++)
                {
                    previous=DecodeRecord(i,previous,i==start); decoded++;
                }
                if (decoded<1 || decoded>8) throw MotionFailure.Of(ImpulseMotionError.CountLimit);
                frame=new ImpulseMotionFrame(ordinal,index.Frames[ordinal].Label,
                    previous[0],previous[1],previous[2]);
                current=frame; lastDecodedRecords=decoded;
                return true;
            }
            catch (MotionFailure failure)
            { error=failure.Code; return false; }
            catch (Exception failure) when (failure is IOException ||
                                            failure is UnauthorizedAccessException)
            { error=ImpulseMotionError.IoFailure; return false; }
        }

        /// <summary>One verified immediate successor for sequential 30 Hz stepping.</summary>
        public bool TryAdvanceOne(out ImpulseMotionFrame? frame,out ImpulseMotionError error)
        {
            frame=null; error=ImpulseMotionError.None;
            if (disposed) { error=ImpulseMotionError.Disposed; return false; }
            if (current==null || current.Ordinal+1>=index.Frames.Length)
            { error=ImpulseMotionError.SeekOutOfRange; return false; }
            try
            {
                int next=current.Ordinal+1;
                var previous=new[] { current.OwnedPositions,current.OwnedNormals,
                    current.OwnedTriangles };
                byte[][] output=DecodeRecord(next,previous,false);
                frame=new ImpulseMotionFrame(next,index.Frames[next].Label,
                    output[0],output[1],output[2]);
                current=frame; lastDecodedRecords=1;
                return true;
            }
            catch (MotionFailure failure)
            { error=failure.Code; return false; }
            catch (Exception failure) when (failure is IOException ||
                                            failure is UnauthorizedAccessException)
            { error=ImpulseMotionError.IoFailure; return false; }
        }

        private byte[][] DecodeRecord(int ordinal,byte[][] previous,bool checkpointStart)
        {
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.RecordDecoded();
#endif
            var output=new byte[3][];
            for (int stream=0;stream<3;stream++)
            {
                MotionReference reference=index.Frames[ordinal].Stream(stream);
                byte[] transformed=ReadPlain(source,index.Chunks[reference.Chunk]);
#if UNITY_EDITOR
                long transformPhase=ImpulseMotionProfileProbe.Start();
#endif
                if (index.Strategy.Contains("shuffle")) transformed=Unshuffle4(transformed);
                if (reference.Op=="xor_prev")
                {
                    if (checkpointStart || previous[stream]==null ||
                        transformed.Length!=previous[stream].Length)
                        throw MotionFailure.Of(ImpulseMotionError.FrameReference);
                    transformed=Xor(transformed,previous[stream]);
                }
#if UNITY_EDITOR
                ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.UnshuffleXor,transformPhase);
                long hashPhase=ImpulseMotionProfileProbe.Start();
#endif
                if (transformed.Length!=reference.RawBytes ||
                    !string.Equals(Hash(transformed),reference.RawSha,StringComparison.Ordinal))
                    throw MotionFailure.Of(ImpulseMotionError.FrameHashMismatch);
#if UNITY_EDITOR
                ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.ReconstructedHash,hashPhase);
#endif
                output[stream]=transformed;
            }
#if UNITY_EDITOR
            long validationPhase=ImpulseMotionProfileProbe.Start();
#endif
            ValidateFrame(output,index.VertexCount,index.CornerCount);
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.Validation,validationPhase);
#endif
            return output;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed=true; source.Dispose(); current=null;
        }

        private static byte[] ReadPlain(FileStream source, MotionChunk chunk)
        {
            if (chunk.StoredBytes<18 || chunk.StoredBytes>8*1024*1024+65536 ||
                chunk.PlainBytes<1 || chunk.PlainBytes>8*1024*1024)
                throw MotionFailure.Of(ImpulseMotionError.CountLimit);
            source.Position=chunk.Offset;
            byte[] stored=ReadExact(source,chunk.StoredBytes);
#if UNITY_EDITOR
            long hashPhase=ImpulseMotionProfileProbe.Start();
#endif
            if (!string.Equals(Hash(stored),chunk.StoredSha,StringComparison.Ordinal))
                throw MotionFailure.Of(ImpulseMotionError.ChunkHashMismatch);
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.StoredHash,hashPhase);
#endif
            byte[] plain=InflateOne(stored,chunk.PlainBytes);
#if UNITY_EDITOR
            hashPhase=ImpulseMotionProfileProbe.Start();
#endif
            if (!string.Equals(Hash(plain),chunk.PlainSha,StringComparison.Ordinal))
                throw MotionFailure.Of(ImpulseMotionError.ChunkHashMismatch);
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.TransformedHash,hashPhase);
#endif
            return plain;
        }

        private static byte[] InflateOne(byte[] stored,int expected)
        {
            if (stored.Length<18 || stored[0]!=0x1f || stored[1]!=0x8b ||
                stored[2]!=8 || stored[3]!=0 || stored[4]!=0 || stored[5]!=0 ||
                stored[6]!=0 || stored[7]!=0 || stored[8]!=2 || stored[9]!=255)
                throw MotionFailure.Of(ImpulseMotionError.GzipInvalid);
            int deflateBytes=stored.Length-18;
            var plain=new byte[expected];
            try
            {
                using var input=new SingleByteSlice(stored,10,deflateBytes);
                using var deflate=new DeflateStream(input,CompressionMode.Decompress,true);
                int written=0;
#if UNITY_EDITOR
                long inflatePhase=ImpulseMotionProfileProbe.Start();
                int inflateReads=0;
#endif
                while (written<plain.Length)
                {
                    int count=deflate.Read(plain,written,
                        Math.Min(8192,plain.Length-written));
#if UNITY_EDITOR
                    inflateReads++;
#endif
                    if (count==0) throw MotionFailure.Of(ImpulseMotionError.GzipInvalid);
                    written+=count;
                }
                var excess=new byte[1];
                if (deflate.Read(excess,0,1)!=0)
                    throw MotionFailure.Of(ImpulseMotionError.GzipOverflow);
#if UNITY_EDITOR
                inflateReads++;
                ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.GzipDeflate,inflatePhase);
                ImpulseMotionProfileProbe.Inflated(input.BytesRead,written,inflateReads,
                    input.ReadCalls,input.BulkReadCalls,input.BulkBytes,input.TailReadCalls);
#endif
                if (input.BytesRead!=deflateBytes)
                    throw MotionFailure.Of(ImpulseMotionError.GzipInvalid);
            }
            catch (InvalidDataException)
            { throw MotionFailure.Of(ImpulseMotionError.GzipInvalid); }
#if UNITY_EDITOR
            long validationPhase=ImpulseMotionProfileProbe.Start();
#endif
            if (plain.Length!=expected || UInt32(stored,stored.Length-4)!=(uint)plain.Length ||
                UInt32(stored,stored.Length-8)!=Crc32(plain))
                throw MotionFailure.Of(ImpulseMotionError.GzipInvalid);
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.Validation,validationPhase);
#endif
            return plain;
        }

        private static void ValidateFrame(byte[][] streams,int vertices,int corners)
        {
            if (streams.Length!=3 || streams[0].Length!=(long)vertices*12 ||
                streams[1].Length!=(long)corners*12 || streams[2].Length==0 ||
                streams[2].Length%12!=0 ||
                (long)streams[0].Length+streams[1].Length+streams[2].Length>8*1024*1024)
                throw MotionFailure.Of(ImpulseMotionError.FrameReference);
            foreach (int vectorStream in new[] { 0,1 })
                for (int i=0;i<streams[vectorStream].Length;i+=4)
                {
                    float value=BitConverter.ToSingle(streams[vectorStream],i);
                    if (float.IsNaN(value) || float.IsInfinity(value))
                        throw MotionFailure.Of(ImpulseMotionError.NonFinite);
                }
            for (int i=0;i<streams[2].Length;i+=4)
                if (UInt32(streams[2],i)>=corners)
                    throw MotionFailure.Of(ImpulseMotionError.IndexOutOfRange);
        }

        private static byte[] Unshuffle4(byte[] value)
        {
            if (value.Length==0 || value.Length>8*1024*1024 || value.Length%4!=0)
                throw MotionFailure.Of(ImpulseMotionError.FrameReference);
            int words=value.Length/4;
            var decoded=new byte[value.Length];
            for (int lane=0;lane<4;lane++)
                for (int word=0;word<words;word++)
                    decoded[word*4+lane]=value[lane*words+word];
            return decoded;
        }
        private static byte[] Xor(byte[] value,byte[] previous)
        {
            if (value.Length!=previous.Length || value.Length>8*1024*1024)
                throw MotionFailure.Of(ImpulseMotionError.FrameReference);
            var decoded=new byte[value.Length];
            for (int i=0;i<value.Length;i++) decoded[i]=(byte)(value[i]^previous[i]);
            return decoded;
        }
        private static byte[] ReadExact(Stream source,int count)
        {
#if UNITY_EDITOR
            long readPhase=ImpulseMotionProfileProbe.Start();
            int calls=0;
#endif
            var value=new byte[count]; int cursor=0;
            while (cursor<count)
            {
                int n=source.Read(value,cursor,count-cursor);
#if UNITY_EDITOR
                calls++;
#endif
                if (n==0) throw MotionFailure.Of(ImpulseMotionError.IoFailure);
                cursor+=n;
            }
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.DiskRead,readPhase);
            ImpulseMotionProfileProbe.Read(cursor,calls);
#endif
            return value;
        }
        private static bool IsSha(string? value)
        {
            if (value==null || value.Length!=64) return false;
            foreach (char c in value)
                if (!(c>='0' && c<='9' || c>='a' && c<='f')) return false;
            return true;
        }
        private static void CheckNoReparse(string path)
        {
            FileSystemInfo? current=new FileInfo(path);
            while (current!=null)
            {
                if (current.Exists &&
                    (current.Attributes & FileAttributes.ReparsePoint)!=0)
                    throw MotionFailure.Of(ImpulseMotionError.UnsafePath);
                current=current is FileInfo file ? file.Directory :
                    ((DirectoryInfo)current).Parent;
            }
        }
        private static string Hash(byte[] value)
        {
            using var sha=SHA256.Create(); return Hex(sha.ComputeHash(value));
        }
        private static string Hex(byte[] value) =>
            BitConverter.ToString(value).Replace("-","").ToLowerInvariant();
        private static bool Same(byte[] a,byte[] b)
        {
            if (a.Length!=b.Length) return false;
            for (int i=0;i<a.Length;i++) if (a[i]!=b[i]) return false;
            return true;
        }
        private static uint UInt32(byte[] b,int p) =>
            (uint)b[p] | (uint)b[p+1]<<8 | (uint)b[p+2]<<16 | (uint)b[p+3]<<24;
        private static uint[] MakeCrcTable()
        {
            var table=new uint[256];
            for (int i=0;i<table.Length;i++)
            {
                uint v=(uint)i;
                for (int j=0;j<8;j++) v=(v&1)!=0 ? 0xedb88320u^(v>>1) : v>>1;
                table[i]=v;
            }
            return table;
        }
        private static uint Crc32(byte[] value)
        {
            uint crc=0xffffffffu;
            foreach (byte b in value) crc=CrcTable[(int)((crc^b)&255u)]^(crc>>8);
            return ~crc;
        }

        internal sealed class SingleByteSlice : Stream
        {
            // The last bytes are never prefetched. A DEFLATE EOF before them
            // leaves BytesRead short, including when a bulk prefix read hid
            // earlier trailing bytes. The Editor guard fixtures exercise this.
            private const int BytewiseTail=64;
            private readonly byte[] value;
            private readonly int start,length;
            public SingleByteSlice(byte[] value,int start,int length)
            { this.value=value; this.start=start; this.length=length; }
            public int BytesRead { get; private set; }
            public int ReadCalls { get; private set; }
            public int BulkReadCalls { get; private set; }
            public int BulkBytes { get; private set; }
            public int TailReadCalls { get; private set; }
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => length;
            public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer,int offset,int count)
            {
                if (count==0 || BytesRead==length) return 0;
                ReadCalls++;
                int bulkEnd=Math.Max(0,length-BytewiseTail);
                if (BytesRead<bulkEnd)
                {
                    int n=Math.Min(count,Math.Min(8192,bulkEnd-BytesRead));
                    Buffer.BlockCopy(value,start+BytesRead,buffer,offset,n);
                    BytesRead+=n; BulkReadCalls++; BulkBytes+=n; return n;
                }
                TailReadCalls++;
                buffer[offset]=value[start+BytesRead++]; return 1;
            }
            public override int ReadByte()
            {
                if (BytesRead==length) return -1;
                ReadCalls++; TailReadCalls++;
                return value[start+BytesRead++];
            }
            public override void Flush() { }
            public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
        }
    }
#if UNITY_EDITOR
    // Disabled by default and compiled out of Player. Timers bracket whole phases,
    // never bytes/vertices; the single Editor test owns the non-thread-safe sample.
    internal static class ImpulseMotionProfileProbe
    {
        internal const int DiskRead=0,StoredHash=1,GzipDeflate=2,TransformedHash=3,
            UnshuffleXor=4,ReconstructedHash=5,Validation=6,PublicCopies=7,
            ExpandBasis=8,MeshSettersBounds=9,OpenHash=10;
        private static readonly long[] ticks=new long[11];
        internal static bool Enabled { get; private set; }
        private static long bytesRead,readCalls,inflationInputBytes,inflationOutputBytes,
            inflationReadCalls,inflationInputReadCalls,inflationBulkReadCalls,
            inflationBulkBytes,inflationTailReadCalls,decodedRecords,inflations;
        internal static void Reset(bool enabled)
        {
            Enabled=enabled; Array.Clear(ticks,0,ticks.Length);
            bytesRead=readCalls=inflationInputBytes=inflationOutputBytes=0;
            inflationReadCalls=inflationInputReadCalls=inflationBulkReadCalls=0;
            inflationBulkBytes=inflationTailReadCalls=decodedRecords=inflations=0;
        }
        internal static long Start() => Enabled ? Stopwatch.GetTimestamp() : 0;
        internal static void Add(int phase,long start)
        { if (Enabled) ticks[phase]+=Stopwatch.GetTimestamp()-start; }
        internal static void Read(int bytes,int calls)
        { if (Enabled) { bytesRead+=bytes; readCalls+=calls; } }
        internal static void Inflated(int input,int output,int calls,int inputCalls,
            int bulkCalls,int bulkBytes,int tailCalls)
        { if (Enabled) { inflations++;inflationInputBytes+=input;
            inflationOutputBytes+=output;inflationReadCalls+=calls;
            inflationInputReadCalls+=inputCalls;inflationBulkReadCalls+=bulkCalls;
            inflationBulkBytes+=bulkBytes;inflationTailReadCalls+=tailCalls; } }
        internal static void RecordDecoded()
        { if (Enabled) decodedRecords++; }
        internal static ImpulseMotionProfileSnapshot Capture()
        { return new ImpulseMotionProfileSnapshot { phaseTicks=(long[])ticks.Clone(),
            bytesRead=bytesRead,readCalls=readCalls,inflationInputBytes=inflationInputBytes,
            inflationOutputBytes=inflationOutputBytes,inflationReadCalls=inflationReadCalls,
            inflationInputReadCalls=inflationInputReadCalls,
            inflationBulkReadCalls=inflationBulkReadCalls,
            inflationBulkBytes=inflationBulkBytes,
            inflationTailReadCalls=inflationTailReadCalls,
            decodedRecords=decodedRecords,inflations=inflations }; }
    }
    [Serializable] internal sealed class ImpulseMotionProfileSnapshot
    {
        public long[] phaseTicks=Array.Empty<long>();
        public long bytesRead,readCalls,inflationInputBytes,inflationOutputBytes,
            inflationReadCalls,inflationInputReadCalls,inflationBulkReadCalls,
            inflationBulkBytes,inflationTailReadCalls,decodedRecords,inflations;
    }
#endif
}
