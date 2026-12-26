#nullable enable
using System;
using System.IO;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.Activity.Diagnostics
{
    [Serializable]
    public sealed class MeasuredActivityDiagnosticsExportDocument
    {
        public int diagnostic_schema_version = 1;
        public string app_version = string.Empty;
        public string app_commit = string.Empty;
        public long exported_utc_ms;
        public LocalActivityJournal journal = new LocalActivityJournal();
    }

    /// <summary>Explicit, private, create-new export. The authoritative journal is never touched.</summary>
    public static class MeasuredActivityDiagnosticsExport
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex VersionPattern = new Regex(
            @"^dv-t002-([0-9a-f]{40})-diagnostics-arm64$", RegexOptions.CultureInvariant);

        public static string ExportProduction(LocalActivityJournal journal)
        {
            string root = Path.Combine(Application.persistentDataPath,
                "DvorovikiActivity-local-v1", "diagnostic-exports");
            return Export(journal, root, Application.version, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        public static string Export(LocalActivityJournal journal, string absoluteExportRoot,
            string appVersion, long exportedUtcMs)
        {
            MeasuredActivityStore.Validate(journal);
            Match version = VersionPattern.Match(appVersion ?? string.Empty);
            if (!version.Success)
                throw new InvalidOperationException("Diagnostic app version lacks a full source commit.");
            if (exportedUtcMs <= 0 || exportedUtcMs > 253_402_300_799_999L)
                throw new ArgumentOutOfRangeException(nameof(exportedUtcMs));
            if (string.IsNullOrWhiteSpace(absoluteExportRoot) ||
                !Path.IsPathFullyQualified(absoluteExportRoot))
                throw new ArgumentException("Qualified export root required.", nameof(absoluteExportRoot));
            string root = Path.GetFullPath(absoluteExportRoot);
            if (string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
                throw new SecurityException("Filesystem root cannot own exports.");
            VerifyNoReparse(root);
            Directory.CreateDirectory(root);
            VerifyNoReparse(root);

            var document = new MeasuredActivityDiagnosticsExportDocument
            {
                app_version = appVersion ?? string.Empty,
                app_commit = version.Groups[1].Value,
                exported_utc_ms = exportedUtcMs,
                journal = journal
            };
            byte[] bytes = Utf8.GetBytes(JsonUtility.ToJson(document, true));
            if (bytes.Length > 2_097_152)
                throw new InvalidDataException("Diagnostic export is too large.");
            string name = "measured-activity-" + exportedUtcMs + "-" +
                Guid.NewGuid().ToString("N") + ".diagnostic-v1.json";
            string path = Path.Combine(root, name);
            VerifyNoReparse(path);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            return path;
        }

        private static void VerifyNoReparse(string path)
        {
            FileSystemInfo? cursor = File.Exists(path) ? (FileSystemInfo)new FileInfo(path) :
                new DirectoryInfo(path);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new SecurityException("Diagnostic export through reparse point is forbidden.");
                cursor = cursor is DirectoryInfo directory ? directory.Parent :
                    new FileInfo(cursor.FullName).Directory;
            }
        }
    }
}
