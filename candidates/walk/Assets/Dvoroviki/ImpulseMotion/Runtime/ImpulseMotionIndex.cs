#nullable enable
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace Dvoroviki.ImpulseMotion
{
    internal static class ImpulseMotionIndex
    {
        private const ulong MaxStream = 8UL * 1024UL * 1024UL;
        private const ulong MaxFrame = 8UL * 1024UL * 1024UL;
        private const ulong MaxTotal = 1024UL * 1024UL * 1024UL;
        private static readonly string[] Names = { "positions", "normals", "triangles" };
        private const string AcceptedBasisSha =
            "7e1ddd8577fb80d466b5b06bdf01bf5f4f8d666470f461c2dfc0c162b2e33305";

        public static MotionIndex Read(byte[] indexBytes, long indexOffset)
        {
            var root = ImpulseMotionJson.Parse(indexBytes);
            var schema = ImpulseMotionError.IndexSchema;
            MotionJsonFields.Exact(root, schema, "schema", "mesh_id",
                "coordinate_space", "strategy", "key_interval", "vertex_count",
                "corner_count", "corner_vertex_chunk", "metadata", "frame_count",
                "raw_total_bytes", "chunks", "frames");
            if (MotionJsonFields.Text(MotionJsonFields.Field(root,"schema",schema),schema) !=
                    "DV-IMPULSE-MOTION-CANDIDATE-001" ||
                MotionJsonFields.Text(MotionJsonFields.Field(root,"mesh_id",schema),schema) !=
                    "Impulse_Base" ||
                MotionJsonFields.Text(MotionJsonFields.Field(root,"coordinate_space",schema),schema) !=
                    "native_mesh_local") throw MotionFailure.Of(schema);
            string strategy = MotionJsonFields.Text(MotionJsonFields.Field(root,"strategy",schema),schema);
            if (strategy != "raw_gzip" && strategy != "shuffle_gzip" &&
                strategy != "xor_gzip" && strategy != "xor_shuffle_gzip")
                throw MotionFailure.Of(schema);
            int keyInterval = (int)MotionJsonFields.UInt(MotionJsonFields.Field(root,"key_interval",schema),
                1,8,ImpulseMotionError.CountLimit);
            if (!strategy.StartsWith("xor_",StringComparison.Ordinal) && keyInterval != 1)
                throw MotionFailure.Of(schema);
            int vertices = (int)MotionJsonFields.UInt(MotionJsonFields.Field(root,"vertex_count",schema),
                1,200000,ImpulseMotionError.CountLimit);
            int corners = (int)MotionJsonFields.UInt(MotionJsonFields.Field(root,"corner_count",schema),
                1,600000,ImpulseMotionError.CountLimit);
            int frameCount = (int)MotionJsonFields.UInt(MotionJsonFields.Field(root,"frame_count",schema),
                1,120,ImpulseMotionError.CountLimit);
            ulong totalDeclared = MotionJsonFields.UInt(MotionJsonFields.Field(root,"raw_total_bytes",schema),
                1,MaxTotal,ImpulseMotionError.CountLimit);
            var metadata = MotionJsonFields.Object(MotionJsonFields.Field(root,"metadata",schema),schema);
            if (!metadata.TryGetValue("consecutive_frames",out object? consecutive))
                throw MotionFailure.Of(schema);
            bool isTimeline = MotionJsonFields.Boolean(consecutive,schema);
            if (isTimeline) ValidateTimelineMetadata(metadata,frameCount);
            else ValidateControlMetadata(metadata);

            var chunkRows = MotionJsonFields.Array(MotionJsonFields.Field(root,"chunks",schema),schema);
            var frameRows = MotionJsonFields.Array(MotionJsonFields.Field(root,"frames",schema),schema);
            if (chunkRows.Count < 1 || chunkRows.Count > 361 || frameRows.Count != frameCount)
                throw MotionFailure.Of(ImpulseMotionError.CountLimit);
            var chunks = new MotionChunk[chunkRows.Count];
            ulong end = 16;
            for (int i = 0; i < chunks.Length; i++)
            {
                var row = MotionJsonFields.Object(chunkRows[i],schema);
                MotionJsonFields.Exact(row,schema,"id","offset","stored_bytes",
                    "stored_sha256","plain_bytes","plain_sha256","kind");
                int id = (int)MotionJsonFields.UInt(MotionJsonFields.Field(row,"id",schema),0,
                    (ulong)chunks.Length-1,ImpulseMotionError.ChunkLayout);
                ulong offset = MotionJsonFields.UInt(MotionJsonFields.Field(row,"offset",schema),
                    16,(ulong)indexOffset,ImpulseMotionError.ChunkLayout);
                int stored = (int)MotionJsonFields.UInt(MotionJsonFields.Field(row,"stored_bytes",schema),
                    1,MaxStream+65536,ImpulseMotionError.CountLimit);
                int plain = (int)MotionJsonFields.UInt(MotionJsonFields.Field(row,"plain_bytes",schema),
                    1,MaxStream,ImpulseMotionError.CountLimit);
                string kind = MotionJsonFields.Text(MotionJsonFields.Field(row,"kind",schema),schema);
                if (id != i || offset != end ||
                    kind != "u32" && kind != "f32x3" ||
                    plain % (kind == "u32" ? 4 : 12) != 0)
                    throw MotionFailure.Of(ImpulseMotionError.ChunkLayout);
                end = Add(end,(ulong)stored,ImpulseMotionError.ChunkLayout);
                if (end > (ulong)indexOffset) throw MotionFailure.Of(ImpulseMotionError.ChunkLayout);
                chunks[i] = new MotionChunk { Id=id, Offset=(long)offset,
                    StoredBytes=stored, PlainBytes=plain, Kind=kind,
                    StoredSha=MotionJsonFields.Sha(MotionJsonFields.Field(row,"stored_sha256",schema),schema),
                    PlainSha=MotionJsonFields.Sha(MotionJsonFields.Field(row,"plain_sha256",schema),schema) };
            }
            if (end != (ulong)indexOffset) throw MotionFailure.Of(ImpulseMotionError.ChunkLayout);
            int cornerChunk = (int)MotionJsonFields.UInt(MotionJsonFields.Field(root,"corner_vertex_chunk",schema),
                0,(ulong)chunks.Length-1,ImpulseMotionError.FrameReference);
            if (chunks[cornerChunk].Kind != "u32" ||
                chunks[cornerChunk].PlainBytes != (long)corners * 4)
                throw MotionFailure.Of(ImpulseMotionError.FrameReference);

            var frames = new MotionRecord[frameCount];
            var used = new bool[chunks.Length]; used[cornerChunk]=true;
            ulong rawTotal = (ulong)corners * 4UL;
            for (int ordinal = 0; ordinal < frames.Length; ordinal++)
            {
                var row = MotionJsonFields.Object(frameRows[ordinal],schema);
                MotionJsonFields.Exact(row,schema,"ordinal","label","streams");
                if (MotionJsonFields.UInt(MotionJsonFields.Field(row,"ordinal",schema),0,
                        (ulong)frameCount-1,ImpulseMotionError.FrameReference) != (ulong)ordinal)
                    throw MotionFailure.Of(ImpulseMotionError.FrameReference);
                ImpulseMotionLabel label = ReadLabel(MotionJsonFields.Object(
                    MotionJsonFields.Field(row,"label",schema),schema));
                if (isTimeline && (label.Frame!=ordinal+1 ||
                    label.Action!="Impulse_Idle003_Sequence" || label.Stage!="post" ||
                    label.Subframe!=0d || label.Expression!=4 || label.Intensity!=0d) ||
                    !isTimeline && label.Id.Length==0)
                    throw MotionFailure.Of(ImpulseMotionError.FrameReference);
                var streams = MotionJsonFields.Object(MotionJsonFields.Field(row,"streams",schema),schema);
                MotionJsonFields.Exact(streams,schema,Names);
                var refs = new MotionReference[3];
                ulong frameBytes = 0;
                for (int stream = 0; stream < 3; stream++)
                {
                    string name = Names[stream];
                    var reference = MotionJsonFields.Object(MotionJsonFields.Field(streams,name,schema),schema);
                    MotionJsonFields.Exact(reference,schema,"chunk","op","raw_bytes","raw_sha256");
                    int chunkId = (int)MotionJsonFields.UInt(MotionJsonFields.Field(reference,"chunk",schema),
                        0,(ulong)chunks.Length-1,ImpulseMotionError.FrameReference);
                    string op = MotionJsonFields.Text(MotionJsonFields.Field(reference,"op",schema),schema);
                    int bytes = (int)MotionJsonFields.UInt(MotionJsonFields.Field(reference,"raw_bytes",schema),
                        1,MaxStream,ImpulseMotionError.CountLimit);
                    MotionChunk chunk = chunks[chunkId];
                    if (op != "key" && op != "xor_prev" || bytes != chunk.PlainBytes ||
                        chunk.Kind != (stream == 2 ? "u32" : "f32x3") ||
                        stream == 0 && bytes != (long)vertices*12 ||
                        stream == 1 && bytes != (long)corners*12 ||
                        stream == 2 && bytes % 12 != 0)
                        throw MotionFailure.Of(ImpulseMotionError.FrameReference);
                    if ((ordinal % keyInterval == 0 ||
                         !strategy.StartsWith("xor_",StringComparison.Ordinal)) && op != "key")
                        throw MotionFailure.Of(ImpulseMotionError.FrameReference);
                    if (op == "xor_prev" && (ordinal == 0 ||
                        frames[ordinal-1].Stream(stream).RawBytes != bytes))
                        throw MotionFailure.Of(ImpulseMotionError.FrameReference);
                    refs[stream] = new MotionReference { Chunk=chunkId, Op=op,
                        RawBytes=bytes, RawSha=MotionJsonFields.Sha(
                            MotionJsonFields.Field(reference,"raw_sha256",schema),schema) };
                    frameBytes = Add(frameBytes,(ulong)bytes,ImpulseMotionError.CountLimit);
                    used[chunkId]=true;
                }
                if (frameBytes > MaxFrame) throw MotionFailure.Of(ImpulseMotionError.CountLimit);
                rawTotal = Add(rawTotal,frameBytes,ImpulseMotionError.CountLimit);
                if (rawTotal > MaxTotal) throw MotionFailure.Of(ImpulseMotionError.CountLimit);
                frames[ordinal] = new MotionRecord { Label=label,
                    Positions=refs[0], Normals=refs[1], Triangles=refs[2] };
            }
            foreach (bool value in used)
                if (!value) throw MotionFailure.Of(ImpulseMotionError.ChunkLayout);
            if (rawTotal != totalDeclared) throw MotionFailure.Of(ImpulseMotionError.CountLimit);
            return new MotionIndex { Strategy=strategy, KeyInterval=keyInterval,
                VertexCount=vertices, CornerCount=corners, CornerChunk=cornerChunk,
                ConsecutiveFrames=isTimeline, Chunks=chunks, Frames=frames, RawTotal=rawTotal };
        }

        private static ImpulseMotionLabel ReadLabel(Dictionary<string,object?> row)
        {
            var error=ImpulseMotionError.IndexSchema;
            bool hasId=row.ContainsKey("id");
            if (hasId) MotionJsonFields.Exact(row,error,"id","action","stage",
                "frame","subframe","expression","intensity");
            else MotionJsonFields.Exact(row,error,"action","stage","frame",
                "subframe","expression","intensity");
            string id=hasId ? MotionJsonFields.Text(MotionJsonFields.Field(row,"id",error),error) :
                string.Empty;
            string action=MotionJsonFields.Text(MotionJsonFields.Field(row,"action",error),error);
            string stage=MotionJsonFields.Text(MotionJsonFields.Field(row,"stage",error),error);
            int frame=(int)MotionJsonFields.UInt(MotionJsonFields.Field(row,"frame",error),0,1000000,error);
            int expression=(int)MotionJsonFields.UInt(MotionJsonFields.Field(row,"expression",error),0,1000000,error);
            double subframe=MotionJsonFields.FiniteNumber(MotionJsonFields.Field(row,"subframe",error),error);
            double intensity=MotionJsonFields.FiniteNumber(MotionJsonFields.Field(row,"intensity",error),error);
            if (hasId && id.Length==0 || action.Length==0 || stage.Length==0 ||
                stage!="raw" && stage!="pre" && stage!="post" ||
                subframe < 0d || subframe >= 1d)
                throw MotionFailure.Of(error);
            return new ImpulseMotionLabel(id,action,stage,frame,subframe,expression,intensity);
        }

        private static void ValidateControlMetadata(Dictionary<string,object?> metadata)
        {
            var error=ImpulseMotionError.IndexSchema;
            MotionJsonFields.Exact(metadata,error,"consecutive_frames","dataset","source");
            if (MotionJsonFields.Boolean(metadata["consecutive_frames"],error) ||
                MotionJsonFields.Text(metadata["dataset"],error).Length==0 ||
                MotionJsonFields.Text(metadata["source"],error).Length==0)
                throw MotionFailure.Of(error);
        }

        private static void ValidateTimelineMetadata(Dictionary<string,object?> metadata,int count)
        {
            var error=ImpulseMotionError.IndexSchema;
            MotionJsonFields.Exact(metadata,error,"action","basis","basis_sha256",
                "consecutive_frames","controls","fps","frame_end","frame_start");
            if (!MotionJsonFields.Boolean(metadata["consecutive_frames"],error) ||
                MotionJsonFields.Text(metadata["action"],error)!="Impulse_Idle003_Sequence" ||
                MotionJsonFields.UInt(metadata["fps"],30,30,error)!=30 ||
                MotionJsonFields.UInt(metadata["frame_start"],1,1,error)!=1 ||
                MotionJsonFields.UInt(metadata["frame_end"],120,120,error)!=120 ||
                count!=120 || MotionJsonFields.Sha(metadata["basis_sha256"],error)!=AcceptedBasisSha)
                throw MotionFailure.Of(error);
            var controls=MotionJsonFields.Object(metadata["controls"],error);
            MotionJsonFields.Exact(controls,error,"expression","intensity");
            if (MotionJsonFields.UInt(controls["expression"],4,4,error)!=4 ||
                MotionJsonFields.FiniteNumber(controls["intensity"],error)!=0d)
                throw MotionFailure.Of(error);
            var basis=MotionJsonFields.Array(metadata["basis"],error);
            if (basis.Count!=16) throw MotionFailure.Of(error);
            var bytes=new byte[16*sizeof(double)];
            for (int i=0;i<16;i++)
            {
                double value=MotionJsonFields.FiniteNumber(basis[i],error);
                byte[] encoded=BitConverter.GetBytes(value);
                if (!BitConverter.IsLittleEndian) Array.Reverse(encoded);
                Buffer.BlockCopy(encoded,0,bytes,i*sizeof(double),sizeof(double));
            }
            using var sha=SHA256.Create();
            string actual=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")
                .ToLowerInvariant();
            if (actual!=AcceptedBasisSha) throw MotionFailure.Of(error);
        }

        private static ulong Add(ulong a,ulong b,ImpulseMotionError error)
        {
            try { return checked(a+b); }
            catch (OverflowException) { throw MotionFailure.Of(error); }
        }
    }
}
