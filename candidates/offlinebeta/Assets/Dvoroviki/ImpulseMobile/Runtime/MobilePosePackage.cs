#nullable enable
using System;
using System.IO;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    public enum MobileLoadFailure
    {
        InvalidArgument,
        UnsafePath,
        MissingFile,
        FileSize,
        HashMismatch,
        ManifestInvalid,
        SchemaMismatch,
        InvalidHierarchy,
        NonFinite,
        InvalidMatrix,
        InvalidMask,
        IoFailure
    }

    public sealed class MobilePackageException : IOException
    {
        public MobilePackageException(MobileLoadFailure code) : base(code.ToString())
        {
            Code = code;
        }

        public MobileLoadFailure Code { get; }
    }

    public sealed class MobilePosePackage
    {
        private readonly string[] boneNames;
        private readonly int[] parents;
        private readonly Matrix4x4[] poseGlobal;
        private readonly Matrix4x4[] restGlobal;
        private readonly Matrix4x4[] inverseRest;
        private readonly Matrix4x4[] rootWorld;
        private readonly byte[] protectedMask;

        internal MobilePosePackage(string[] boneNames, int[] parents,
            Matrix4x4[] poseGlobal, Matrix4x4[] restGlobal, Matrix4x4[] rootWorld,
            Matrix4x4 rigBindWorld, Matrix4x4 coordinateBasis, byte[] protectedMask)
        {
            this.boneNames = boneNames;
            this.parents = parents;
            this.poseGlobal = poseGlobal;
            this.restGlobal = restGlobal;
            this.rootWorld = rootWorld;
            this.protectedMask = protectedMask;
            RigBindWorld = rigBindWorld;
            CoordinateBasis = coordinateBasis;
            inverseRest = new Matrix4x4[restGlobal.Length];
            for (int index = 0; index < restGlobal.Length; index++)
                inverseRest[index] = restGlobal[index].inverse;
        }

        public int FrameCount => rootWorld.Length;
        public int BoneCount => boneNames.Length;
        public int SourceVertexCount => protectedMask.Length;
        public Matrix4x4 RigBindWorld { get; }
        public Matrix4x4 CoordinateBasis { get; }

        public string BoneName(int index) => boneNames[Checked(index, boneNames.Length)];
        public int ParentIndex(int index) => parents[Checked(index, parents.Length)];
        public byte ProtectedBits(int sourceVertexId) =>
            protectedMask[Checked(sourceVertexId, protectedMask.Length)];
        public Matrix4x4 RootWorld(int ordinal) => rootWorld[Checked(ordinal, FrameCount)];
        public Matrix4x4 RestGlobal(int bone) => restGlobal[Checked(bone, BoneCount)];

        public void CopyGlobalPose(int ordinal, Matrix4x4[] target)
        {
            int start = Checked(ordinal, FrameCount) * BoneCount;
            ValidateTarget(target);
            Array.Copy(poseGlobal, start, target, 0, BoneCount);
        }

        public void CopyRigPalette(int ordinal, Matrix4x4[] target)
        {
            int start = Checked(ordinal, FrameCount) * BoneCount;
            ValidateTarget(target);
            for (int bone = 0; bone < BoneCount; bone++)
                target[bone] = poseGlobal[start + bone] * inverseRest[bone];
        }

        public byte[] CopyProtectedMask() => (byte[])protectedMask.Clone();

        private void ValidateTarget(Matrix4x4[] target)
        {
            if (target == null || target.Length < BoneCount)
                throw new ArgumentException("A full caller-owned matrix buffer is required.", nameof(target));
        }

        private static int Checked(int index, int count)
        {
            if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
            return index;
        }
    }

    public sealed class MobilePoseCursor : IDisposable
    {
        private readonly MobilePosePackage package;
        private bool disposed;

        public MobilePoseCursor(MobilePosePackage package)
        {
            this.package = package ?? throw new ArgumentNullException(nameof(package));
        }

        public int Ordinal { get; private set; }

        public bool TrySeek(int ordinal, Matrix4x4[] palette)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MobilePoseCursor));
            if ((uint)ordinal >= (uint)package.FrameCount) return false;
            package.CopyRigPalette(ordinal, palette);
            Ordinal = ordinal;
            return true;
        }

        public void Dispose() => disposed = true;
    }
}
