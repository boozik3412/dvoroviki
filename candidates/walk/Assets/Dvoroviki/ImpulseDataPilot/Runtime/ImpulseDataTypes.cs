#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dvoroviki.ImpulseDataPilot
{
    public enum ImpulseDataReadError
    {
        None,
        InvalidArgument,
        UnsafePath,
        MissingFile,
        UnexpectedFile,
        ManifestTooLarge,
        ManifestHashMismatch,
        ManifestInvalid,
        ProvenanceMismatch,
        BasisInvalid,
        CountLimit,
        BlockShape,
        PackageLimit,
        StoredMismatch,
        CompressionInvalid,
        CompressionOverflow,
        RawMismatch,
        NonFinite,
        IndexOutOfRange,
        SnapshotInvalid,
        IoFailure
    }

    public readonly struct ImpulseDataExpectedPins
    {
        public ImpulseDataExpectedPins(string manifestSha256,
            string sourceCommit, string sourceContractSha256)
        {
            ManifestSha256 = manifestSha256;
            SourceCommit = sourceCommit;
            SourceContractSha256 = sourceContractSha256;
        }
        public string ManifestSha256 { get; }
        public string SourceCommit { get; }
        public string SourceContractSha256 { get; }
    }

    public sealed class ImpulseDataSnapshot
    {
        private readonly Vector3[] positions;
        private readonly Vector3[] cornerNormals;
        private readonly int[] cornerVertices;
        private readonly int[] triangleCorners;

        internal ImpulseDataSnapshot(string id, string action, string stage,
            int frame, double subframe, int expression, double intensity,
            Vector3[] positions, Vector3[] cornerNormals, int[] cornerVertices,
            int[] triangleCorners, Matrix4x4 basis)
        {
            Id = id; Action = action; Stage = stage; Frame = frame;
            Subframe = subframe; Expression = expression; Intensity = intensity;
            this.positions = positions; this.cornerNormals = cornerNormals;
            this.cornerVertices = cornerVertices; this.triangleCorners = triangleCorners;
            NativeToUnityBasis = basis;
        }

        public string Id { get; }
        public string Action { get; }
        public string Stage { get; }
        public int Frame { get; }
        public double Subframe { get; }
        public int Expression { get; }
        public double Intensity { get; }
        public Matrix4x4 NativeToUnityBasis { get; }
        public bool HasExactTriangles => triangleCorners.Length != 0;
        public Vector3[] Positions => (Vector3[])positions.Clone();
        public Vector3[] CornerNormals => (Vector3[])cornerNormals.Clone();
        public int[] CornerVertexIndices => (int[])cornerVertices.Clone();
        public int[] TriangleCornerIndices => (int[])triangleCorners.Clone();

        internal Vector3[] OwnedPositions => positions;
        internal Vector3[] OwnedCornerNormals => cornerNormals;
        internal int[] OwnedCornerVertices => cornerVertices;
        internal int[] OwnedTriangleCorners => triangleCorners;
    }

    public sealed class ImpulseDataPackage
    {
        private readonly Dictionary<string, byte[]> blocks;
        private readonly Dictionary<string, ImpulseDataSnapshotSpec> snapshots;
        private readonly string[] ids;
        private readonly int[] cornerVertices;
        private readonly string commonTriangleBlock;
        private readonly Matrix4x4 basis;

        internal ImpulseDataPackage(string sourceCommit, string sourceContractSha256,
            int vertexCount, int cornerCount, bool topologyReady,
            Dictionary<string, byte[]> blocks, ImpulseDataSnapshotSpec[] specs,
            int[] cornerVertices, string commonTriangleBlock, Matrix4x4 basis)
        {
            SourceCommit = sourceCommit;
            SourceContractSha256 = sourceContractSha256;
            VertexCount = vertexCount; CornerCount = cornerCount;
            TopologyReady = topologyReady;
            this.blocks = blocks;
            this.cornerVertices = cornerVertices;
            this.commonTriangleBlock = commonTriangleBlock;
            this.basis = basis;
            snapshots = new Dictionary<string, ImpulseDataSnapshotSpec>(StringComparer.Ordinal);
            ids = new string[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            { snapshots.Add(specs[i].Id, specs[i]); ids[i] = specs[i].Id; }
        }

        public string SourceCommit { get; }
        public string SourceContractSha256 { get; }
        public int VertexCount { get; }
        public int CornerCount { get; }
        public bool TopologyReady { get; }
        public string[] SnapshotIds => (string[])ids.Clone();

        public bool TryGetSnapshot(string id, out ImpulseDataSnapshot? snapshot)
        {
            snapshot = null;
            if (id == null || !snapshots.TryGetValue(id, out ImpulseDataSnapshotSpec spec))
                return false;
            Vector3[] positions = ImpulseDataReader.ReadFloat3(
                blocks[spec.PositionsBlock], VertexCount);
            Vector3[] normals;
            if (spec.NormalEncoding == "direct_f32")
                normals = ImpulseDataReader.ReadFloat3(blocks[spec.NormalsBlock], CornerCount);
            else
            {
                Vector3[] pool = ImpulseDataReader.ReadFloat3(blocks[spec.NormalsBlock],
                    blocks[spec.NormalsBlock].Length / 12);
                int[] indices = ImpulseDataReader.ReadUint32(blocks[spec.NormalIndicesBlock],
                    CornerCount);
                normals = new Vector3[CornerCount];
                for (int i = 0; i < normals.Length; i++) normals[i] = pool[indices[i]];
            }
            string triangleBlock = spec.TriangleBlock.Length != 0 ?
                spec.TriangleBlock : commonTriangleBlock;
            int[] triangles = TopologyReady ? ImpulseDataReader.ReadUint32(
                blocks[triangleBlock], blocks[triangleBlock].Length / 4) : Array.Empty<int>();
            snapshot = new ImpulseDataSnapshot(spec.Id, spec.Action, spec.Stage,
                spec.Frame, spec.Subframe, spec.Expression, spec.Intensity,
                positions, normals, (int[])cornerVertices.Clone(), triangles, basis);
            return true;
        }
    }

    internal sealed class ImpulseDataSnapshotSpec
    {
        public string Id = string.Empty, Action = string.Empty, Stage = string.Empty;
        public int Frame, Expression;
        public double Subframe, Intensity;
        public string PositionsBlock = string.Empty, NormalEncoding = string.Empty;
        public string NormalsBlock = string.Empty, NormalIndicesBlock = string.Empty;
        public string TriangleBlock = string.Empty;
    }

    [Serializable] internal sealed class ImpulseDataManifestDto
    {
        public string schema = string.Empty;
        public bool data_only;
        public bool topology_ready;
        public string mesh_id = string.Empty, coordinate_space = string.Empty;
        public string source_commit = string.Empty, source_contract_sha256 = string.Empty;
        public double[] native_to_unity_basis_row_major = Array.Empty<double>();
        public string basis_sha256 = string.Empty;
        public ImpulseDataBlockDto[] blocks = Array.Empty<ImpulseDataBlockDto>();
        public ImpulseDataTopologyDto topology = new ImpulseDataTopologyDto();
        public ImpulseDataSnapshotDto[] snapshots = Array.Empty<ImpulseDataSnapshotDto>();
    }

    [Serializable] internal sealed class ImpulseDataBlockDto
    {
        public string id = string.Empty, relative_path = string.Empty;
        public string kind = string.Empty, compression = string.Empty;
        public long count, raw_bytes, stored_bytes;
        public string raw_sha256 = string.Empty, stored_sha256 = string.Empty;
    }

    [Serializable] internal sealed class ImpulseDataTopologyDto
    {
        public int vertex_count, corner_count;
        public string corner_vertex_block = string.Empty;
        public string triangle_corner_block = string.Empty;
    }

    [Serializable] internal sealed class ImpulseDataSnapshotDto
    {
        public string id = string.Empty, action = string.Empty, stage = string.Empty;
        public int frame, expression;
        public double subframe, intensity;
        public string positions_block = string.Empty, normal_encoding = string.Empty;
        public string normals_block = string.Empty, normal_indices_block = string.Empty;
        public string triangle_corner_block = string.Empty;
    }
}
