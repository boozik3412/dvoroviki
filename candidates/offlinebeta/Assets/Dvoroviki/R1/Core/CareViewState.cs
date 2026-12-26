#nullable enable
using System;
using Dvoroviki.R1.Wire;

namespace Dvoroviki.R1.Client
{
    // View ownership and display state only. Never creates/replays/acknowledges a queued command.
    public sealed class CareViewState
    {
        private readonly object api, credentials, local;
        private readonly string profileKey, slot;
        private readonly long generation;
        private long minimumRevision;
        private string? queuedEvent;
        public CareViewState(object api, object credentials, object local, string profileKey, string slot, long generation, long revision)
        {
            this.api = api; this.credentials = credentials; this.local = local;
            this.profileKey = profileKey; this.slot = slot; this.generation = generation; minimumRevision = revision;
        }
        public bool IsCurrent(object? activeView, bool open, string page, object? currentApi, object? currentCredentials,
            object? currentLocal, string? currentProfile, string currentSlot, long currentGeneration) =>
            ReferenceEquals(activeView, this) && open && page == "care" && ReferenceEquals(api, currentApi) &&
            ReferenceEquals(credentials, currentCredentials) && ReferenceEquals(local, currentLocal) &&
            profileKey == currentProfile && slot == currentSlot && generation == currentGeneration;
        public sealed class NeedsSnapshot
        {
            internal NeedsSnapshot(CareState value) { Revision = value.revision; Hunger = value.hunger; Energy = value.energy; Mood = value.mood; }
            public long Revision { get; }
            public long Hunger { get; }
            public long Energy { get; }
            public long Mood { get; }
        }
        public NeedsSnapshot? Needs { get; private set; }
        public bool NeedsCurrent { get; private set; }
        public bool Loading { get; private set; }
        public int PendingCare { get; private set; }
        public string Confirmation { get; private set; } = string.Empty;
        public bool CanSubmit => NeedsCurrent && !Loading && PendingCare == 0;
        public void ObservePending(int count)
        { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count)); PendingCare = count; }
        public void RequireRevision(long revision) { minimumRevision = Math.Max(minimumRevision, revision); }
        public void BeginRefresh() { Loading = true; NeedsCurrent = false; }
        public bool ApplyNeeds(CareState actual)
        {
            Loading = false; NeedsCurrent = false;
            if (actual.revision < minimumRevision) return false;
            Needs = new NeedsSnapshot(actual); minimumRevision = actual.revision; NeedsCurrent = true; return true;
        }
        public void BeginAction()
        {
            if (!CanSubmit) throw new InvalidOperationException("Care view is not ready for a fresh command.");
            Loading = true; NeedsCurrent = false; Confirmation = string.Empty;
        }
        // Called only AFTER the existing ProtectedReceiptQueue.Enqueue returns successfully.
        public void Queued(string eventId) { queuedEvent = eventId; PendingCare = Math.Max(1, PendingCare); }
        // Called only AFTER the existing durable Acknowledge succeeds for the same event.
        public void Acknowledged(Receipt actual)
        {
            if (queuedEvent == null || actual.event_id != queuedEvent) throw new InvalidOperationException("Receipt event mismatch.");
            RequireRevision(actual.revision); PendingCare = 0; queuedEvent = null; NeedsCurrent = false;
            Confirmation = "Сервер подтвердил заботу. Доверие: " + actual.trust_delta + ", XP: " + actual.xp_delta + ".";
        }
        public void RequestFailed() { Loading = false; NeedsCurrent = false; }
    }
}
