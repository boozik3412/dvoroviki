#nullable enable
using System;
using System.Collections.Generic;

namespace Dvoroviki.ImpulseMotion
{
    public enum ImpulseMotionError
    {
        None,
        InvalidArgument,
        UnsafePath,
        MissingFile,
        ContainerLimit,
        ExternalHashMismatch,
        HeaderInvalid,
        FooterInvalid,
        IndexLimit,
        IndexHashMismatch,
        IndexJson,
        IndexSchema,
        CountLimit,
        ChunkLayout,
        ChunkHashMismatch,
        GzipInvalid,
        GzipOverflow,
        FrameReference,
        FrameHashMismatch,
        NonFinite,
        IndexOutOfRange,
        SeekOutOfRange,
        NotConsecutiveTimeline,
        Disposed,
        IoFailure
    }

    internal sealed class MotionFailure : Exception
    {
        private MotionFailure(ImpulseMotionError code) : base(code.ToString())
        { Code = code; }
        public ImpulseMotionError Code { get; }
        public static MotionFailure Of(ImpulseMotionError code) => new MotionFailure(code);
    }

    public sealed class ImpulseMotionFrame
    {
        private readonly byte[] positions, normals, triangles;
        internal ImpulseMotionFrame(int ordinal, ImpulseMotionLabel label,
            byte[] positions, byte[] normals, byte[] triangles)
        {
            Ordinal = ordinal; Label = label;
            this.positions = positions; this.normals = normals; this.triangles = triangles;
        }
        public int Ordinal { get; }
        public ImpulseMotionLabel Label { get; }
        public byte[] PositionsFloat32x3 => (byte[])positions.Clone();
        public byte[] CornerNormalsFloat32x3 => (byte[])normals.Clone();
        public byte[] TriangleCornersUInt32 => (byte[])triangles.Clone();
        internal byte[] OwnedPositions => positions;
        internal byte[] OwnedNormals => normals;
        internal byte[] OwnedTriangles => triangles;
    }

    public sealed class ImpulseMotionLabel
    {
        internal ImpulseMotionLabel(string id, string action, string stage,
            int frame, double subframe, int expression, double intensity)
        {
            Id = id; Action = action; Stage = stage; Frame = frame;
            Subframe = subframe; Expression = expression; Intensity = intensity;
        }
        public string Id { get; }
        public string Action { get; }
        public string Stage { get; }
        public int Frame { get; }
        public double Subframe { get; }
        public int Expression { get; }
        public double Intensity { get; }
    }

    internal sealed class MotionChunk
    {
        public int Id;
        public long Offset;
        public int StoredBytes, PlainBytes;
        public string StoredSha = string.Empty, PlainSha = string.Empty;
        public string Kind = string.Empty;
    }
    internal sealed class MotionReference
    {
        public int Chunk;
        public string Op = string.Empty;
        public int RawBytes;
        public string RawSha = string.Empty;
    }
    internal sealed class MotionRecord
    {
        public ImpulseMotionLabel Label = null!;
        public MotionReference Positions = null!, Normals = null!, Triangles = null!;
        public MotionReference Stream(int index) => index == 0 ? Positions :
            index == 1 ? Normals : Triangles;
    }
    internal sealed class MotionIndex
    {
        public string Strategy = string.Empty;
        public int KeyInterval, VertexCount, CornerCount, CornerChunk;
        public bool ConsecutiveFrames;
        public MotionChunk[] Chunks = Array.Empty<MotionChunk>();
        public MotionRecord[] Frames = Array.Empty<MotionRecord>();
        public ulong RawTotal;
    }

    public readonly struct ImpulseMotionExpectedPin
    {
        public ImpulseMotionExpectedPin(string fileSha256) { FileSha256 = fileSha256; }
        public string FileSha256 { get; }
    }
}
