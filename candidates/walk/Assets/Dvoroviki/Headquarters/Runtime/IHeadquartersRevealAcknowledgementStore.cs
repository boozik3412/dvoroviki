#nullable enable
using System;

namespace Dvoroviki.Headquarters.Client
{
    public enum RevealAcknowledgementStatus
    {
        Missing, Confirmed, Orphaned, Corrupt, Failure
    }

    public enum RevealAcknowledgementWriteStatus
    {
        Confirmed, Failure
    }

    /// <summary>UI-only first-reveal marker; never changes domain bond, revision or ledger.</summary>
    public interface IHeadquartersRevealAcknowledgementStore
    {
        RevealAcknowledgementStatus Read(SyntheticProfile profile, HeadquartersSnapshot? snapshot);
        RevealAcknowledgementWriteStatus Confirm(SyntheticProfile profile, HeadquartersSnapshot snapshot);
    }

    /// <summary>Scoped I/O seam for deterministic acknowledgement fault tests.</summary>
    public interface IHeadquartersRevealFiles
    {
        void EnsureDirectory(string path);
        IDisposable AcquireWriter(string directory, string lockPath);
        bool Exists(string path);
        byte[] Read(string path, int maximumBytes);
        void WriteNewAndFlush(string path, byte[] bytes, out bool created);
        void PromoteNew(string temporaryPath, string destinationPath);
        void DeleteOwnedTemporary(string path);
    }
}
