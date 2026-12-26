#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ActivityDelivery.Client.Tests.Editor
{
    /// <summary>Run only with a separately owned disposable local server fixture.</summary>
    public sealed class ActivityDeliveryLoopbackFixtureTests
    {
        [Test]
        public async Task ActualServerLeaseAndMissingBaselineReceiptRoundTripWithoutReward()
        {
            string? origin = Environment.GetEnvironmentVariable("DV_ACTIVITY_CLIENT001_ORIGIN");
            Assert.IsFalse(string.IsNullOrWhiteSpace(origin),
                "A captured disposable loopback origin must be supplied by the future fixture runner.");
            bool hasOrigin = Uri.TryCreate(origin, UriKind.Absolute, out Uri parsed);
            Assert.IsTrue(hasOrigin);
            if (parsed == null) throw new InvalidOperationException("Captured loopback origin is invalid.");
            Assert.AreEqual("127.0.0.1", parsed.Host);
            Assert.AreNotEqual(18080, parsed.Port,
                "The persistent INTERNAL listener is not owned by this test.");
            string? evidenceRoot = Environment.GetEnvironmentVariable(
                "DV_ACTIVITY_CLIENT001_EVIDENCE_ROOT");
            Assert.IsFalse(string.IsNullOrWhiteSpace(evidenceRoot),
                "A fresh owned wire-evidence root must be captured by the future runner.");
            var inner = new LoopbackActivityTransport(origin!, parsed.Port);
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", ".."));
            string taskRoot = Path.Combine(repository, "builds", "DV-M2-ACTIVITY-CLIENT001");
            string exactRoot = Path.GetFullPath(evidenceRoot!);
            string runtimeFolder = Path.GetFileName(Path.GetDirectoryName(exactRoot)!)!;
            Assert.AreEqual(exactRoot, evidenceRoot,
                "The controller must supply the exact canonical grant wire root.");
            string[] rejectedRoots =
            {
                Path.Combine("builds", "DV-M2-ACTIVITY-CLIENT001", runtimeFolder,
                    "wire-attempt01"),
                Path.Combine(repository, "builds", "DV-M2-ACTIVITY-CLIENT001-sibling",
                    runtimeFolder, "wire-attempt01"),
                Path.Combine(taskRoot, runtimeFolder, "..", runtimeFolder,
                    "wire-attempt01"),
                Path.Combine(taskRoot, "runtime00", "wire-attempt01"),
                Path.Combine(taskRoot, "runtime1", "wire-attempt01"),
                Path.Combine(taskRoot, runtimeFolder, "wire-attempt00"),
                Path.Combine(taskRoot, runtimeFolder, "wire-attempt1"),
                Path.Combine(taskRoot, runtimeFolder, "wire-attempt01", "extra")
            };
            foreach (string invalid in rejectedRoots)
                Assert.Throws<IOException>(() => new RecordingTransport(inner, invalid),
                    "Malformed, relative, escaped and sibling wire roots must fail closed.");
            Assert.Throws<IOException>(() => new RecordingTransport(inner, evidenceRoot!,
                cursor => string.Equals(cursor.FullName, taskRoot,
                    StringComparison.OrdinalIgnoreCase)),
                "A reparse ancestor must fail before creating the wire root.");
            string existingFile = Path.Combine(taskRoot, runtimeFolder, "wire-attempt99");
            Directory.CreateDirectory(Path.GetDirectoryName(existingFile)!);
            using (new FileStream(existingFile, FileMode.CreateNew,
                FileAccess.Write, FileShare.None)) { }
            try
            {
                Assert.Throws<IOException>(() => new RecordingTransport(inner, existingFile),
                    "An existing file may not be reused as wire evidence.");
            }
            finally { File.Delete(existingFile); }
            using var root = new OwnedDeliveryTestRoot();
            var source = new FakeCounterSource();
            var transport = new RecordingTransport(inner, evidenceRoot!);
            Assert.AreEqual(exactRoot, transport.RootPath);
            Assert.Throws<IOException>(() => new RecordingTransport(inner, evidenceRoot!),
                "An existing wire directory must never be reused.");
            var flow = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(source, new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport);
            ActivityDeliveryView started = await flow.BeginAsync(SyntheticCarrier.A, 1,
                online: true);
            Assert.AreEqual(ActivityDeliveryPhase.Capturing, started.Phase,
                started.Blocker + " — compare exact server JSON with the provisional client codec.");
            Assert.AreEqual(1, source.Starts);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, flow.FinishToPending().Phase);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                (await flow.SyncAsync(online: false)).Phase);
            Assert.AreEqual(0, transport.FinishCalls);
            ActivityDeliveryView uncertain = await flow.SyncAsync(online: true);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, uncertain.Phase,
                "The first actual 200 response is intentionally lost after server commit.");
            var reopened = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(source, new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, reopened.View().Phase);
            ActivityDeliveryView received = await reopened.SyncAsync(online: true);
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, received.Phase,
                received.Blocker);
            Assert.AreEqual("pending_review", received.Receipt!.Status);
            Assert.AreEqual(0, received.Receipt.XpDelta);
            Assert.AreEqual(0, received.Receipt.SparksDelta);
            Assert.AreEqual(0, received.Receipt.AcceptedStepsDelta);
            Assert.AreEqual(1, source.Stops);
            Assert.AreEqual(2, transport.FinishCalls);
            Assert.IsTrue(transport.SameFinishRequestBytes,
                "Restart must replay exactly the committed request bytes and event ID.");
            Assert.IsTrue(transport.SameFinishReceiptBytes,
                "The backend must replay the one original receipt after lost acknowledgement.");
            ActivityTransportReply secondProfile = await transport.StartAsync(
                ActivityDeliveryFixtures.ProfileB,
                ActivityWireCodec.StartBytes(SyntheticCarrier.B, 1));
            Assert.AreEqual(ActivityTransportOutcome.Http, secondProfile.Outcome);
            Assert.AreEqual(201, secondProfile.StatusCode);
            Assert.IsTrue(ActivityWireCodec.TryLease(secondProfile.Body,
                SyntheticCarrier.B, 1, out ActivityLeaseContext? bLease,
                out string bReason), bReason);
            Assert.AreEqual(ActivityDeliveryFixtures.ProfileB, bLease!.ProfileId);
            Assert.AreNotEqual(started.LeaseId, bLease.LeaseId);
            Assert.AreEqual(ActivityDeliveryFixtures.ProfileA, reopened.View().ProfileId);
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, reopened.View().Phase);
            Assert.AreEqual(2, transport.StartCalls);
        }

        private sealed class RecordingTransport : IActivityDeliveryTransport
        {
            private readonly IActivityDeliveryTransport inner;
            private readonly string root;
            private byte[]? firstFinishRequest;
            private byte[]? firstFinishReceipt;
            public int StartCalls { get; private set; }
            public int FinishCalls { get; private set; }
            public bool SameFinishRequestBytes { get; private set; }
            public bool SameFinishReceiptBytes { get; private set; }
            internal string RootPath => root;

            internal RecordingTransport(IActivityDeliveryTransport inner, string evidenceRoot,
                Func<DirectoryInfo, bool>? reparseProbe = null)
            {
                this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
                string repository = Path.GetFullPath(Path.Combine(Application.dataPath,
                    "..", ".."));
                if (string.IsNullOrWhiteSpace(evidenceRoot) || !Path.IsPathRooted(evidenceRoot))
                    throw new IOException("Absolute owned activity wire root required.");
                root = Path.GetFullPath(evidenceRoot);
                string taskRoot = Path.GetFullPath(Path.Combine(repository, "builds",
                    "DV-M2-ACTIVITY-CLIENT001"));
                string taskPrefix = taskRoot + Path.DirectorySeparatorChar;
                if (!string.Equals(evidenceRoot, root, StringComparison.OrdinalIgnoreCase) ||
                    !root.StartsWith(taskPrefix, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Canonical owned activity wire root required.");
                string[] parts = root.Substring(taskPrefix.Length)
                    .Split(new[] { Path.DirectorySeparatorChar });
                if (parts.Length != 2 || parts[0].Length != 9 ||
                    !parts[0].StartsWith("runtime", StringComparison.Ordinal) ||
                    parts[1].Length != 14 ||
                    !parts[1].StartsWith("wire-attempt", StringComparison.Ordinal) ||
                    !TwoDigitPositive(parts[0].Substring(7)) ||
                    !TwoDigitPositive(parts[1].Substring(12)) ||
                    Directory.Exists(root) || File.Exists(root))
                    throw new IOException("Fresh owned activity wire root required.");
                DirectoryInfo? cursor = new DirectoryInfo(root);
                while (cursor != null)
                {
                    try
                    {
                        FileAttributes attributes = File.GetAttributes(cursor.FullName);
                        if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                            (reparseProbe != null && reparseProbe(cursor)))
                            throw new IOException("Wire evidence path traverses a reparse point.");
                    }
                    catch (FileNotFoundException) { }
                    catch (DirectoryNotFoundException) { }
                    if (string.Equals(cursor.FullName, repository,
                        StringComparison.OrdinalIgnoreCase)) break;
                    cursor = cursor.Parent;
                }
                if (cursor == null) throw new IOException("Wire evidence path escapes repository.");
                Directory.CreateDirectory(root);
            }

            private static bool TwoDigitPositive(string value) =>
                value.Length == 2 && value[0] >= '0' && value[0] <= '9' &&
                value[1] >= '0' && value[1] <= '9' && value != "00";

            public async Task<ActivityTransportReply> StartAsync(Guid profileId,
                byte[] exactRequest)
            {
                StartCalls++;
                if (StartCalls > 2) throw new InvalidOperationException("Only A then B starts are owned.");
                string attempt = StartCalls == 1 ? "a" : "b";
                Save("start." + attempt + ".request.bin", exactRequest);
                ActivityTransportReply response = await inner.StartAsync(profileId, exactRequest);
                Save("start." + attempt + ".response.bin", response.Body);
                Debug.Log("ACTIVITY_REAL_START_WIRE attempt=" + attempt +
                    " status=" + response.StatusCode +
                    " bytes=" + response.Body.Length + " sha256=" + Hash(response.Body));
                return response;
            }

            public async Task<ActivityTransportReply> FinishAsync(Guid profileId,
                Guid leaseId, byte[] exactRequest)
            {
                FinishCalls++;
                if (FinishCalls > 2) throw new InvalidOperationException("Only one retry is owned.");
                string attempt = FinishCalls == 1 ? "first" : "retry";
                Save("finish." + attempt + ".request.bin", exactRequest);
                ActivityTransportReply response = await inner.FinishAsync(profileId,
                    leaseId, exactRequest);
                Save("finish." + attempt + ".response.bin", response.Body);
                Debug.Log("ACTIVITY_REAL_FINISH_WIRE attempt=" + attempt +
                    " status=" + response.StatusCode +
                    " bytes=" + response.Body.Length + " sha256=" + Hash(response.Body));
                if (FinishCalls == 1)
                {
                    firstFinishRequest = (byte[])exactRequest.Clone();
                    firstFinishReceipt = (byte[])response.Body.Clone();
                    if (response.Outcome == ActivityTransportOutcome.Http &&
                        response.StatusCode == 200)
                        return ActivityTransportReply.Uncertain();
                }
                else
                {
                    SameFinishRequestBytes = firstFinishRequest != null &&
                        Same(firstFinishRequest, exactRequest);
                    SameFinishReceiptBytes = firstFinishReceipt != null &&
                        Same(firstFinishReceipt, response.Body);
                }
                return response;
            }

            private void Save(string name, byte[] bytes)
            {
                if (bytes == null || bytes.Length > 1_048_576 ||
                    (name != "start.a.request.bin" && name != "start.a.response.bin" &&
                     name != "start.b.request.bin" && name != "start.b.response.bin" &&
                     name != "finish.first.request.bin" &&
                     name != "finish.first.response.bin" &&
                     name != "finish.retry.request.bin" &&
                     name != "finish.retry.response.bin"))
                    throw new InvalidDataException("Unexpected bounded synthetic wire artifact.");
                string path = Path.Combine(root, name);
                using (var file = new FileStream(path, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None))
                { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
            }

            private static string Hash(byte[] bytes)
            {
                using (var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                        .ToLowerInvariant();
            }

            private static bool Same(byte[] left, byte[] right)
            {
                if (left.Length != right.Length) return false;
                for (int index = 0; index < left.Length; index++)
                    if (left[index] != right[index]) return false;
                return true;
            }
        }
    }
}
