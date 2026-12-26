#nullable enable
using System;
using System.IO;
using System.Security;
using System.Text;

namespace Dvoroviki.Headquarters.Client
{
    /// <summary>
    /// An independent UI marker within a trusted synthetic profile directory.
    /// The one canonical record is intentionally stricter than a general JSON parser.
    /// It is not a second Headquarters snapshot or an authorization credential.
    /// </summary>
    public sealed class HeadquartersRevealAcknowledgementStore : IHeadquartersRevealAcknowledgementStore
    {
        public const string RecordName = "reveal-ack-v1.json";
        public const string LockName = "reveal-ack-v1.writer.lock";
        public const string TemporaryPrefix = "reveal-ack-v1-tmp-";
        private const int MaximumBytes = 512;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string root;
        private readonly SyntheticProfileProvider profiles;
        private readonly IHeadquartersRevealFiles files;

        public HeadquartersRevealAcknowledgementStore(string absoluteRoot,
            SyntheticProfileProvider profiles, IHeadquartersRevealFiles? files = null)
        {
            if (string.IsNullOrWhiteSpace(absoluteRoot) || !Path.IsPathFullyQualified(absoluteRoot))
                throw new ArgumentException("A trusted absolute synthetic root is required.", nameof(absoluteRoot));
            root = Path.GetFullPath(absoluteRoot);
            this.profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            this.files = files ?? new SystemHeadquartersRevealFiles();
            VerifyPath(root);
        }

        public RevealAcknowledgementStatus Read(SyntheticProfile profile, HeadquartersSnapshot? snapshot)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (!Known(profile)) return RevealAcknowledgementStatus.Corrupt;
            if (snapshot != null && !Matches(profile, snapshot)) return RevealAcknowledgementStatus.Corrupt;
            try
            {
                string directory = DirectoryFor(profile);
                EnsureDirectory(directory);
                string record = OwnedPath(directory, RecordName);
                string writerLock = OwnedPath(directory, LockName);
                using (files.AcquireWriter(directory, writerLock))
                {
                    if (!files.Exists(record)) return RevealAcknowledgementStatus.Missing;
                    if (snapshot == null) return RevealAcknowledgementStatus.Orphaned;
                    return Equal(files.Read(record, MaximumBytes), Canonical(profile))
                        ? RevealAcknowledgementStatus.Confirmed : RevealAcknowledgementStatus.Corrupt;
                }
            }
            catch (Exception error) when (IsIo(error)) { return RevealAcknowledgementStatus.Failure; }
        }

        public RevealAcknowledgementWriteStatus Confirm(SyntheticProfile profile, HeadquartersSnapshot snapshot)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (!Known(profile) || !Matches(profile, snapshot)) return RevealAcknowledgementWriteStatus.Failure;
            string? temporary = null;
            bool created = false;
            bool promotionAttempted = false;
            try
            {
                string directory = DirectoryFor(profile);
                EnsureDirectory(directory);
                string record = OwnedPath(directory, RecordName);
                string writerLock = OwnedPath(directory, LockName);
                byte[] expected = Canonical(profile);
                using (files.AcquireWriter(directory, writerLock))
                {
                    if (files.Exists(record))
                    {
                        // Idempotent acknowledgement; a corrupt/foreign marker never resets.
                        return Equal(files.Read(record, MaximumBytes), expected)
                            ? RevealAcknowledgementWriteStatus.Confirmed : RevealAcknowledgementWriteStatus.Failure;
                    }
                    temporary = OwnedPath(directory, TemporaryPrefix + Guid.NewGuid().ToString("N") + ".json");
                    files.WriteNewAndFlush(temporary, expected, out created);
                    if (!Equal(files.Read(temporary, MaximumBytes), expected))
                        return RevealAcknowledgementWriteStatus.Failure;
                    promotionAttempted = true;
                    files.PromoteNew(temporary, record); // File.Move does not overwrite a raced destination.
                    return Equal(files.Read(record, MaximumBytes), expected)
                        ? RevealAcknowledgementWriteStatus.Confirmed : RevealAcknowledgementWriteStatus.Failure;
                }
            }
            catch (Exception error) when (IsIo(error)) { return RevealAcknowledgementWriteStatus.Failure; }
            finally
            {
                // Never remove a file after promotion may have occurred. On retry, Read
                // reconciles the record before any second write.
                if (created && !promotionAttempted && temporary != null)
                {
                    try { files.DeleteOwnedTemporary(temporary); }
                    catch (Exception error) when (IsIo(error)) { /* fail closed: the result was already failure */ }
                }
            }
        }

        private bool Known(SyntheticProfile profile) =>
            profiles.TryGet(profile.ProfileId, out SyntheticProfile? trusted) &&
            trusted != null && trusted.StorageNamespace == profile.StorageNamespace &&
            trusted.Assignment.AssignmentId == profile.Assignment.AssignmentId &&
            trusted.Assignment.HeroId == profile.Assignment.HeroId;

        private static bool Matches(SyntheticProfile profile, HeadquartersSnapshot snapshot) =>
            snapshot.SchemaVersion == HeadquartersSnapshot.CurrentSchemaVersion && snapshot.ProfileId == profile.ProfileId &&
            snapshot.AssignmentId == profile.Assignment.AssignmentId &&
            snapshot.HeroId == profile.Assignment.HeroId;

        private static byte[] Canonical(SyntheticProfile profile)
        {
            // IDs come only from the closed provider, not text typed into the view.
            string profileId = SafeId(profile.ProfileId.Value);
            string assignmentId = SafeId(profile.Assignment.AssignmentId.Value);
            string heroId = SafeId(profile.Assignment.HeroId.Value);
            return Utf8.GetBytes("{\"schema_version\":1,\"profile_id\":\"" + profileId +
                "\",\"assignment_id\":\"" + assignmentId + "\",\"hero_id\":\"" + heroId + "\"}");
        }

        private static string SafeId(string value)
        {
            if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("Undefined fixture identity.");
            foreach (char c in value)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                      (c >= '0' && c <= '9') || c == '-'))
                    throw new InvalidOperationException("Unexpected fixture identity character.");
            return value;
        }

        private string DirectoryFor(SyntheticProfile profile) => OwnedPath(root, profile.StorageNamespace);
        private void EnsureDirectory(string directory)
        {
            VerifyPath(root); VerifyPath(directory);
            files.EnsureDirectory(root); files.EnsureDirectory(directory);
            VerifyPath(root); VerifyPath(directory);
        }

        private static string OwnedPath(string directory, string name)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '/', '\\' }) >= 0 || name == "." || name == "..")
                throw new InvalidOperationException("Invalid owned acknowledgement name.");
            string fullDirectory = Path.GetFullPath(directory);
            string full = Path.GetFullPath(Path.Combine(fullDirectory, name));
            string prefix = fullDirectory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? fullDirectory : fullDirectory + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Acknowledgement path escapes its trusted directory.");
            VerifyPath(full);
            return full;
        }

        internal static void VerifyPath(string path)
        {
            string full = Path.GetFullPath(path);
            FileSystemInfo? current = Directory.Exists(full)
                ? (FileSystemInfo)new DirectoryInfo(full) : new FileInfo(full);
            while (current != null)
            {
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse path is not a local acknowledgement target.");
                current = current is DirectoryInfo directory ? directory.Parent : ((FileInfo)current).Directory;
            }
        }

        private static bool Equal(byte[] actual, byte[] expected)
        {
            if (actual.Length != expected.Length) return false;
            for (int i = 0; i < actual.Length; i++) if (actual[i] != expected[i]) return false;
            return true;
        }

        private static bool IsIo(Exception error) => error is IOException ||
            error is UnauthorizedAccessException || error is SecurityException || error is NotSupportedException;
    }

    internal sealed class SystemHeadquartersRevealFiles : IHeadquartersRevealFiles
    {
        public void EnsureDirectory(string path)
        {
            HeadquartersRevealAcknowledgementStore.VerifyPath(path); Directory.CreateDirectory(path);
            HeadquartersRevealAcknowledgementStore.VerifyPath(path);
        }
        public IDisposable AcquireWriter(string directory, string lockPath)
        {
            HeadquartersRevealAcknowledgementStore.VerifyPath(directory);
            HeadquartersRevealAcknowledgementStore.VerifyPath(lockPath);
            return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        public bool Exists(string path)
        {
            HeadquartersRevealAcknowledgementStore.VerifyPath(path);
            try { _ = File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
        public byte[] Read(string path, int maximumBytes)
        {
            HeadquartersRevealAcknowledgementStore.VerifyPath(path);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > maximumBytes) throw new IOException("Reveal marker exceeds size bound.");
                byte[] bytes = new byte[checked((int)stream.Length)];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int read = stream.Read(bytes, offset, bytes.Length - offset);
                    if (read == 0) throw new IOException("Partial reveal marker read.");
                    offset += read;
                }
                if (stream.ReadByte() != -1) throw new IOException("Reveal marker changed during read.");
                return bytes;
            }
        }
        public void WriteNewAndFlush(string path, byte[] bytes, out bool created)
        {
            created = false; HeadquartersRevealAcknowledgementStore.VerifyPath(path);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
            }
        }
        public void PromoteNew(string temporaryPath, string destinationPath)
        {
            HeadquartersRevealAcknowledgementStore.VerifyPath(temporaryPath);
            HeadquartersRevealAcknowledgementStore.VerifyPath(destinationPath);
            File.Move(temporaryPath, destinationPath);
        }
        public void DeleteOwnedTemporary(string path)
        {
            HeadquartersRevealAcknowledgementStore.VerifyPath(path); File.Delete(path);
        }
    }
}
