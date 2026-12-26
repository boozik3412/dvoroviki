#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace Dvoroviki.Headquarters.Client
{
    public enum HeadquartersB0Phase { Loading, Empty, Revealing, Ready, Error, Paused }

    public sealed class HeadquartersB0State
    {
        internal HeadquartersB0State(SyntheticProfileSlot slot, HeadquartersB0Phase phase,
            HeadquartersSnapshot? snapshot, HeadquartersFailure failure, CareReactionCue? cue,
            long cueSequence, bool offline, bool hasPending, int needMinimum, int needMaximum)
        {
            Slot = slot; Phase = phase; Snapshot = snapshot?.DeepCopy(); Failure = failure;
            Cue = cue; CueSequence = cueSequence; Offline = offline; HasPending = hasPending;
            NeedMinimum = needMinimum; NeedMaximum = needMaximum;
        }
        public SyntheticProfileSlot Slot { get; }
        public HeadquartersB0Phase Phase { get; }
        public HeadquartersSnapshot? Snapshot { get; }
        public HeadquartersFailure Failure { get; }
        public CareReactionCue? Cue { get; }
        public long CueSequence { get; }
        public bool Offline { get; }
        public bool HasPending { get; }
        public int NeedMinimum { get; }
        public int NeedMaximum { get; }
        public bool CanCare => Phase == HeadquartersB0Phase.Ready && !HasPending;
    }

    /// <summary>Only orchestrates the accepted host. The selected ID is an INTERNAL fixture.</summary>
    public sealed class HeadquartersB0Controller
    {
        private readonly HeadquartersRules rules;
        private readonly IUtcClock clock;
        private readonly Func<SyntheticProfile, IHeadquartersStore> stores;
        private readonly Func<SyntheticProfileSlot, SyntheticProfile?> profiles;
        private readonly Func<CareEventId> nextEvent;
        private readonly HeadquartersLocalCodec codec;
        private readonly IHeadquartersRevealAcknowledgementStore acknowledgements;
        private readonly Dictionary<SyntheticProfileSlot, CareCommand> pending =
            new Dictionary<SyntheticProfileSlot, CareCommand>();
        private HeadquartersHost? host;
        private SyntheticProfile? profile;
        private HeadquartersSnapshot? visible;
        private HeadquartersB0Phase phase = HeadquartersB0Phase.Loading;
        private HeadquartersFailure failure;
        private CareReactionCue? cue;
        private long cueSequence;
        private bool offline;
        private bool busy;
        private bool suspended;

        public HeadquartersB0Controller(HeadquartersRules rules, IUtcClock clock,
            Func<SyntheticProfile, IHeadquartersStore> stores,
            IHeadquartersRevealAcknowledgementStore acknowledgements,
            Func<SyntheticProfileSlot, SyntheticProfile?>? profiles = null,
            Func<CareEventId>? nextEvent = null)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.stores = stores ?? throw new ArgumentNullException(nameof(stores));
            this.acknowledgements = acknowledgements ?? throw new ArgumentNullException(nameof(acknowledgements));
            var provider = new SyntheticProfileProvider();
            this.profiles = profiles ?? (slot => provider.Get(slot));
            this.nextEvent = nextEvent ?? (() => new CareEventId(Guid.NewGuid().ToString("N")));
            codec = new HeadquartersLocalCodec(provider, rules);
        }

        public event Action<HeadquartersB0State>? Changed;
        public SyntheticProfileSlot Slot { get; private set; }
        public HeadquartersB0State State => new HeadquartersB0State(Slot, phase, visible,
            failure, cue, cueSequence, offline, pending.ContainsKey(Slot), rules.NeedMinimum, rules.NeedMaximum);
        public CareCommand? PendingCommand => pending.TryGetValue(Slot, out CareCommand value) ? value : null;

        public void SelectProfile(SyntheticProfileSlot slot)
        {
            if (slot != SyntheticProfileSlot.A && slot != SyntheticProfileSlot.B)
                throw new ArgumentOutOfRangeException(nameof(slot));
            if (busy || suspended) return;
            busy = true;
            Slot = slot; visible = null; cue = null; failure = HeadquartersFailure.None;
            phase = HeadquartersB0Phase.Loading; Publish();
            try
            {
                profile = profiles(slot);
                host = profile == null ? null : new HeadquartersHost(profile.ProfileId, stores(profile), rules);
                LoadSelected(true);
            }
            catch (Exception error) when (IsLocalFailure(error))
            {
                // Never retain a host from the previously selected fixture.
                host = null; profile = null; Fail(HeadquartersFailure.StoreFailure);
            }
            finally { busy = false; }
        }

        public void CompleteReveal()
        {
            if (phase != HeadquartersB0Phase.Revealing || busy || profile == null || host == null) return;
            busy = true; cue = null;
            try
            {
                HeadquartersResponse read = host.Reload();
                if (!read.Succeeded || read.Snapshot == null) { Fail(read.Failure); return; }
                if (acknowledgements.Confirm(profile, read.Snapshot) != RevealAcknowledgementWriteStatus.Confirmed ||
                    acknowledgements.Read(profile, read.Snapshot) != RevealAcknowledgementStatus.Confirmed)
                { Fail(HeadquartersFailure.StoreFailure); return; }
                visible = read.Snapshot.DeepCopy();
                if (pending.ContainsKey(Slot)) { Fail(HeadquartersFailure.ReloadRequired); return; }
                phase = HeadquartersB0Phase.Ready; failure = HeadquartersFailure.None; Publish();
            }
            catch (Exception error) when (IsLocalFailure(error)) { Fail(HeadquartersFailure.StoreFailure); }
            finally { busy = false; }
        }

        public void SetOffline(bool value) { offline = value; Publish(); }

        public bool ApplyCare(CareKind kind)
        {
            if (!Enum.IsDefined(typeof(CareKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (!State.CanCare || busy || host == null || profile == null || visible == null) return false;
            var command = new CareCommand(nextEvent(), profile.ProfileId, visible.HeroId, kind, clock.UtcNow);
            pending.Add(Slot, command); // An uncertain save must reuse this exact immutable command.
            return Execute(command);
        }

        public bool RetryPending()
        {
            if (busy || phase == HeadquartersB0Phase.Paused) return false;
            if (!pending.TryGetValue(Slot, out CareCommand command)) { Reload(); return false; }
            cue = null; busy = true;
            try
            {
                if (host == null || profile == null)
                {
                    // A SelectProfile load/factory exception invalidates the binding, not
                    // the selected slot or its immutable pending command. Never bind from B's command.
                    host = null; profile = profiles(Slot);
                    if (profile == null) { Fail(HeadquartersFailure.NotFound); return false; }
                    if (command.ProfileId != profile.ProfileId || command.HeroId != profile.Assignment.HeroId)
                    { Fail(HeadquartersFailure.ForeignProfile); return false; }
                    host = new HeadquartersHost(profile.ProfileId, stores(profile), rules);
                }
                if (command.ProfileId != profile.ProfileId || command.HeroId != profile.Assignment.HeroId)
                { Fail(HeadquartersFailure.ForeignProfile); return false; }
                HeadquartersResponse read = host.Reload();
                if (!read.Succeeded || read.Snapshot == null) { Fail(read.Failure); return false; }
                // Reload has found an existing validated snapshot; this check cannot
                // create an arrival and rejects a wrong assignment before any care replay.
                HeadquartersResponse assignment = host.EnsureArrival(profile.Assignment, clock.UtcNow);
                if (!assignment.Succeeded) { Fail(assignment.Failure); return false; }
                // ApplyCare reconciles the event ledger before it considers UTC/day rules.
                return Execute(command);
            }
            catch (Exception error) when (IsLocalFailure(error)) { Fail(HeadquartersFailure.StoreFailure); return false; }
            finally { busy = false; }
        }

        public void Reload()
        {
            if (busy || phase == HeadquartersB0Phase.Paused) return;
            cue = null; busy = true; phase = HeadquartersB0Phase.Loading; Publish();
            try
            {
                if (profile == null || host == null)
                {
                    profile = profiles(Slot);
                    host = profile == null ? null : new HeadquartersHost(profile.ProfileId, stores(profile), rules);
                }
                LoadSelected(true);
            }
            catch (Exception error) when (IsLocalFailure(error)) { Fail(HeadquartersFailure.StoreFailure); }
            finally { busy = false; }
        }

        public void Pause()
        {
            suspended = true; cue = null; phase = HeadquartersB0Phase.Paused; Publish();
        }

        public void Resume()
        {
            if (phase != HeadquartersB0Phase.Paused) return;
            suspended = false;
            phase = HeadquartersB0Phase.Loading; Reload();
        }

        private void LoadSelected(bool allowArrival)
        {
            if (profile == null || host == null)
            {
                phase = HeadquartersB0Phase.Empty; failure = HeadquartersFailure.NotFound; Publish(); return;
            }
            HeadquartersResponse loaded = host.Reload();
            if (!loaded.Succeeded)
            {
                if (loaded.Failure != HeadquartersFailure.NotFound) { Fail(loaded.Failure); return; }
                RevealAcknowledgementStatus orphan = acknowledgements.Read(profile, null);
                if (orphan != RevealAcknowledgementStatus.Missing)
                {
                    Fail(orphan == RevealAcknowledgementStatus.Failure ?
                        HeadquartersFailure.StoreFailure : HeadquartersFailure.CorruptSnapshot); return;
                }
                if (pending.ContainsKey(Slot)) { Fail(HeadquartersFailure.ReloadRequired); return; }
                if (!allowArrival)
                {
                    phase = HeadquartersB0Phase.Empty; failure = HeadquartersFailure.NotFound; Publish(); return;
                }
                HeadquartersResponse arrival = host.EnsureArrival(profile.Assignment, clock.UtcNow);
                if (!arrival.Succeeded || arrival.Snapshot == null || !Readback(arrival.Snapshot))
                { Fail(arrival.Succeeded ? HeadquartersFailure.StoreFailure : arrival.Failure); return; }
                visible = arrival.Snapshot.DeepCopy(); phase = HeadquartersB0Phase.Revealing;
                failure = HeadquartersFailure.None; Publish(); return;
            }
            HeadquartersResponse assignment = host.EnsureArrival(profile.Assignment, clock.UtcNow);
            if (!assignment.Succeeded) { Fail(assignment.Failure); return; }
            if (loaded.Snapshot == null) { Fail(HeadquartersFailure.CorruptSnapshot); return; }
            RevealAcknowledgementStatus acknowledgement = acknowledgements.Read(profile, loaded.Snapshot);
            if (acknowledgement != RevealAcknowledgementStatus.Missing &&
                acknowledgement != RevealAcknowledgementStatus.Confirmed)
            {
                Fail(acknowledgement == RevealAcknowledgementStatus.Failure ?
                    HeadquartersFailure.StoreFailure : HeadquartersFailure.CorruptSnapshot); return;
            }
            if (acknowledgement == RevealAcknowledgementStatus.Missing)
            {
                visible = loaded.Snapshot.DeepCopy(); phase = HeadquartersB0Phase.Revealing;
                failure = HeadquartersFailure.None; Publish(); return;
            }
            if (pending.ContainsKey(Slot))
            {
                // Keep the last known display until the explicit retry determines the result.
                visible = loaded.Snapshot?.DeepCopy(); Fail(HeadquartersFailure.ReloadRequired); return;
            }
            HeadquartersResponse returned = host.ObserveReturn(clock.UtcNow);
            if (!returned.Succeeded || returned.Snapshot == null || !Readback(returned.Snapshot))
            { Fail(returned.Succeeded ? HeadquartersFailure.StoreFailure : returned.Failure); return; }
            visible = returned.Snapshot.DeepCopy(); phase = HeadquartersB0Phase.Ready;
            failure = HeadquartersFailure.None; Publish();
        }

        private bool Execute(CareCommand command)
        {
            if (host == null || profile == null) return false;
            busy = true; cue = null; phase = HeadquartersB0Phase.Loading; Publish();
            try
            {
                HeadquartersResponse result = host.ApplyCare(command, clock.UtcNow);
                CareReceipt? receipt = result.CareReceipt;
                if (!result.Succeeded || result.Snapshot == null || receipt == null)
                {
                    if (!ReleaseVerifiedTerminalNoncommit(command, result.Failure)) Fail(result.Failure);
                    return false;
                }
                if (receipt.XpDelta != 0 || receipt.SparksDelta != 0 || receipt.ExpeditionProgressDelta != 0 ||
                    !Readback(result.Snapshot))
                { Fail(HeadquartersFailure.StoreFailure); return false; }
                visible = result.Snapshot.DeepCopy(); pending.Remove(Slot);
                RevealAcknowledgementStatus ack = acknowledgements.Read(profile, result.Snapshot);
                if (ack != RevealAcknowledgementStatus.Confirmed)
                {
                    if (ack == RevealAcknowledgementStatus.Missing)
                    { phase = HeadquartersB0Phase.Revealing; failure = HeadquartersFailure.None; Publish(); return true; }
                    Fail(ack == RevealAcknowledgementStatus.Failure ?
                        HeadquartersFailure.StoreFailure : HeadquartersFailure.CorruptSnapshot); return false;
                }
                failure = HeadquartersFailure.None; phase = HeadquartersB0Phase.Ready;
                cue = result.IdempotentReplay ? CareReactionCue.RepeatAcknowledged : receipt.Reaction;
                cueSequence = checked(cueSequence + 1); Publish(); return true;
            }
            catch (Exception error) when (IsLocalFailure(error))
            { Fail(HeadquartersFailure.StoreFailure); return false; }
            finally { busy = false; }
        }

        private bool Readback(HeadquartersSnapshot candidate)
        {
            if (host == null || profile == null) return false;
            HeadquartersResponse read = host.Reload();
            if (!read.Succeeded || read.Snapshot == null ||
                !codec.TryEncode(profile.ProfileId, candidate, out byte[] expected, out _) ||
                !codec.TryEncode(profile.ProfileId, read.Snapshot, out byte[] actual, out _) ||
                expected.Length != actual.Length) return false;
            for (int index = 0; index < expected.Length; index++) if (expected[index] != actual[index]) return false;
            return true;
        }

        private bool ReleaseVerifiedTerminalNoncommit(CareCommand command, HeadquartersFailure reason)
        {
            if (host == null || profile == null || (reason != HeadquartersFailure.PastUtcDay &&
                reason != HeadquartersFailure.ForeignProfile && reason != HeadquartersFailure.ForeignHero)) return false;
            HeadquartersResponse read = host.Reload();
            if (!read.Succeeded || read.Snapshot == null) return false;
            foreach (PersistedCareEvent existing in read.Snapshot.EventLedger)
                if (existing.EventId == command.EventId) return false;
            // No automatic replacement command. Only a later explicit player action gets a new ID.
            pending.Remove(Slot); visible = read.Snapshot.DeepCopy(); cue = null; failure = reason;
            RevealAcknowledgementStatus ack = acknowledgements.Read(profile, read.Snapshot);
            if (ack == RevealAcknowledgementStatus.Confirmed) phase = HeadquartersB0Phase.Ready;
            else if (ack == RevealAcknowledgementStatus.Missing) phase = HeadquartersB0Phase.Revealing;
            else { Fail(ack == RevealAcknowledgementStatus.Failure ?
                HeadquartersFailure.StoreFailure : HeadquartersFailure.CorruptSnapshot); return true; }
            Publish(); return true;
        }

        private void Fail(HeadquartersFailure reason)
        {
            cue = null; failure = reason == HeadquartersFailure.None ? HeadquartersFailure.StoreFailure : reason;
            phase = HeadquartersB0Phase.Error; Publish();
        }
        private void Publish()
        {
            if (suspended) { phase = HeadquartersB0Phase.Paused; cue = null; }
            Changed?.Invoke(State);
        }
        private static bool IsLocalFailure(Exception error) => error is IOException ||
            error is UnauthorizedAccessException || error is NotSupportedException || error is SecurityException;

    }
}
