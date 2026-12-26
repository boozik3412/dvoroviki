#nullable enable
using System;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(
    "Dvoroviki.ImpulseMotion.EditorTests")]
#endif

namespace Dvoroviki.ImpulseMotion
{
    /// <summary>
    /// Explicit technical preview only. No scene auto-start, interpolation or 120→1 loop.
    /// Owns one reader and at most two alternating Meshes; only an inactive,
    /// fully rebuilt Mesh can become the displayed frame.
    /// </summary>
    public sealed class ImpulseMotionPreviewHost : IDisposable
    {
        private static readonly double[] AcceptedBasis = {
            -0.9929071134682557d, 0.11889265757030125d, 8.680270301030823e-08d, 0d,
            8.742278367890288e-08d, 6.5914189660868605e-15d, 0.9999999999999962d, 0d,
            -0.11889265757030078d, -0.9929071134682594d, 1.0393933622725033e-08d, 0d,
            0d, 0d, 0d, 1d
        }; // Pinned accepted native→Unity basis, SHA256 7e1ddd8577fb80d466b5b06bdf01bf5f4f8d666470f461c2dfc0c162b2e33305.
        private readonly Matrix4x4 basis;
        private ImpulseMotionReader? reader;
        private Mesh? mesh;
        private Mesh? spare;
        private int[]? cornerMap,triangleScratch;
        private Vector3[]? vertexScratch,normalScratch;
        private int currentOrdinal=-1;
        private double elapsedSeconds;
        private bool disposed;
#if UNITY_EDITOR
        private bool failNextMeshCommitForTest;
        internal int DecodedOrdinalForTest => reader?.CurrentFrame?.Ordinal ?? -1;
        internal int LastDecodedRecordsForTest => reader?.LastDecodedRecords ?? -1;
        internal int OwnedMeshCountForProfile => (mesh==null ? 0 : 1)+(spare==null ? 0 : 1);
        internal long ScratchBytesForProfile =>
            (long)(cornerMap?.Length ?? 0)*sizeof(int)+
            (long)(vertexScratch?.Length ?? 0)*12+
            (long)(normalScratch?.Length ?? 0)*12+
            (long)(triangleScratch?.Length ?? 0)*sizeof(int);
        internal void InjectMeshCommitFailureOnceForTest()
        {
            if (disposed) throw new ObjectDisposedException(nameof(ImpulseMotionPreviewHost));
            failNextMeshCommitForTest=true;
        }
#endif

        public ImpulseMotionPreviewHost()
        {
            var basisBytes=new byte[AcceptedBasis.Length*sizeof(double)];
            for (int i=0;i<AcceptedBasis.Length;i++)
            {
                byte[] encoded=BitConverter.GetBytes(AcceptedBasis[i]);
                if (!BitConverter.IsLittleEndian) Array.Reverse(encoded);
                Buffer.BlockCopy(encoded,0,basisBytes,i*sizeof(double),sizeof(double));
            }
            using (var sha=SHA256.Create())
            {
                string pin=BitConverter.ToString(sha.ComputeHash(basisBytes))
                    .Replace("-","").ToLowerInvariant();
                if (pin!="7e1ddd8577fb80d466b5b06bdf01bf5f4f8d666470f461c2dfc0c162b2e33305")
                    throw new InvalidOperationException("Accepted basis SHA drift.");
            }
            var candidate=new Matrix4x4();
            for (int row=0;row<4;row++)
                for (int column=0;column<4;column++)
                    candidate[row,column]=(float)AcceptedBasis[row*4+column];
            basis=candidate;
            if (Math.Abs(basis.determinant+1f)>1e-3f)
                throw new InvalidOperationException("Accepted reflected basis drift.");
        }
        public Mesh? CurrentMesh => mesh;
        public int CurrentOrdinal => currentOrdinal;
        public bool IsAtLastFrame => currentOrdinal==119;
        public double ElapsedSeconds => elapsedSeconds;

        public bool TryAttach(string containerPath,ImpulseMotionExpectedPin pin,
            out ImpulseMotionError error)
        {
            error=ImpulseMotionError.None;
            if (disposed) { error=ImpulseMotionError.Disposed; return false; }
            if (!ImpulseMotionReader.TryOpen(containerPath,pin,
                    out ImpulseMotionReader? candidate,out error)) return false;
            Mesh? first=null;
            Mesh? nextSpare=null;
            try
            {
                if (!candidate!.ConsecutiveFrames || candidate.FrameCount!=120)
                { error=ImpulseMotionError.NotConsecutiveTimeline; return false; }
                if (!candidate.TrySeek(0,out ImpulseMotionFrame? frame,out error)) return false;
                if (frame!.Label.Frame!=1 || frame.Label.Subframe!=0d ||
                    frame.Label.Action!="Impulse_Idle003_Sequence")
                { error=ImpulseMotionError.NotConsecutiveTimeline; return false; }
                int[] candidateMap=candidate.CornerVertexIndices;
                if (!TryBuild(frame,candidateMap,basis,
                        out first,out error)) return false;
                nextSpare=new Mesh { indexFormat=IndexFormat.UInt32,
                    name="Impulse motion inactive preview mesh" };
                ImpulseMotionReader? oldReader=reader;
                Mesh? oldMesh=mesh;
                Mesh? oldSpare=spare;
                reader=candidate; mesh=first; spare=nextSpare;
                cornerMap=candidateMap; vertexScratch=null; normalScratch=null;
                triangleScratch=null; currentOrdinal=0; elapsedSeconds=0d;
#if UNITY_EDITOR
                failNextMeshCommitForTest=false;
#endif
                candidate=null; first=null; nextSpare=null;
                Release(oldMesh); Release(oldSpare); oldReader?.Dispose();
                return true;
            }
            catch (Exception failure) when (failure is ArgumentException ||
                                            failure is UnityException)
            { error=ImpulseMotionError.FrameReference; return false; }
            finally { Release(first); Release(nextSpare); candidate?.Dispose(); }
        }

        public bool TrySetTime(double seconds,out ImpulseMotionError error)
        {
            error=ImpulseMotionError.None;
            if (disposed) { error=ImpulseMotionError.Disposed; return false; }
            if (reader==null) { error=ImpulseMotionError.InvalidArgument; return false; }
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds<0d)
            { error=ImpulseMotionError.SeekOutOfRange; return false; }
            int ordinal=seconds>=119d/30d ? 119 : (int)Math.Floor(seconds*30d);
            if (ordinal==currentOrdinal) { elapsedSeconds=seconds; return true; }
            ImpulseMotionFrame? frame;
            bool decoded=ordinal==currentOrdinal+1 &&
                reader.CurrentFrame?.Ordinal==currentOrdinal ?
                reader.TryAdvanceOne(out frame,out error) :
                reader.TrySeek(ordinal,out frame,out error);
            if (!decoded) return false;
            if (frame!.Label.Frame!=ordinal+1 || frame.Label.Subframe!=0d ||
                frame.Label.Action!="Impulse_Idle003_Sequence")
            { error=ImpulseMotionError.NotConsecutiveTimeline; return false; }
            if (cornerMap==null || spare==null)
            { error=ImpulseMotionError.FrameReference; return false; }
#if UNITY_EDITOR
            long expandPhase=ImpulseMotionProfileProbe.Start();
#endif
            if (!TryExpand(frame,cornerMap,basis,ref vertexScratch,
                    ref normalScratch,ref triangleScratch,out error)) return false;
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.ExpandBasis,expandPhase);
#endif
#if UNITY_EDITOR
            // Exact QA witness: data was decoded and expanded, but the inactive
            // Mesh has not been changed or published. One-shot and absent in Player.
            if (failNextMeshCommitForTest)
            { failNextMeshCommitForTest=false;
              error=ImpulseMotionError.FrameReference; return false; }
#endif
            try
            {
#if UNITY_EDITOR
                long meshPhase=ImpulseMotionProfileProbe.Start();
#endif
                spare.Clear(); spare.indexFormat=IndexFormat.UInt32;
                spare.vertices=vertexScratch!;
                spare.normals=normalScratch!;
                spare.triangles=triangleScratch!;
                spare.RecalculateBounds();
#if UNITY_EDITOR
                ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.MeshSettersBounds,meshPhase);
#endif
                Mesh? previous=mesh;
                mesh=spare; spare=previous;
                currentOrdinal=ordinal; elapsedSeconds=seconds;
                return true;
            }
            catch (Exception failure) when (failure is ArgumentException ||
                                            failure is UnityException)
            {
                try { spare?.Clear(); }
                catch (Exception cleanup) when (cleanup is ArgumentException ||
                                                cleanup is UnityException) { }
                error=ImpulseMotionError.FrameReference; return false;
            }
        }

        public bool TryAdvance(double deltaSeconds,out ImpulseMotionError error)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) ||
                deltaSeconds<0d || double.IsInfinity(elapsedSeconds+deltaSeconds))
            { error=ImpulseMotionError.SeekOutOfRange; return false; }
            return TrySetTime(elapsedSeconds+deltaSeconds,out error);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed=true; Release(mesh); Release(spare);
            mesh=null; spare=null; cornerMap=null;
            vertexScratch=null; normalScratch=null; triangleScratch=null;
#if UNITY_EDITOR
            failNextMeshCommitForTest=false;
#endif
            reader?.Dispose(); reader=null; currentOrdinal=-1;
        }

        private static bool TryBuild(ImpulseMotionFrame frame,int[] cornerVertices,
            Matrix4x4 basis,out Mesh? output,out ImpulseMotionError error)
        {
            output=null; error=ImpulseMotionError.None;
            Vector3[]? vertices=null,cornerNormals=null;
            int[]? indices=null;
#if UNITY_EDITOR
            long expandPhase=ImpulseMotionProfileProbe.Start();
#endif
            if (!TryExpand(frame,cornerVertices,basis,ref vertices,
                    ref cornerNormals,ref indices,out error)) return false;
#if UNITY_EDITOR
            ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.ExpandBasis,expandPhase);
#endif
            Mesh? candidate=null;
            try
            {
#if UNITY_EDITOR
                long meshPhase=ImpulseMotionProfileProbe.Start();
#endif
                candidate=new Mesh { indexFormat=IndexFormat.UInt32,
                    name="Impulse motion data frame "+frame.Ordinal };
                candidate.vertices=vertices!;
                candidate.normals=cornerNormals!; // No normal recomputation.
                candidate.triangles=indices!;
                candidate.RecalculateBounds();
#if UNITY_EDITOR
                ImpulseMotionProfileProbe.Add(ImpulseMotionProfileProbe.MeshSettersBounds,meshPhase);
#endif
                output=candidate; return true;
            }
            catch (Exception failure) when (failure is ArgumentException ||
                                            failure is UnityException)
            { Release(candidate); error=ImpulseMotionError.FrameReference; return false; }
        }
        private static bool TryExpand(ImpulseMotionFrame frame,int[] cornerVertices,
            Matrix4x4 basis,ref Vector3[]? vertices,ref Vector3[]? cornerNormals,
            ref int[]? indices,out ImpulseMotionError error)
        {
            error=ImpulseMotionError.None;
            byte[] positions=frame.OwnedPositions;
            byte[] normals=frame.OwnedNormals;
            byte[] triangles=frame.OwnedTriangles;
            if (cornerVertices.Length==0 || positions.Length==0 || positions.Length%12!=0 ||
                normals.Length!=(long)cornerVertices.Length*12 ||
                triangles.Length==0 || triangles.Length%12!=0)
            { error=ImpulseMotionError.FrameReference; return false; }
            if (vertices==null || vertices.Length!=cornerVertices.Length)
                vertices=new Vector3[cornerVertices.Length];
            if (cornerNormals==null || cornerNormals.Length!=cornerVertices.Length)
                cornerNormals=new Vector3[cornerVertices.Length];
            if (indices==null || indices.Length!=triangles.Length/4)
                indices=new int[triangles.Length/4];
            Matrix4x4 normalBasis=basis.inverse.transpose;
            for (int corner=0;corner<cornerVertices.Length;corner++)
            {
                int vertex=cornerVertices[corner];
                if (vertex<0 || (long)(vertex+1)*12>positions.Length)
                { error=ImpulseMotionError.IndexOutOfRange; return false; }
                Vector3 rawPosition=Float3(positions,vertex*12);
                Vector3 rawNormal=Float3(normals,corner*12);
                vertices[corner]=basis.MultiplyPoint3x4(rawPosition);
                cornerNormals[corner]=normalBasis.MultiplyVector(rawNormal);
            }
            for (int i=0;i<indices.Length;i++)
            {
                uint value=UInt32(triangles,i*4);
                if (value>=cornerVertices.Length)
                { error=ImpulseMotionError.IndexOutOfRange; return false; }
                indices[i]=(int)value;
            }
            if (basis.determinant<0f)
                for (int i=0;i<indices.Length;i+=3)
                { int second=indices[i+1]; indices[i+1]=indices[i+2]; indices[i+2]=second; }
            return true;
        }
        private static Vector3 Float3(byte[] value,int start) => new Vector3(
            BitConverter.ToSingle(value,start),BitConverter.ToSingle(value,start+4),
            BitConverter.ToSingle(value,start+8));
        private static uint UInt32(byte[] value,int start) =>
            (uint)value[start] | (uint)value[start+1]<<8 |
            (uint)value[start+2]<<16 | (uint)value[start+3]<<24;
        private static void Release(Mesh? value)
        {
            if (value==null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
