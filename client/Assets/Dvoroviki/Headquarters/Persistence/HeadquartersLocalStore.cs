#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace Dvoroviki.Headquarters.Client
{
    public enum LocalSaveState { None, Saved, Conflict, Rejected, CompletionUnknown, ReconciliationRequired }
    public enum LocalStoreFailure
    {
        None, UnsupportedProfile, InvalidSnapshot, RevisionConflict, IoFailure,
        AtomicOperationUnavailable, ReadbackMismatch, UncommittedSnapshot,
        ReloadRequired, CleanupUnavailable
    }

    /// <summary>
    /// Trusted local I/O adapter seam for host fault tests. Paths come only from
    /// the store's trusted absolute root and fixed demo namespaces. Implementations
    /// must hold an exclusive writer lease and may not emulate replace by delete/copy.
    /// </summary>
    public interface IHeadquartersLocalFiles
    {
        void VerifyRoot(string root);
        void EnsureDirectory(string path);
        IDisposable AcquireWriter(string directory);
        bool Exists(string path);
        bool HasPending(string directory);
        byte[] Read(string path, int maximumBytes);
        void WriteNewAndFlush(string path, byte[] bytes, out bool created);
        void PromoteNew(string temporaryPath, string destinationPath);
        void Replace(string temporaryPath, string destinationPath);
        void DeleteOwnedTemporary(string path);
    }

    /// <summary>
    /// BCL host implementation. Atomicity/durability of each future mobile target
    /// still requires its own runtime proof; unsupported replace fails closed.
    /// No fallback deletes a previous snapshot. No network or PlayerPrefs.
    /// </summary>
    public sealed class SystemHeadquartersLocalFiles : IHeadquartersLocalFiles
    {
        public void VerifyRoot(string root) => Regular(root, true);
        public void EnsureDirectory(string path)
        {
            Regular(Path.GetDirectoryName(path) ?? throw new IOException("Missing parent."), true);
            if (!Exists(path)) Directory.CreateDirectory(path);
            Regular(path, true);
        }
        public IDisposable AcquireWriter(string directory)
        {
            Regular(directory, true);
            string path = Path.Combine(directory, "writer.lock");
            if (Exists(path)) Regular(path, false);
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        public bool Exists(string path)
        {
            try { _ = File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
        public bool HasPending(string directory)
        {
            Regular(directory, true);
            using (IEnumerator<string> files = Directory.EnumerateFileSystemEntries(directory, "pending-*.json").GetEnumerator())
                return files.MoveNext();
        }
        public byte[] Read(string path, int maximumBytes)
        {
            Regular(path, false);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > maximumBytes) throw new IOException("Snapshot exceeds local I/O bound.");
                var bytes = new byte[checked((int)stream.Length)];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new IOException("Incomplete snapshot read.");
                    offset += count;
                }
                if (stream.ReadByte() != -1) throw new IOException("Snapshot changed during read.");
                return bytes;
            }
        }
        public void WriteNewAndFlush(string path, byte[] bytes, out bool created)
        {
            created = false;
            Regular(Path.GetDirectoryName(path) ?? throw new IOException("Missing parent."), true);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }
        public void PromoteNew(string temporaryPath, string destinationPath)
        {
            Regular(temporaryPath, false);
            // Same-directory Move does not replace a destination that appeared meanwhile.
            File.Move(temporaryPath, destinationPath);
        }
        public void Replace(string temporaryPath, string destinationPath)
        {
            Regular(temporaryPath, false); Regular(destinationPath, false);
            File.Replace(temporaryPath, destinationPath, null);
        }
        public void DeleteOwnedTemporary(string path)
        {
            if (!Exists(path)) return;
            Regular(path, false); File.Delete(path);
        }
        private static void Regular(string path, bool directory)
        {
            string full = Path.GetFullPath(path);
            FileAttributes attributes = File.GetAttributes(full);
            if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                ((attributes & FileAttributes.Directory) != 0) != directory)
                throw new IOException("Expected a regular local path.");
            DirectoryInfo? parent = directory ? new DirectoryInfo(full).Parent : new FileInfo(full).Directory;
            while (parent != null)
            {
                FileAttributes ancestor = File.GetAttributes(parent.FullName);
                if ((ancestor & FileAttributes.ReparsePoint) != 0 || (ancestor & FileAttributes.Directory) == 0)
                    throw new IOException("Reparse ancestor is not a local demo root.");
                parent = parent.Parent;
            }
        }
    }

    /// <summary>
    /// One local writer per profile (exclusive file lease, nonblocking acquisition).
    /// Root is supplied by trusted composition, never by profile text or UI input.
    /// A future Unity adapter supplies Application.persistentDataPath. Local saves
    /// remain synthetic and are not server or cross-device authority.
    /// </summary>
    public sealed class HeadquartersLocalStore : IHeadquartersStore
    {
        private const string SnapshotName = "snapshot-v2.json";
        private readonly string root;
        private readonly SyntheticProfileProvider profiles;
        private readonly HeadquartersLocalCodec codec;
        private readonly IHeadquartersLocalFiles files;
        private readonly object gate = new object();
        private readonly HashSet<ProfileId> requiresReload = new HashSet<ProfileId>();

        public HeadquartersLocalStore(string root, SyntheticProfileProvider profiles,
            HeadquartersLocalCodec codec, IHeadquartersLocalFiles? files = null)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
                throw new ArgumentException("A trusted absolute demo root is required.", nameof(root));
            this.root = Path.GetFullPath(root);
            this.profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            this.codec = codec ?? throw new ArgumentNullException(nameof(codec));
            this.files = files ?? new SystemHeadquartersLocalFiles();
            this.files.VerifyRoot(this.root);
        }

        public LocalSaveState LastSaveState { get; private set; }
        public LocalStoreFailure LastFailure { get; private set; }

        public StoreLoadResult Load(ProfileId profileId)
        {
            lock (gate)
            {
                LastFailure = LocalStoreFailure.None;
                if (!profiles.TryGet(profileId, out SyntheticProfile? profile))
                {
                    LastFailure = LocalStoreFailure.UnsupportedProfile;
                    return StoreLoadResult.Failure();
                }
                try
                {
                    string directory = DirectoryFor(profile!);
                    files.VerifyRoot(root); files.EnsureDirectory(directory);
                    using (files.AcquireWriter(directory))
                    {
                        StoreLoadResult result = ReadCurrent(profileId, directory);
                        if (result.Status == StoreLoadStatus.Found || result.Status == StoreLoadStatus.NotFound)
                            requiresReload.Remove(profileId);
                        return result;
                    }
                }
                catch (Exception error) when (IsIo(error))
                {
                    LastFailure = LocalStoreFailure.IoFailure;
                    return StoreLoadResult.Failure();
                }
            }
        }

        public StoreSaveStatus TrySave(ProfileId profileId, HeadquartersSnapshot candidate, long expectedRevision)
        {
            lock (gate)
            {
                LastSaveState = LocalSaveState.Rejected; LastFailure = LocalStoreFailure.None;
                if (!profiles.TryGet(profileId, out SyntheticProfile? profile))
                    return Reject(LocalStoreFailure.UnsupportedProfile);
                if (requiresReload.Contains(profileId))
                {
                    LastSaveState = LocalSaveState.ReconciliationRequired;
                    return Reject(LocalStoreFailure.ReloadRequired);
                }
                if (!codec.TryEncode(profileId, candidate, out byte[] bytes, out _))
                    return Reject(LocalStoreFailure.InvalidSnapshot);
                if (expectedRevision < 0 || expectedRevision == long.MaxValue || candidate.Revision != expectedRevision + 1)
                    return Conflict(profileId);

                bool created = false;
                bool promotionAttempted = false;
                string? temporary = null;
                try
                {
                    string directory = DirectoryFor(profile!);
                    files.VerifyRoot(root); files.EnsureDirectory(directory);
                    using (files.AcquireWriter(directory))
                    {
                        StoreLoadResult current = ReadCurrent(profileId, directory);
                        if (current.Status == StoreLoadStatus.Corrupt || current.Status == StoreLoadStatus.Failure)
                            return StoreSaveStatus.Failure;
                        long actualRevision = current.Snapshot?.Revision ?? 0;
                        if (actualRevision != expectedRevision) return Conflict(profileId);
                        temporary = Path.Combine(directory, "pending-" + Guid.NewGuid().ToString("N") + ".json");
                        files.WriteNewAndFlush(temporary, bytes, out created);
                        if (!Verified(profileId, files.Read(temporary, HeadquartersLocalCodec.MaximumBytes), bytes))
                            return Reject(LocalStoreFailure.ReadbackMismatch);

                        string destination = Path.Combine(directory, SnapshotName);
                        promotionAttempted = true;
                        if (current.Status == StoreLoadStatus.NotFound) files.PromoteNew(temporary, destination);
                        else files.Replace(temporary, destination);
                        if (!Verified(profileId, files.Read(destination, HeadquartersLocalCodec.MaximumBytes), bytes))
                        {
                            requiresReload.Add(profileId);
                            LastSaveState = LocalSaveState.CompletionUnknown;
                            return Reject(LocalStoreFailure.ReadbackMismatch);
                        }
                        LastSaveState = LocalSaveState.Saved;
                        return StoreSaveStatus.Saved;
                    }
                }
                catch (Exception error) when (IsIo(error))
                {
                    requiresReload.Add(profileId);
                    LastSaveState = promotionAttempted ? LocalSaveState.CompletionUnknown : LocalSaveState.Rejected;
                    LastFailure = error is NotSupportedException ? LocalStoreFailure.AtomicOperationUnavailable : LocalStoreFailure.IoFailure;
                    return StoreSaveStatus.Failure;
                }
                finally
                {
                    // Only this invocation's successfully CreateNew-owned temp may be removed.
                    // Once promotion was attempted its outcome is reconciled by strict reload.
                    if (created && !promotionAttempted && temporary != null)
                    {
                        try { files.DeleteOwnedTemporary(temporary); }
                        catch (Exception error) when (IsIo(error)) { LastFailure = LocalStoreFailure.CleanupUnavailable; }
                    }
                }
            }
        }

        private StoreLoadResult ReadCurrent(ProfileId profileId, string directory)
        {
            string path = Path.Combine(directory, SnapshotName);
            if (!files.Exists(path))
            {
                // Interrupted first save is not an empty profile and cannot mint another hero.
                if (files.HasPending(directory))
                {
                    LastFailure = LocalStoreFailure.UncommittedSnapshot;
                    return StoreLoadResult.Failure();
                }
                return StoreLoadResult.NotFound();
            }
            if (!codec.TryDecode(profileId, files.Read(path, HeadquartersLocalCodec.MaximumBytes), out HeadquartersSnapshot? snapshot, out _))
            {
                LastFailure = LocalStoreFailure.InvalidSnapshot;
                return StoreLoadResult.Corrupt();
            }
            return StoreLoadResult.Found(snapshot!);
        }

        private bool Verified(ProfileId profileId, byte[] actual, byte[] expected)
        {
            if (actual.Length != expected.Length) return false;
            for (int index = 0; index < expected.Length; index++) if (actual[index] != expected[index]) return false;
            return codec.TryDecode(profileId, actual, out _, out _);
        }
        private string DirectoryFor(SyntheticProfile profile) => Path.Combine(root, profile.StorageNamespace);
        private StoreSaveStatus Conflict(ProfileId profileId)
        {
            requiresReload.Add(profileId); LastSaveState = LocalSaveState.Conflict;
            LastFailure = LocalStoreFailure.RevisionConflict; return StoreSaveStatus.Conflict;
        }
        private StoreSaveStatus Reject(LocalStoreFailure failure)
        {
            LastFailure = failure; return StoreSaveStatus.Failure;
        }
        private static bool IsIo(Exception error) => error is IOException || error is UnauthorizedAccessException ||
            error is NotSupportedException || error is SecurityException;
    }
}
