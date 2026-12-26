#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using UnityEngine;

namespace Dvoroviki.ExpeditionEvents.Client
{
    public sealed class ExpeditionEventReaderLoad
    {
        internal ExpeditionEventReaderLoad(bool found, ExpeditionEventReaderState state)
        { Found = found; State = state; }
        public bool Found { get; }
        public ExpeditionEventReaderState State { get; }
    }

    /// <summary>Two isolated nonce-owned technical bookmarks, not an unlock or reward store.</summary>
    public sealed class ExpeditionEventReaderStore
    {
        private const string RootPrefix = "DV-EVENT-CONSUMER001-";
        private const string ManagedBackupMarker = "reader-owned-v1-";
        private const int MaxBackups = 32;
        private static readonly object Gate = new object();
        private readonly string root;
        private readonly Func<Guid> nextNonce;
        private readonly Action<string>? faultBeforePublish;

        private sealed class VerifiedBackup
        {
            public VerifiedBackup(string path, byte[] bytes, long revision)
            { Path = path; Bytes = bytes; Revision = revision; }
            public string Path { get; }
            public byte[] Bytes { get; }
            public long Revision { get; }
        }

        public ExpeditionEventReaderStore(string ownedRoot,
            Action<string>? faultHook = null, Func<Guid>? nonceFactory = null)
        {
            if (string.IsNullOrWhiteSpace(ownedRoot) || !Path.IsPathFullyQualified(ownedRoot))
                throw new ArgumentException("Qualified owned event root required.", nameof(ownedRoot));
            root = Path.GetFullPath(ownedRoot);
            string temporary = Path.GetFullPath(Application.temporaryCachePath);
            string name = Path.GetFileName(root);
            if (!root.StartsWith(temporary + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) ||
                !name.StartsWith(RootPrefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(name.Substring(RootPrefix.Length), "N", out Guid nonce) ||
                nonce == Guid.Empty || !Directory.Exists(root))
                throw new SecurityException("Only the existing nonce-owned event root may persist a bookmark.");
            VerifyNoReparse(root);
            nextNonce = nonceFactory ?? Guid.NewGuid;
            faultBeforePublish = faultHook;
        }

        public string Root => root;
        public string JournalPath(TechnicalEventSlot slot)
        {
            if (!Enum.IsDefined(typeof(TechnicalEventSlot), slot))
                throw new ArgumentOutOfRangeException(nameof(slot));
            return Path.Combine(root, "event-reader-" + slot + ".local-v1.json");
        }

        public ExpeditionEventReaderLoad Load(TechnicalEventSlot slot)
        { lock (Gate) return LoadCore(slot); }

        private ExpeditionEventReaderLoad LoadCore(TechnicalEventSlot slot)
        { return LoadCore(slot, out _, out _); }

        private ExpeditionEventReaderLoad LoadCore(TechnicalEventSlot slot,
            out VerifiedBackup[] managedBackups, out int backupCount)
        {
            string primary = JournalPath(slot);
            VerifyNoReparse(root); VerifyNoReparse(primary);
            string prefix = Path.GetFileName(primary) + ".";
            string[] temps = Directory.GetFiles(root, prefix + "*.tmp");
            if (temps.Length != 0)
                throw new InvalidDataException("Unresolved technical reader temp requires review.");
            string[] backups = Directory.GetFiles(root, prefix + "*.previous.json");
            backupCount = backups.Length;
            managedBackups = Array.Empty<VerifiedBackup>();
            if (backupCount > MaxBackups)
                throw new InvalidDataException("Technical reader backup set is unexpectedly large.");
            if (Directory.Exists(primary))
                throw new InvalidDataException("Technical reader primary path is not a file.");
            if (!File.Exists(primary))
            {
                if (backups.Length != 0)
                    throw new InvalidDataException("Reader backup exists without a primary bookmark.");
                return new ExpeditionEventReaderLoad(false, ExpeditionEventReaderState.Empty(slot));
            }
            ExpeditionEventReaderState current = ReadAt(primary, slot);
            var owned = new List<VerifiedBackup>();
            foreach (string backup in backups)
            {
                string name = Path.GetFileName(backup);
                string nonceText = name.Substring(prefix.Length,
                    name.Length - prefix.Length - ".previous.json".Length);
                bool managed = nonceText.StartsWith(ManagedBackupMarker, StringComparison.Ordinal);
                if (managed) nonceText = nonceText.Substring(ManagedBackupMarker.Length);
                if (!Guid.TryParseExact(nonceText, "N", out Guid nonce) || nonce == Guid.Empty)
                    throw new InvalidDataException("Foreign reader backup filename is not trusted.");
                ExpeditionEventReaderState previous = ReadAt(backup, slot, out byte[] backupBytes);
                if (previous.Revision >= current.Revision)
                    throw new InvalidDataException("Stale or foreign reader backup revision is not trusted.");
                if (managed) owned.Add(new VerifiedBackup(backup, backupBytes, previous.Revision));
            }
            managedBackups = owned.ToArray();
            return new ExpeditionEventReaderLoad(true, current);
        }

        public ExpeditionEventReaderState Save(ExpeditionEventReaderState proposed)
        {
            if (proposed == null) throw new ArgumentNullException(nameof(proposed));
            lock (Gate)
            {
                ExpeditionEventReaderLoad loaded = LoadCore(proposed.Slot,
                    out VerifiedBackup[] managedBackups, out int backupCount);
                if (proposed.Revision != loaded.State.Revision)
                    throw new InvalidOperationException("Stale technical reader bookmark revision.");
                if (loaded.Found && backupCount >= MaxBackups && managedBackups.Length == 0)
                    throw new InvalidDataException("No verified-owned reader backup capacity remains.");
                ExpeditionEventReaderState next = proposed.WithRevision(checked(proposed.Revision + 1));
                byte[] bytes = next.ToBytes();
                if (bytes.Length == 0 || bytes.Length > 4096)
                    throw new InvalidDataException("Technical reader bookmark size is invalid.");
                string primary = JournalPath(proposed.Slot);
                bool replacing = loaded.Found;
                byte[]? previousBytes = replacing ? File.ReadAllBytes(primary) : null;
                string backup = replacing ? UniquePath(primary, "previous.json", true) : string.Empty;
                string temp = UniquePath(primary, "tmp");
                bool createdTemp = false;
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew,
                        FileAccess.Write, FileShare.None))
                    {
                        createdTemp = true;
                        stream.Write(bytes, 0, bytes.Length);
                        faultBeforePublish?.Invoke("AfterWriteBeforeFlush");
                        stream.Flush(true);
                    }
                    if (!Same(bytes, File.ReadAllBytes(temp)) ||
                        ReadAt(temp, proposed.Slot).Revision != next.Revision)
                        throw new InvalidDataException("Flushed reader temp differs from requested bookmark.");
                    faultBeforePublish?.Invoke("AfterFlushBeforePublish");
                    VerifyNoReparse(primary);
                    if (replacing)
                    {
                        if (previousBytes == null || !File.Exists(primary) ||
                            !Same(previousBytes, File.ReadAllBytes(primary)))
                            throw new InvalidOperationException("Reader primary changed before atomic publish.");
                        VerifyNoReparse(backup);
                        if (File.Exists(backup) || Directory.Exists(backup))
                            throw new IOException("Fresh reader backup required.");
                    }
                    else if (File.Exists(primary) || Directory.Exists(primary))
                        throw new InvalidOperationException("Reader primary appeared before publish.");
                    faultBeforePublish?.Invoke("BeforeAtomicPublish");
                    if (replacing) File.Replace(temp, primary, backup);
                    else File.Move(temp, primary);
                    if (!Same(bytes, File.ReadAllBytes(primary)) ||
                        ReadAt(primary, proposed.Slot).Revision != next.Revision ||
                        replacing && (previousBytes == null || !Same(previousBytes, File.ReadAllBytes(backup))))
                        throw new InvalidDataException("Published reader bookmark or backup differs.");
                    if (replacing)
                    {
                        if (ReadAt(backup, proposed.Slot).Revision != loaded.State.Revision)
                            throw new InvalidDataException("New reader recovery copy is not valid.");
                        PruneOnlyVerifiedManagedBackups(managedBackups, proposed.Slot);
                        ExpeditionEventReaderLoad verified = LoadCore(proposed.Slot);
                        if (!verified.Found || verified.State.Revision != next.Revision)
                            throw new InvalidDataException("Reader retention did not leave a readable primary.");
                    }
                    return next;
                }
                finally
                {
                    if (createdTemp && File.Exists(temp))
                    {
                        VerifyNoReparse(temp);
                        File.Delete(temp); // Only this call's exact nonce-owned temp.
                    }
                }
            }
        }

        private static void PruneOnlyVerifiedManagedBackups(VerifiedBackup[] backups,
            TechnicalEventSlot slot)
        {
            foreach (VerifiedBackup backup in backups)
            {
                ExpeditionEventReaderState state = ReadAt(backup.Path, slot, out byte[] bytes);
                if (state.Revision != backup.Revision || !Same(bytes, backup.Bytes))
                    throw new InvalidDataException("Previously verified reader backup changed before retention.");
                File.Delete(backup.Path); // Exact prior managed path, after durable primary and new recovery copy.
            }
        }

        private string UniquePath(string primary, string suffix, bool managedBackup = false)
        {
            Guid nonce = nextNonce();
            if (nonce == Guid.Empty) throw new InvalidOperationException("Reader nonce factory returned empty.");
            string candidate = primary + "." + (managedBackup ? ManagedBackupMarker : string.Empty) +
                nonce.ToString("N") + "." + suffix;
            VerifyNoReparse(candidate);
            if (File.Exists(candidate) || Directory.Exists(candidate))
                throw new IOException("Fresh reader temp/backup path required.");
            return candidate;
        }

        private static ExpeditionEventReaderState ReadAt(string path, TechnicalEventSlot slot)
        { return ReadAt(path, slot, out _); }

        private static ExpeditionEventReaderState ReadAt(string path, TechnicalEventSlot slot,
            out byte[] bytes)
        {
            VerifyNoReparse(path);
            var file = new FileInfo(path);
            if (!file.Exists || file.Length < 2 || file.Length > 4096)
                throw new InvalidDataException("Technical reader bookmark file size is invalid.");
            bytes = File.ReadAllBytes(path);
            if (bytes.Length != file.Length)
                throw new InvalidDataException("Technical reader bookmark file changed while reading.");
            return ExpeditionEventReaderState.ReadExact(bytes, slot);
        }

        private static bool Same(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++) if (first[i] != second[i]) return false;
            return true;
        }

        private static void VerifyNoReparse(string path)
        {
            FileSystemInfo? cursor = File.Exists(path) ? (FileSystemInfo)new FileInfo(path) :
                new DirectoryInfo(path);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new SecurityException("Technical reader path crosses a reparse point.");
                cursor = cursor is DirectoryInfo directory ? directory.Parent :
                    new FileInfo(cursor.FullName).Directory;
            }
        }
    }
}
#endif
