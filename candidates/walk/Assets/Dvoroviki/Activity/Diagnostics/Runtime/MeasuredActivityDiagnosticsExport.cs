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

    [Serializable] public sealed class MeasuredActivityDiagnosticsExportV2
    {
        public int diagnostic_schema_version = 2;
        public string clock_contract = MeasuredActivityDiagnosticsExport.ClockContract;
        public string app_version = string.Empty;
        public string app_commit = string.Empty;
        public long exported_utc_ms;
        public LocalActivityJournal journal = new LocalActivityJournal();
        public DiagnosticTimingSnapshot timing_provenance = new DiagnosticTimingSnapshot();
    }

    /// <summary>Explicit, private, create-new export. The authoritative journal is never touched.</summary>
    public static class MeasuredActivityDiagnosticsExport
    {
        public const string ClockContract = "registration/read/receipt:Android.elapsedRealtimeNanos;receipt:inside-synchronized-callback;event:SensorEvent.timestamp-API-contract-OEM-unverified;cache:latest-only";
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

        public static string ExportProductionV2(LocalActivityJournal journal, DiagnosticTimingSnapshot timing)
        {
            string root = Path.Combine(Application.persistentDataPath,
                "DvorovikiActivity-local-v1", "diagnostic-exports");
            return ExportV2(journal, timing, root, Application.version, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        public static string ExportV2(LocalActivityJournal journal, DiagnosticTimingSnapshot timing,
            string absoluteExportRoot, string appVersion, long exportedUtcMs)
        {
            var document = new MeasuredActivityDiagnosticsExportV2
            {
                app_version = appVersion, app_commit = VersionPattern.Match(appVersion ?? string.Empty).Groups[1].Value,
                exported_utc_ms = exportedUtcMs, journal = journal, timing_provenance = timing
            };
            ValidateV2(document);
            if (string.IsNullOrWhiteSpace(absoluteExportRoot) || !Path.IsPathFullyQualified(absoluteExportRoot))
                throw new ArgumentException("Qualified export root required.");
            string root = Path.GetFullPath(absoluteExportRoot);
            if (string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
                throw new SecurityException("Filesystem root cannot own exports.");
            VerifyNoReparse(root);
            Directory.CreateDirectory(root);
            VerifyNoReparse(root);
            byte[] bytes = Utf8.GetBytes(JsonUtility.ToJson(document, true));
            if (bytes.Length > 2_097_152) throw new InvalidDataException("Diagnostic export is too large.");
            string path = Path.Combine(root, "measured-activity-" + exportedUtcMs + "-" +
                Guid.NewGuid().ToString("N") + ".diagnostic-v2.json");
            VerifyNoReparse(path);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            return path;
        }

        // Explicit version branches. The legacy DTO/export bytes above remain unchanged.
        public static MeasuredActivityDiagnosticsExportDocument ReadV1(string json)
        {
            var document = MeasuredActivityTimingProvenance.StrictRead<MeasuredActivityDiagnosticsExportDocument>(json, 2_097_152);
            if (document.diagnostic_schema_version != 1) throw new InvalidDataException("Expected diagnostic envelope1.");
            ValidateIdentity(document.app_version, document.app_commit, document.exported_utc_ms, document.journal);
            return document; // No metadata in v1 means NOT_OBSERVED, never zero timestamps.
        }

        public static MeasuredActivityDiagnosticsExportV2 ReadV2(string json)
        {
            var document = MeasuredActivityTimingProvenance.StrictRead<MeasuredActivityDiagnosticsExportV2>(json, 2_097_152);
            ValidateV2(document);
            return document;
        }

        private static void ValidateIdentity(string version, string commit, long utc, LocalActivityJournal journal)
        {
            Match match = VersionPattern.Match(version ?? string.Empty);
            if (!match.Success || commit != match.Groups[1].Value || utc <= 0 || utc > 253_402_300_799_999L)
                throw new InvalidDataException("Invalid diagnostic export identity.");
            MeasuredActivityStore.Validate(journal);
        }

        private static void ValidateV2(MeasuredActivityDiagnosticsExportV2 document)
        {
            if (document.diagnostic_schema_version != 2 || document.clock_contract != ClockContract)
                throw new InvalidDataException("Expected diagnostic envelope2 clock contract.");
            ValidateIdentity(document.app_version, document.app_commit, document.exported_utc_ms, document.journal);
            DiagnosticTimingSnapshot snapshot = document.timing_provenance;
            if (!(snapshot != null && snapshot.sidecar != null && snapshot.sidecar.Length <= 1 &&
                (snapshot.status == "COMPLETE" || snapshot.status == "PARTIAL" || snapshot.status == "MISSING")))
                throw new InvalidDataException("Invalid timing completeness status.");
            if (snapshot.sidecar.Length == 0)
            {
                DiagnosticNativeTiming.Require(snapshot.status == "MISSING" && snapshot.reason == "NO_SIDECAR" ||
                    snapshot.status == "PARTIAL" && (snapshot.reason == "INVALID_SIDECAR" || snapshot.reason == "OBSERVER_FAILURE"));
                return;
            }
            DiagnosticTimingDocument sidecar = snapshot.sidecar[0];
            MeasuredActivityTimingProvenance.Validate(sidecar);
            DiagnosticNativeTiming.Require(Utf8.GetByteCount(JsonUtility.ToJson(sidecar)) <= MeasuredActivityTimingProvenance.MaxBytes);
            string reason = MeasuredActivityTimingProvenance.BindingReason(sidecar, document.journal);
            DiagnosticNativeTiming.Require(snapshot.status == "COMPLETE" && snapshot.reason == "MATCHED" && reason == "MATCHED" ||
                snapshot.status == "PARTIAL" && (snapshot.reason == "OBSERVER_FAILURE" ||
                    snapshot.reason == reason && reason != "MATCHED"));
        }

        internal static void VerifyNoReparse(string path)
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
