#nullable enable
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.ActivityDelivery.Client
{
    /// <summary>One explicit INTERNAL lease/capture/delivery cycle on one synthetic device.</summary>
    public sealed class ActivityDeliveryCoordinator
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly MeasuredActivityRecorder recorder;
        private readonly ActivityDeliveryJournalStore store;
        private readonly IActivityDeliveryTransport transport;
        private readonly Func<Guid> nextEventId;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private bool faulted;

        public ActivityDeliveryCoordinator(MeasuredActivityRecorder recorder,
            ActivityDeliveryJournalStore store, IActivityDeliveryTransport transport,
            Func<Guid>? eventIdFactory = null)
        {
            this.recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
            nextEventId = eventIdFactory ?? Guid.NewGuid;
        }

        public ActivityDeliveryView View()
        {
            EnsureHealthy();
            ActivityDeliveryJournal journal = store.Load();
            ActivityDeliveryPhase phase = Phase(journal);
            Guid profile = IdOrEmpty(journal.profile_id);
            Guid leaseId = IdOrEmpty(journal.lease_id);
            Guid eventId = IdOrEmpty(journal.event_id);
            ActivityReceiptView? receipt = null;
            if (phase == ActivityDeliveryPhase.Acknowledged)
            {
                ActivityLeaseContext lease = ReadLease(journal);
                LocalStepSegment segment = ReadSource(journal);
                if (!ActivityWireCodec.TryReceipt(StrictUtf8.GetBytes(journal.receipt_json),
                    lease, eventId, segment.measured_steps,
                    ActivityWireCodec.DayKey(lease, segment), out receipt, out _))
                    throw new InvalidDataException("Saved activity receipt is not trustworthy.");
            }
            return new ActivityDeliveryView(
                phase == ActivityDeliveryPhase.StartPending ? ActivityDeliveryPhase.StartUnknown : phase,
                profile, leaseId, eventId,
                phase == ActivityDeliveryPhase.StartPending ? "start_outcome_unknown_no_route" :
                    journal.last_error, receipt);
        }

        public async Task<ActivityDeliveryView> BeginAsync(SyntheticCarrier carrier,
            long profileRevision, bool online)
        {
            await gate.WaitAsync();
            try
            {
                EnsureHealthy();
                ActivityDeliveryJournal journal = store.Load();
                if (Phase(journal) != ActivityDeliveryPhase.Empty ||
                    recorder.HasUnclosedPriorSegment ||
                    recorder.ReadJournal().active_segment_id.Length != 0)
                    throw new InvalidOperationException("An activity cycle or unproven sensor registration exists.");
                if (!online)
                    return new ActivityDeliveryView(ActivityDeliveryPhase.Empty, Guid.Empty,
                        Guid.Empty, Guid.Empty, "offline_start_forbidden", null);
                if (recorder.Capability() != CounterAvailability.Ready)
                    return new ActivityDeliveryView(ActivityDeliveryPhase.Empty, Guid.Empty,
                        Guid.Empty, Guid.Empty, "capability_unavailable", null);
                Guid profile = ActivityDeliveryFixtures.ProfileFor(carrier);
                byte[] startBytes = ActivityWireCodec.StartBytes(carrier, profileRevision);
                journal = new ActivityDeliveryJournal
                {
                    revision = 1, phase = ActivityDeliveryPhase.StartPending.ToString(),
                    profile_id = profile.ToString("D"),
                    device_id = ActivityDeliveryFixtures.Device.ToString("D"),
                    carrier = carrier.ToString(), profile_revision = profileRevision,
                    region_id = ActivityDeliveryFixtures.Region,
                    start_request_json = StrictUtf8.GetString(startBytes)
                };
                Save(journal); // Before any network attempt or sensor Start.
                ActivityTransportReply reply;
                try { reply = await transport.StartAsync(profile, (byte[])startBytes.Clone()); }
                catch (Exception error) when (!(error is OutOfMemoryException))
                { reply = ActivityTransportReply.Uncertain(); }
                ActivityLeaseContext? lease = null;
                string reason = "lease_json_invalid";
                bool leaseValid = reply.Outcome == ActivityTransportOutcome.Http &&
                    reply.StatusCode == 201 && ActivityWireCodec.TryLease(reply.Body,
                        carrier, profileRevision, out lease, out reason);
                if (!leaseValid)
                {
                    journal.phase = ActivityDeliveryPhase.StartUnknown.ToString();
                    journal.last_error = reply.Outcome != ActivityTransportOutcome.Http ?
                        "start_outcome_unknown_no_route" : reply.StatusCode != 201 ?
                        "start_http_" + reply.StatusCode : reason;
                    SaveNext(journal);
                    return View(); // There is no server GET/retry-safe recovery route for an unknown start.
                }
                Guid eventId = nextEventId();
                if (eventId == Guid.Empty) throw new InvalidOperationException("Event ID factory returned empty.");
                journal.phase = ActivityDeliveryPhase.LeaseReady.ToString();
                journal.lease_json = StrictUtf8.GetString(reply.Body);
                journal.lease_id = lease!.LeaseId.ToString("D");
                journal.event_id = eventId.ToString("D");
                journal.last_error = string.Empty;
                SaveNext(journal); // Exact lease and event are durable before measured capture.
                CaptureResult started;
                try { started = recorder.Start(carrier); }
                catch
                {
                    faulted = true; // The recorder may have persisted an active registration.
                    throw;
                }
                if (started.Code != CaptureCode.AwaitingBaseline || started.Segment == null)
                {
                    journal.phase = ActivityDeliveryPhase.CaptureBlocked.ToString();
                    journal.last_error = "capture_" + started.Code;
                    SaveNext(journal);
                    return View();
                }
                journal.phase = ActivityDeliveryPhase.Capturing.ToString();
                journal.segment_id = started.Segment.segment_id;
                SaveNext(journal);
                return View();
            }
            finally { gate.Release(); }
        }

        public CaptureResult ReadSensor()
        {
            EnterSynchronous();
            try
            {
                if (Phase(store.Load()) != ActivityDeliveryPhase.Capturing)
                    throw new InvalidOperationException("No confirmed capture is active.");
                CaptureResult result = recorder.Read();
                if (result.Code == CaptureCode.Gap) QueueClosedSegment();
                return result;
            }
            catch { faulted = true; throw; }
            finally { gate.Release(); }
        }

        public ActivityDeliveryView FinishToPending()
        {
            EnterSynchronous();
            try
            {
                if (Phase(store.Load()) != ActivityDeliveryPhase.Capturing)
                    throw new InvalidOperationException("No confirmed capture can be finished.");
                CaptureResult result = recorder.HasUnclosedPriorSegment ?
                    recorder.CloseUnprovenAfterRestart() : recorder.Finish();
                if (result.Code != CaptureCode.Completed && result.Code != CaptureCode.Gap &&
                    result.Code != CaptureCode.NoActive)
                    throw new InvalidOperationException("Sensor finish did not close the owned segment.");
                QueueClosedSegment();
                return View();
            }
            catch { faulted = true; throw; }
            finally { gate.Release(); }
        }

        public async Task<ActivityDeliveryView> SyncAsync(bool online)
        {
            await gate.WaitAsync();
            try
            {
                EnsureHealthy();
                ActivityDeliveryJournal journal = store.Load();
                if (Phase(journal) != ActivityDeliveryPhase.PendingSend || !online)
                    return View();
                ActivityLeaseContext lease = ReadLease(journal);
                Guid eventId = Guid.ParseExact(journal.event_id, "D");
                LocalStepSegment source = ReadSource(journal);
                ActivitySegmentMapping mapping = ActivitySegmentMapper.Map(source,
                    Carrier(journal));
                if (!mapping.CanSend)
                    throw new InvalidDataException("Saved segment is no longer representable.");
                byte[] exact = Convert.FromBase64String(journal.request_base64);
                byte[] rebuilt = ActivityWireCodec.FinishBytes(lease, eventId, mapping);
                if (mapping.SourceSha256 != journal.source_segment_sha256 ||
                    mapping.WireJson != journal.wire_segment_json ||
                    mapping.Note != journal.mapping_note || !SameBytes(exact, rebuilt))
                    throw new InvalidDataException("Pending activity bytes are not reproducible.");
                ActivityTransportReply reply;
                try { reply = await transport.FinishAsync(lease.ProfileId, lease.LeaseId,
                    (byte[])exact.Clone()); }
                catch (Exception error) when (!(error is OutOfMemoryException))
                { reply = ActivityTransportReply.Uncertain(); }
                if (reply.Outcome != ActivityTransportOutcome.Http ||
                    reply.StatusCode == 503 || reply.StatusCode >= 500)
                    return View(); // Could be after the server's durable commit.
                if (reply.StatusCode == 200)
                {
                    if (!ActivityWireCodec.TryReceipt(reply.Body, lease, eventId,
                        mapping.MeasuredSteps, ActivityWireCodec.DayKey(lease, source),
                        out _, out string reason))
                    {
                        journal.last_error = reason;
                        SaveNext(journal); // Keep the exact request pending for investigation/replay.
                        return View();
                    }
                    journal.receipt_json = StrictUtf8.GetString(reply.Body);
                    journal.accepted_result_count = 1;
                    journal.phase = ActivityDeliveryPhase.Acknowledged.ToString();
                    journal.last_error = string.Empty;
                    SaveNext(journal);
                    return View();
                }
                if (reply.StatusCode == 400 || reply.StatusCode == 403 || reply.StatusCode == 409)
                {
                    journal.phase = ActivityDeliveryPhase.TerminalError.ToString();
                    journal.last_error = "finish_http_" + reply.StatusCode;
                    SaveNext(journal); // Retain the request; no positive result is applied.
                }
                return View();
            }
            finally { gate.Release(); }
        }

        private void QueueClosedSegment()
        {
            ActivityDeliveryJournal journal = store.Load();
            if (Phase(journal) != ActivityDeliveryPhase.Capturing)
                throw new InvalidOperationException("Cannot queue a foreign capture.");
            LocalStepSegment? found = null;
            foreach (LocalStepSegment segment in recorder.ReadJournal().segments)
                if (segment.segment_id == journal.segment_id)
                {
                    if (found != null) throw new InvalidDataException("Duplicate owned segment ID.");
                    found = segment;
                }
            if (found == null || (found.phase != "Completed" && found.phase != "Gap"))
                throw new InvalidDataException("Owned sensor segment is absent or still open.");
            ActivitySegmentMapping mapping = ActivitySegmentMapper.Map(found, Carrier(journal));
            journal.source_segment_json = mapping.OriginalJson;
            journal.source_segment_sha256 = mapping.SourceSha256;
            journal.mapping_note = mapping.Note;
            if (!mapping.CanSend)
            {
                journal.phase = ActivityDeliveryPhase.MappingHeld.ToString();
                journal.last_error = mapping.Blocker;
                SaveNext(journal);
                return;
            }
            ActivityLeaseContext lease = ReadLease(journal);
            byte[] request = ActivityWireCodec.FinishBytes(lease,
                Guid.ParseExact(journal.event_id, "D"), mapping);
            journal.phase = ActivityDeliveryPhase.PendingSend.ToString();
            journal.wire_segment_json = mapping.WireJson;
            journal.request_base64 = Convert.ToBase64String(request);
            journal.request_sha256 = ActivityDeliveryJournalStore.Sha256(request);
            journal.last_error = string.Empty;
            SaveNext(journal); // Before caller is allowed to send anything.
        }

        private ActivityLeaseContext ReadLease(ActivityDeliveryJournal journal)
        {
            if (!ActivityWireCodec.TryLease(StrictUtf8.GetBytes(journal.lease_json),
                Carrier(journal), journal.profile_revision, out ActivityLeaseContext? lease,
                out _) || lease == null || lease.LeaseId.ToString("D") != journal.lease_id)
                throw new InvalidDataException("Saved activity lease has drifted.");
            return lease;
        }

        private static LocalStepSegment ReadSource(ActivityDeliveryJournal journal)
        {
            try
            {
                LocalStepSegment? source = JsonUtility.FromJson<LocalStepSegment>(
                    journal.source_segment_json);
                if (source == null || JsonUtility.ToJson(source) != journal.source_segment_json ||
                    ActivityDeliveryJournalStore.Sha256(journal.source_segment_json) !=
                        journal.source_segment_sha256)
                    throw new InvalidDataException("Saved sensor segment changed.");
                return source;
            }
            catch (ArgumentException error)
            { throw new InvalidDataException("Saved sensor segment cannot be parsed.", error); }
        }

        private void SaveNext(ActivityDeliveryJournal journal)
        {
            journal.revision = checked(journal.revision + 1);
            Save(journal);
        }

        private void Save(ActivityDeliveryJournal journal)
        {
            try { store.Save(journal); }
            catch { faulted = true; throw; }
        }

        private void EnterSynchronous()
        {
            EnsureHealthy();
            if (!gate.Wait(0)) throw new InvalidOperationException("Activity delivery operation is busy.");
        }

        private void EnsureHealthy()
        {
            if (faulted) throw new InvalidOperationException(
                "Delivery outcome is uncertain; recreate the coordinator from durable journals.");
        }

        private static ActivityDeliveryPhase Phase(ActivityDeliveryJournal journal) =>
            (ActivityDeliveryPhase)Enum.Parse(typeof(ActivityDeliveryPhase), journal.phase);

        private static SyntheticCarrier Carrier(ActivityDeliveryJournal journal) =>
            journal.carrier == "A" ? SyntheticCarrier.A : SyntheticCarrier.B;

        private static Guid IdOrEmpty(string value) =>
            Guid.TryParse(value, out Guid parsed) ? parsed : Guid.Empty;

        private static bool SameBytes(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++)
                if (first[index] != second[index]) return false;
            return true;
        }
    }
}
