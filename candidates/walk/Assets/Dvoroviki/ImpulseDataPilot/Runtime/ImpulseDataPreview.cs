#nullable enable
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.ImpulseDataPilot
{
    public enum ImpulseDataPreviewStatus
    {
        Ready,
        MissingSnapshot,
        MissingExactTriangles,
        InvalidTopology,
        MeshBuildFailed
    }

    /// <summary>Discrete saved-snapshot preview only; no motion interpolation or scene binding.</summary>
    public sealed class ImpulseDataPreviewController : IDisposable
    {
        private readonly ImpulseDataPackage package;
        private Mesh? currentMesh;
        private string currentSnapshotId = string.Empty;

        public ImpulseDataPreviewController(ImpulseDataPackage package)
        { this.package = package ?? throw new ArgumentNullException(nameof(package)); }

        public string CurrentSnapshotId => currentSnapshotId;
        public Mesh? CurrentMesh => currentMesh;

        public bool TrySelect(string id, out ImpulseDataPreviewStatus status)
        {
            if (!package.TryGetSnapshot(id, out ImpulseDataSnapshot? snapshot))
            { status = ImpulseDataPreviewStatus.MissingSnapshot; return false; }
            if (!ImpulseDataPreviewMeshBuilder.TryBuild(snapshot!, out Mesh? candidate,
                    out status)) return false;
            Mesh? previous = currentMesh;
            currentMesh = candidate;
            currentSnapshotId = id;
            Release(previous);
            return true;
        }

        public bool TryAdvance(out ImpulseDataPreviewStatus status)
        {
            string[] ids = package.SnapshotIds;
            int next = 0;
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] == currentSnapshotId) { next = (i + 1) % ids.Length; break; }
            return TrySelect(ids[next], out status);
        }

        public void Dispose()
        {
            Release(currentMesh);
            currentMesh = null;
            currentSnapshotId = string.Empty;
        }

        private static void Release(Mesh? mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    public static class ImpulseDataPreviewMeshBuilder
    {
        public static bool TryBuild(ImpulseDataSnapshot snapshot, out Mesh? mesh,
            out ImpulseDataPreviewStatus status)
        {
            mesh = null;
            if (snapshot == null)
            { status = ImpulseDataPreviewStatus.InvalidTopology; return false; }
            if (!snapshot.HasExactTriangles)
            { status = ImpulseDataPreviewStatus.MissingExactTriangles; return false; }
            Vector3[] positions = snapshot.OwnedPositions;
            Vector3[] normals = snapshot.OwnedCornerNormals;
            int[] corners = snapshot.OwnedCornerVertices;
            int[] triangles = snapshot.OwnedTriangleCorners;
            if (positions.Length == 0 || corners.Length == 0 ||
                corners.Length != normals.Length || triangles.Length < 3 ||
                triangles.Length % 3 != 0)
            { status = ImpulseDataPreviewStatus.InvalidTopology; return false; }
            foreach (int vertex in corners)
                if (vertex < 0 || vertex >= positions.Length)
                { status = ImpulseDataPreviewStatus.InvalidTopology; return false; }
            foreach (int corner in triangles)
                if (corner < 0 || corner >= corners.Length)
                { status = ImpulseDataPreviewStatus.InvalidTopology; return false; }

            Matrix4x4 basis = snapshot.NativeToUnityBasis;
            Matrix4x4 normalBasis = basis.inverse.transpose;
            var expandedPositions = new Vector3[corners.Length];
            var expandedNormals = new Vector3[corners.Length];
            for (int corner = 0; corner < corners.Length; corner++)
            {
                expandedPositions[corner] = basis.MultiplyPoint3x4(positions[corners[corner]]);
                expandedNormals[corner] = normalBasis.MultiplyVector(normals[corner]);
            }
            int[] indices = (int[])triangles.Clone();
            if (basis.determinant < 0f)
                for (int i = 0; i < indices.Length; i += 3)
                { int first = indices[i + 1]; indices[i + 1] = indices[i + 2];
                    indices[i + 2] = first; }
            Mesh? candidate = null;
            try
            {
                candidate = new Mesh { indexFormat = IndexFormat.UInt32,
                    name = "Impulse data pilot / " + snapshot.Id };
                candidate.vertices = expandedPositions;
                candidate.normals = expandedNormals;
                candidate.triangles = indices;
                candidate.RecalculateBounds();
                mesh = candidate;
                status = ImpulseDataPreviewStatus.Ready;
                return true;
            }
            catch (Exception failure) when (failure is ArgumentException ||
                                            failure is UnityException)
            {
                if (candidate != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(candidate);
                    else UnityEngine.Object.DestroyImmediate(candidate);
                }
                status = ImpulseDataPreviewStatus.MeshBuildFailed;
                return false;
            }
        }
    }
}
