#nullable enable
using System;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;

namespace Dvoroviki.ActivityDelivery.Client
{
    /// <summary>Only the accepted INTERNAL synthetic fixtures, not real account identity.</summary>
    public static class ActivityDeliveryFixtures
    {
        public static readonly Guid ProfileA =
            Guid.Parse("00000000-0000-4000-8000-000000000001");
        public static readonly Guid ProfileB =
            Guid.Parse("00000000-0000-4000-8000-000000000002");
        // The existing owned PostgreSQL activity fixture uses TestGuid(4700).
        public static readonly Guid Device =
            Guid.Parse("00000000-0000-4000-8000-000000004700");
        public const string Region = "region-fixture-01";

        public static Guid ProfileFor(SyntheticCarrier carrier) => carrier switch
        {
            SyntheticCarrier.A => ProfileA,
            SyntheticCarrier.B => ProfileB,
            _ => throw new ArgumentOutOfRangeException(nameof(carrier))
        };
    }

    public enum ActivityDeliveryPhase
    {
        Empty, StartPending, StartUnknown, LeaseReady, Capturing,
        CaptureBlocked, MappingHeld, PendingSend, Acknowledged, TerminalError
    }

    public enum ActivityTransportOutcome { Http, Uncertain }

    public sealed class ActivityTransportReply
    {
        public ActivityTransportReply(ActivityTransportOutcome outcome, int statusCode, byte[]? body)
        {
            if (outcome == ActivityTransportOutcome.Http && (statusCode < 100 || statusCode > 599))
                throw new ArgumentOutOfRangeException(nameof(statusCode));
            Outcome = outcome;
            StatusCode = outcome == ActivityTransportOutcome.Http ? statusCode : 0;
            Body = body == null ? Array.Empty<byte>() : (byte[])body.Clone();
        }
        public ActivityTransportOutcome Outcome { get; }
        public int StatusCode { get; }
        public byte[] Body { get; }
        public static ActivityTransportReply Uncertain() =>
            new ActivityTransportReply(ActivityTransportOutcome.Uncertain, 0, null);
    }

    public interface IActivityDeliveryTransport
    {
        Task<ActivityTransportReply> StartAsync(Guid profileId, byte[] exactRequest);
        Task<ActivityTransportReply> FinishAsync(Guid profileId, Guid leaseId, byte[] exactRequest);
    }

    /// <summary>Internal receipt display only; this module does not grant local rewards.</summary>
    public sealed class ActivityDeliveryView
    {
        public ActivityDeliveryView(ActivityDeliveryPhase phase, Guid profileId, Guid leaseId,
            Guid eventId, string blocker, ActivityReceiptView? receipt)
        {
            Phase = phase; ProfileId = profileId; LeaseId = leaseId;
            EventId = eventId; Blocker = blocker; Receipt = receipt;
        }
        public ActivityDeliveryPhase Phase { get; }
        public Guid ProfileId { get; }
        public Guid LeaseId { get; }
        public Guid EventId { get; }
        public string Blocker { get; }
        public ActivityReceiptView? Receipt { get; }
    }

    public sealed class ActivityReceiptView
    {
        public ActivityReceiptView(Guid receiptId, string status, long stateRevision,
            long xpDelta, long sparksDelta, long expeditionDelta, long acceptedStepsDelta)
        {
            ReceiptId = receiptId; Status = status; StateRevision = stateRevision;
            XpDelta = xpDelta; SparksDelta = sparksDelta;
            ExpeditionDelta = expeditionDelta; AcceptedStepsDelta = acceptedStepsDelta;
        }
        public Guid ReceiptId { get; }
        public string Status { get; }
        public long StateRevision { get; }
        public long XpDelta { get; }
        public long SparksDelta { get; }
        public long ExpeditionDelta { get; }
        public long AcceptedStepsDelta { get; }
    }
}
