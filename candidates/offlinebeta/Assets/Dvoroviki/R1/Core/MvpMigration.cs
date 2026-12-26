#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Dvoroviki.R1.Client
{
    public sealed class MvpMigration
    {
        private const string Header = "DV_MVP_SNAPSHOT_V2_FLAT";
        private const long MaximumBytes = 64 * 1024 * 1024;
        private readonly string legacyRoot;
        private readonly string r1Root;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public MvpMigration(string legacyRoot, string r1Root)
        {
            this.legacyRoot = SafeRoot(legacyRoot); this.r1Root = SafeRoot(r1Root);
            if (Overlaps(this.legacyRoot, this.r1Root)) throw new IOException("Migration roots must be disjoint.");
        }

        /// <summary>Copy-only checkpoint. No old value is uploaded as XP, replayed or removed.</summary>
        public string CreateBackup()
        {
            VerifyAncestors(legacyRoot); VerifyAncestors(r1Root);
            if (!Directory.Exists(legacyRoot)) throw new DirectoryNotFoundException("MVP save root is unavailable.");
            var entries = new List<Entry>(); long total = 0;
            foreach (string path in EnumerateSafe(legacyRoot))
            {
                long length = new FileInfo(path).Length; total = checked(total + length);
                if (length > MaximumBytes || total > MaximumBytes || entries.Count >= 4096)
                    throw new IOException("Snapshot bounds exceeded; original files preserved.");
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.LongLength != length) throw new IOException("MVP save changed while taking backup.");
                entries.Add(new Entry(Path.GetRelativePath(legacyRoot, path).Replace('\\', '/'), bytes));
            }
            entries.Sort((a, b) => string.CompareOrdinal(a.Relative, b.Relative));
            var manifest = new StringBuilder(Header + "\n");
            foreach (Entry entry in entries)
                manifest.Append(entry.Hash).Append('\t').Append(entry.Bytes.LongLength.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(Convert.ToBase64String(Utf8.GetBytes(entry.Relative))).Append('\n');
            byte[] manifestBytes = Utf8.GetBytes(manifest.ToString());
            string id = Hash(manifestBytes);
            string destination = Path.Combine(r1Root, "mvp-backups", DiskHash(id));
            if (Directory.Exists(destination)) { ReadSnapshot(id); return id; }
            string staging = Path.Combine(r1Root, "mvp-backups", "st-" + Guid.NewGuid().ToString("N"));
            VerifyAncestors(staging); VerifyAncestors(destination); Directory.CreateDirectory(staging);
            foreach (Entry entry in entries)
            {
                string file = Contained(staging, DiskHash(entry.Hash) + ".blob");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (File.Exists(file)) continue; // Identical content is addressed once; manifest retains every original path.
                using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(entry.Bytes, 0, entry.Bytes.Length); stream.Flush(true); }
            }
            // The caller pauses its local writer while linking. Also detect any observed external change.
            string[] observed = EnumerateSafe(legacyRoot).Select(path => Path.GetRelativePath(legacyRoot, path).Replace('\\', '/')).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (!observed.SequenceEqual(entries.Select(x => x.Relative))) throw new IOException("MVP file set changed; incomplete backup preserved.");
            foreach (Entry entry in entries)
                if (Hash(File.ReadAllBytes(Contained(legacyRoot, entry.Relative))) != entry.Hash) throw new IOException("MVP save changed; incomplete backup preserved.");
            // Separate metadata namespace, then atomic promotion; partial trees never impersonate complete backups.
            using (var stream = new FileStream(Path.Combine(staging, "snapshot.manifest"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(manifestBytes, 0, manifestBytes.Length); stream.Flush(true); }
            if (Directory.Exists(destination)) ReadSnapshot(id);
            else Directory.Move(staging, destination);
            ReadSnapshot(id);
            return id;
        }

        public void RestoreIntoFreshDirectory(string snapshot, string target)
        {
            string destination = SafeRoot(target);
            if (Overlaps(destination, legacyRoot) || Overlaps(destination, r1Root) ||
                Directory.Exists(destination) || File.Exists(destination))
                throw new IOException("Restore requires a fresh disjoint destination; never overwrites current progress.");
            IReadOnlyList<Entry> entries = ReadSnapshot(snapshot);
            Directory.CreateDirectory(destination);
            foreach (Entry entry in entries)
            {
                string path = Contained(destination, entry.Relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(entry.Bytes, 0, entry.Bytes.Length); stream.Flush(true); }
            }
        }

        private IReadOnlyList<Entry> ReadSnapshot(string id)
        {
            if (id.Length != 64 || id.Any(c => !((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))))
                throw new InvalidDataException("Invalid snapshot identity.");
            string directory = Contained(r1Root, "mvp-backups/" + DiskHash(id));
            string path = Contained(directory, "snapshot.manifest");
            if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Snapshot manifest exceeds limit.");
            byte[] bytes = File.ReadAllBytes(path);
            if (Hash(bytes) != id) throw new InvalidDataException("Snapshot manifest changed.");
            string[] lines = Utf8.GetString(bytes).Split('\n');
            if (lines[0] != Header) throw new InvalidDataException("Unknown backup version.");
            var entries = new List<Entry>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (string line in lines.Skip(1))
            {
                if (line.Length == 0) continue;
                string[] parts = line.Split('\t');
                if (parts.Length != 3 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long length) || length < 0)
                    throw new InvalidDataException("Malformed snapshot entry.");
                total = checked(total + length);
                if (total > MaximumBytes || entries.Count >= 4096) throw new InvalidDataException("Backup exceeds bounds.");
                string relative = Utf8.GetString(Convert.FromBase64String(parts[2]));
                if (!seen.Add(relative)) throw new InvalidDataException("Duplicate snapshot entry.");
                _ = Contained(legacyRoot, relative); // Validate original path without using it as the backup storage name.
                string file = Contained(directory, DiskHash(parts[0]) + ".blob");
                if (new FileInfo(file).Length != length) throw new InvalidDataException("Backup length changed.");
                byte[] content = File.ReadAllBytes(file);
                var entry = new Entry(relative, content);
                if (entry.Hash != parts[0]) throw new InvalidDataException("Backup content changed.");
                entries.Add(entry);
            }
            return entries;
        }

        private IEnumerable<string> EnumerateSafe(string directory)
        {
            VerifyAncestors(directory);
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
            {
                string name = Path.GetFileName(path);
                if (directory == legacyRoot && name.StartsWith("proof-", StringComparison.Ordinal)) continue;
                if (name.Equals("secrets", StringComparison.OrdinalIgnoreCase) || name.StartsWith(".env", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Unexpected sensitive directory in the MVP save namespace.");
                VerifyAncestors(path);
                if (Directory.Exists(path)) { foreach (string child in EnumerateSafe(path)) yield return child; }
                else yield return path;
            }
        }

        internal static string SafeRoot(string path)
        {
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute owned storage path required.");
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (full.Length <= (Path.GetPathRoot(full)?.Length ?? 0)) throw new IOException("A filesystem root is not a save namespace.");
            VerifyAncestors(full); return full;
        }
        internal static string Contained(string root, string relative)
        {
            if (Path.IsPathRooted(relative) || relative.Split('/', '\\').Any(x => x == ".." || x == "." || x.Length == 0))
                throw new InvalidDataException("Unsafe relative save path.");
            string path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Storage escape.");
            VerifyAncestors(path); return path;
        }
        private static bool Overlaps(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ||
            a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        internal static void VerifyAncestors(string path)
        {
            string? current = path;
            while (current != null)
            {
                if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse storage is not permitted.");
                current = Path.GetDirectoryName(current);
            }
        }
        internal static string Hash(byte[] bytes)
        { using (SHA256 hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        private static string DiskHash(string hex)
        {
            if (hex.Length != 64) throw new InvalidDataException("Invalid backup hash.");
            byte[] bytes = new byte[32];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        private sealed class Entry
        {
            public Entry(string relative, byte[] bytes) { Relative = relative; Bytes = bytes; Hash = MvpMigration.Hash(bytes); }
            public string Relative { get; }
            public byte[] Bytes { get; }
            public string Hash { get; }
        }
    }
}
