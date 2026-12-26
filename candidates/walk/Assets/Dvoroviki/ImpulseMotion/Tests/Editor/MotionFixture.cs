#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Dvoroviki.ImpulseMotion.Tests.Editor
{
    // Tiny deterministic numeric fixtures. Expected raw bits are hand-chosen below;
    // this is not a port of Blender's animation/normal computation.
    internal sealed class MotionFixture : IDisposable
    {
        private readonly string parent;
        private readonly List<string> chunks=new List<string>();
        private readonly List<string> frames=new List<string>();
        private readonly MemoryStream prefix=new MemoryStream();
        private string indexText=string.Empty;
        private readonly string strategy;
        private readonly int keyInterval;
        private readonly bool consecutive;
        public MotionFixture(string strategy="xor_shuffle_gzip",int frameCount=16,
            bool consecutive=false,bool invalidCorner=false,
            bool invalidTriangle=false,bool nonfinitePosition=false)
        {
            if (frameCount<1 || frameCount>120) throw new ArgumentOutOfRangeException(nameof(frameCount));
            this.strategy=strategy; this.consecutive=consecutive;
            keyInterval=strategy.StartsWith("xor_",StringComparison.Ordinal) ? 8 : 1;
            parent=Path.GetFullPath(Path.GetTempPath());
            Root=Path.Combine(parent,"dv-motion001-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            FilePath=Path.Combine(Root,"fixture.dvm");
            using (var writer=new BinaryWriter(prefix,Encoding.UTF8,true))
            { writer.Write(Encoding.ASCII.GetBytes("DVMOT001")); writer.Write(1u); writer.Write(0u); }
            AddChunk(invalidCorner ? UInts(1,0,0) : UInts(0,0,0),"u32");
            byte[][] previous=new byte[3][];
            for (int frame=0;frame<frameCount;frame++)
            {
                byte[][] raw=RawFrame(frame);
                if (invalidTriangle) raw[2]=UInts(0,1,3);
                if (nonfinitePosition && frame==0)
                    raw[0]=Floats(float.NaN,0f,0f);
                string[] references=new string[3];
                for (int stream=0;stream<3;stream++)
                {
                    bool delta=strategy.StartsWith("xor_",StringComparison.Ordinal) &&
                        frame%keyInterval!=0;
                    byte[] transformed=delta ? Xor(raw[stream],previous[stream]) : raw[stream];
                    if (strategy.Contains("shuffle")) transformed=Shuffle(transformed);
                    int chunk=AddChunk(transformed,stream==2 ? "u32" : "f32x3");
                    references[stream]="{\"chunk\":"+chunk+",\"op\":\""+
                        (delta ? "xor_prev" : "key")+"\",\"raw_bytes\":"+raw[stream].Length+
                        ",\"raw_sha256\":\""+Sha(raw[stream])+"\"}";
                }
                string id=consecutive ? string.Empty : "\"id\":\"F"+frame+"\",";
                string stage=consecutive ? "post" : "pre";
                int expression=consecutive ? 4 : 0;
                frames.Add("{\"ordinal\":"+frame+",\"label\":{"+id+
                    "\"action\":\"Impulse_Idle003_Sequence\",\"stage\":\""+stage+"\","+
                    "\"frame\":"+(frame+1)+",\"subframe\":0.0,\"expression\":"+expression+","+
                    "\"intensity\":0.0},\"streams\":{\"positions\":"+references[0]+
                    ",\"normals\":"+references[1]+",\"triangles\":"+references[2]+"}}");
                previous=raw;
            }
            indexText=BuildIndex();
            Save();
        }
        private string BuildIndex()
        {
            long total=12L+frames.Count*60L;
            string metadata=consecutive ?
                "{\"action\":\"Impulse_Idle003_Sequence\",\"basis\":["+
                "-0.9929071134682557,0.11889265757030125,8.680270301030823e-08,0.0,"+
                "8.742278367890288e-08,6.5914189660868605e-15,0.9999999999999962,0.0,"+
                "-0.11889265757030078,-0.9929071134682594,1.0393933622725033e-08,0.0,"+
                "0.0,0.0,0.0,1.0],\"basis_sha256\":\""+
                "7e1ddd8577fb80d466b5b06bdf01bf5f4f8d666470f461c2dfc0c162b2e33305\","+
                "\"consecutive_frames\":true,\"controls\":{\"expression\":4,\"intensity\":0.0},"+
                "\"fps\":30,\"frame_end\":120,\"frame_start\":1}" :
                "{\"consecutive_frames\":false,\"dataset\":\"synthetic\",\"source\":\"numeric fixture\"}";
            return "{\"schema\":\"DV-IMPULSE-MOTION-CANDIDATE-001\","+
                "\"mesh_id\":\"Impulse_Base\",\"coordinate_space\":\"native_mesh_local\","+
                "\"strategy\":\""+strategy+"\",\"key_interval\":"+keyInterval+
                ",\"vertex_count\":1,\"corner_count\":3,\"corner_vertex_chunk\":0,"+
                "\"metadata\":"+metadata+","+
                "\"frame_count\":"+frames.Count+",\"raw_total_bytes\":"+total+
                ",\"chunks\":["+string.Join(",",chunks)+"],\"frames\":["+
                string.Join(",",frames)+"]}";
        }
        public string Root { get; }
        public string FilePath { get; }
        public ImpulseMotionExpectedPin Pin { get; private set; }
        public string IndexText => indexText;
        public int FrameCount => frames.Count;

        public void ReplaceIndex(string oldText,string newText)
        {
            if (!indexText.Contains(oldText)) throw new ArgumentException("Fixture index marker missing.");
            indexText=indexText.Replace(oldText,newText);
            Save();
        }
        public void RewriteIndex(string value)
        {
            if (string.IsNullOrEmpty(value)) throw new ArgumentException("Empty fixture index.");
            indexText=value;
            Save();
        }
        public void CorruptByte(long offset)
        {
            byte[] content=File.ReadAllBytes(FilePath);
            if (offset<0 || offset>=content.Length) throw new ArgumentOutOfRangeException(nameof(offset));
            content[offset]^=0x01;
            File.WriteAllBytes(FilePath,content);
            Pin=new ImpulseMotionExpectedPin(Sha(content));
        }
        public void Append(byte value)
        {
            byte[] content=File.ReadAllBytes(FilePath);
            Array.Resize(ref content,content.Length+1);
            content[content.Length-1]=value;
            File.WriteAllBytes(FilePath,content);
            Pin=new ImpulseMotionExpectedPin(Sha(content));
        }
        public void Truncate()
        {
            byte[] content=File.ReadAllBytes(FilePath);
            Array.Resize(ref content,content.Length-1);
            File.WriteAllBytes(FilePath,content);
            Pin=new ImpulseMotionExpectedPin(Sha(content));
        }
        public void DuplicateGzipMemberInsideFirstSlice()
        {
            // Keep the index internally self-consistent; first chunk now contains
            // a second gzip member, which the reader must reject independently.
            byte[] old=prefix.ToArray();
            int firstSize=FirstStoredBytes();
            var stored=new byte[firstSize]; Buffer.BlockCopy(old,16,stored,0,firstSize);
            var newPrefix=new byte[old.Length+firstSize];
            Buffer.BlockCopy(old,0,newPrefix,0,16+firstSize);
            Buffer.BlockCopy(stored,0,newPrefix,16+firstSize,firstSize);
            Buffer.BlockCopy(old,16+firstSize,newPrefix,16+firstSize*2,
                old.Length-16-firstSize);
            prefix.SetLength(0); prefix.Write(newPrefix,0,newPrefix.Length);
            chunks[0]=chunks[0].Replace("\"stored_bytes\":"+firstSize+",",
                "\"stored_bytes\":"+(firstSize*2)+",");
            // The first chunk's stored SHA and following offsets need repair.
            byte[] doubled=new byte[firstSize*2];
            Buffer.BlockCopy(stored,0,doubled,0,firstSize);
            Buffer.BlockCopy(stored,0,doubled,firstSize,firstSize);
            string oldSha=Sha(stored);
            chunks[0]=chunks[0].Replace(oldSha,Sha(doubled));
            for (int i=1;i<chunks.Count;i++)
            {
                long original=ChunkOffset(i);
                chunks[i]=chunks[i].Replace("\"offset\":"+original+",",
                    "\"offset\":"+(original+firstSize)+",");
            }
            indexText=BuildIndex();
            Save();
        }

        private int AddChunk(byte[] plain,string kind)
        {
            byte[] stored=Gzip(plain);
            int id=chunks.Count;
            long offset=prefix.Length;
            prefix.Write(stored,0,stored.Length);
            chunks.Add("{\"id\":"+id+",\"offset\":"+offset+
                ",\"stored_bytes\":"+stored.Length+",\"stored_sha256\":\""+
                Sha(stored)+"\",\"plain_bytes\":"+plain.Length+
                ",\"plain_sha256\":\""+Sha(plain)+"\",\"kind\":\""+kind+"\"}");
            return id;
        }
        private int FirstStoredBytes()
        {
            const string marker="\"stored_bytes\":";
            int start=chunks[0].IndexOf(marker,StringComparison.Ordinal)+marker.Length;
            int end=chunks[0].IndexOf(',',start);
            return int.Parse(chunks[0].Substring(start,end-start));
        }
        private long ChunkOffset(int id)
        {
            const string marker="\"offset\":";
            int start=chunks[id].IndexOf(marker,StringComparison.Ordinal)+marker.Length;
            int end=chunks[id].IndexOf(',',start);
            return long.Parse(chunks[id].Substring(start,end-start));
        }
        private void Save()
        {
            byte[] rawIndex=Encoding.UTF8.GetBytes(indexText);
            using var output=new MemoryStream();
            byte[] data=prefix.ToArray();
            output.Write(data,0,data.Length);
            output.Write(rawIndex,0,rawIndex.Length);
            using (var writer=new BinaryWriter(output,Encoding.UTF8,true))
            {
                writer.Write(Encoding.ASCII.GetBytes("DVMIDX01"));
                writer.Write((ulong)data.Length);
                writer.Write((ulong)rawIndex.Length);
                writer.Write(HashBytes(rawIndex));
            }
            byte[] content=output.ToArray();
            File.WriteAllBytes(FilePath,content);
            Pin=new ImpulseMotionExpectedPin(Sha(content));
        }

        public static byte[][] RawFrame(int frame)
        {
            float x=frame==1 ? BitConverter.ToSingle(new byte[] {0,0,0,0x80},0) : frame;
            return new[] { Floats(x,0f,0f),
                Floats(0f,0f,1f, 0f,0f,1f, 0f,0f,1f),
                UInts(0,1,2) };
        }
        private static byte[] Floats(params float[] values)
        {
            using var memory=new MemoryStream();
            using (var writer=new BinaryWriter(memory,Encoding.UTF8,true))
                foreach (float value in values) writer.Write(value);
            return memory.ToArray();
        }
        private static byte[] UInts(params uint[] values)
        {
            using var memory=new MemoryStream();
            using (var writer=new BinaryWriter(memory,Encoding.UTF8,true))
                foreach (uint value in values) writer.Write(value);
            return memory.ToArray();
        }
        private static byte[] Xor(byte[] current,byte[] previous)
        {
            var result=new byte[current.Length];
            for (int i=0;i<result.Length;i++) result[i]=(byte)(current[i]^previous[i]);
            return result;
        }
        private static byte[] Shuffle(byte[] raw)
        {
            int words=raw.Length/4;
            var result=new byte[raw.Length];
            for (int word=0;word<words;word++)
                for (int lane=0;lane<4;lane++) result[lane*words+word]=raw[word*4+lane];
            return result;
        }
        private static byte[] Gzip(byte[] raw)
        {
            using var memory=new MemoryStream();
            byte[] header={0x1f,0x8b,8,0,0,0,0,0,2,255};
            memory.Write(header,0,header.Length);
            using (var deflate=new DeflateStream(memory,CompressionLevel.Optimal,true))
                deflate.Write(raw,0,raw.Length);
            using (var writer=new BinaryWriter(memory,Encoding.UTF8,true))
            { writer.Write(Crc32(raw)); writer.Write((uint)raw.Length); }
            return memory.ToArray();
        }
        private static uint Crc32(byte[] raw)
        {
            uint value=0xffffffffu;
            foreach (byte item in raw)
            {
                value^=item;
                for (int bit=0;bit<8;bit++)
                    value=(value&1)!=0 ? 0xedb88320u^(value>>1) : value>>1;
            }
            return ~value;
        }
        private static byte[] HashBytes(byte[] value)
        { using var sha=SHA256.Create(); return sha.ComputeHash(value); }
        public static string Sha(byte[] value) =>
            BitConverter.ToString(HashBytes(value)).Replace("-","").ToLowerInvariant();

        public void Dispose()
        {
            string ownedPrefix=parent.TrimEnd(Path.DirectorySeparatorChar)+
                Path.DirectorySeparatorChar+"dv-motion001-";
            if (!Root.StartsWith(ownedPrefix,StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(Root).Length!="dv-motion001-".Length+32)
                throw new IOException("Refusing to remove foreign fixture directory.");
            var info=new DirectoryInfo(Root);
            if (info.Exists)
            {
                if ((info.Attributes & FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Refusing fixture reparse point.");
                info.Delete(true);
            }
            prefix.Dispose();
        }
    }
}
