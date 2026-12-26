#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Dvoroviki.Headquarters.Tests.PlayMode
{
    public sealed partial class HeadquartersB0UiLifecycleTests
    {
        public enum RetryFault { Io, Security, Corrupt, ForeignSnapshot, ForeignBinding }

        [Test]
        public void SyntheticProfilesRevealOnceAndStayIsolated()
        {
            var fixture = new Fixture();
            HeadquartersB0Controller controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Revealing, controller.State.Phase);
            HeroId heroA = controller.State.Snapshot!.HeroId;
            Assert.AreEqual(1, controller.State.Snapshot.Level);
            controller.CompleteReveal();
            Assert.IsTrue(controller.ApplyCare(CareKind.Feed));
            long aRevision = controller.State.Snapshot!.Revision;
            controller.SelectProfile(SyntheticProfileSlot.B);
            Assert.AreEqual(HeadquartersB0Phase.Revealing, controller.State.Phase);
            Assert.AreNotEqual(heroA, controller.State.Snapshot!.HeroId);
            Assert.AreEqual(0, controller.State.Snapshot.CareEventCount);
            controller.CompleteReveal();
            controller.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Ready, controller.State.Phase);
            Assert.AreEqual(heroA, controller.State.Snapshot!.HeroId);
            Assert.AreEqual(aRevision, controller.State.Snapshot.Revision);
            Assert.AreEqual(1, controller.State.Snapshot.CareEventCount);
        }

        [Test]
        public void FourCareActionsOnlyUseConfirmedHostReceipts()
        {
            var fixture = new Fixture();
            HeadquartersB0Controller controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            foreach (CareKind kind in new[] { CareKind.Feed, CareKind.PlayWithHero, CareKind.Clean, CareKind.Rest })
            {
                Assert.IsTrue(controller.ApplyCare(kind), kind.ToString());
                Assert.IsNotNull(controller.State.Cue);
                Assert.AreEqual(0, controller.State.Snapshot!.TotalXp);
                Assert.AreEqual(0, controller.State.Snapshot.WalletSparks);
            }
            Assert.AreEqual(4, controller.State.Snapshot!.CareEventCount);
            Assert.AreEqual(4, controller.State.Snapshot.EventLedger.Count);
        }

        [Test]
        public void AmbiguousWriteReloadsAndReplaysSameEventWithoutSecondReward()
        {
            var fixture = new Fixture();
            HeadquartersB0Controller controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            MemoryStore store = fixture.Store(SyntheticProfileSlot.A);
            store.FailAfterWriteOnce = true;
            Assert.IsFalse(controller.ApplyCare(CareKind.Feed));
            Assert.AreEqual(HeadquartersB0Phase.Error, controller.State.Phase);
            Assert.IsNull(controller.State.Cue);
            Assert.IsTrue(controller.State.HasPending);
            CareEventId pendingId = controller.PendingCommand!.EventId;
            long writtenRevision = store.Snapshot!.Revision;
            Assert.IsTrue(controller.RetryPending());
            Assert.AreEqual(HeadquartersB0Phase.Ready, controller.State.Phase);
            Assert.AreEqual(CareReactionCue.RepeatAcknowledged, controller.State.Cue);
            Assert.AreEqual(writtenRevision, controller.State.Snapshot!.Revision);
            Assert.AreEqual(1, controller.State.Snapshot.EventLedger.Count);
            Assert.AreEqual(pendingId, controller.State.Snapshot.EventLedger[0].EventId);
            Assert.AreEqual(0, controller.State.Snapshot.TotalXp);
            Assert.AreEqual(0, controller.State.Snapshot.WalletSparks);
        }

        [Test]
        public void RejectedWriteHasNoPositiveCueAndRetryUsesOriginalId()
        {
            var fixture = new Fixture();
            HeadquartersB0Controller controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            fixture.Store(SyntheticProfileSlot.A).RejectOnce = true;
            Assert.IsFalse(controller.ApplyCare(CareKind.PlayWithHero));
            Assert.IsNull(controller.State.Cue);
            CareEventId original = controller.PendingCommand!.EventId;
            Assert.IsTrue(controller.RetryPending());
            Assert.AreEqual(original, controller.State.Snapshot!.EventLedger[0].EventId);
            Assert.AreEqual(CareReactionCue.Played, controller.State.Cue);
        }

        [Test]
        public void SevenDayReturnRetainsIdentityAndProgressAndPauseDoesNotCare()
        {
            var fixture = new Fixture();
            HeadquartersB0Controller controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            Assert.IsTrue(controller.ApplyCare(CareKind.Feed));
            HeadquartersSnapshot before = controller.State.Snapshot!;
            controller.Pause();
            Assert.IsFalse(controller.ApplyCare(CareKind.Clean));
            fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddDays(7);
            controller.Resume();
            HeadquartersSnapshot after = controller.State.Snapshot!;
            Assert.AreEqual(HeadquartersB0Phase.Ready, controller.State.Phase);
            Assert.AreEqual(before.ProfileId, after.ProfileId);
            Assert.AreEqual(before.HeroId, after.HeroId);
            Assert.AreEqual(before.BondState, after.BondState);
            Assert.AreEqual(before.TotalXp, after.TotalXp);
            Assert.AreEqual(before.Level, after.Level);
            Assert.AreEqual(before.HeroTrust, after.HeroTrust);
            Assert.AreEqual(before.WalletSparks, after.WalletSparks);
            Assert.AreEqual(before.CareEventCount, after.CareEventCount);
        }

        [Test]
        public void ReopenedControllerKeepsThePersistedHeroAndLedger()
        {
            var fixture = new Fixture();
            fixture.Controller.SelectProfile(SyntheticProfileSlot.A); fixture.Controller.CompleteReveal();
            Assert.IsTrue(fixture.Controller.ApplyCare(CareKind.Clean));
            HeadquartersSnapshot before = fixture.Controller.State.Snapshot!;
            HeadquartersB0Controller reopened = fixture.Reopen();
            reopened.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Ready, reopened.State.Phase);
            HeadquartersSnapshot after = reopened.State.Snapshot!;
            Assert.AreEqual(before.HeroId, after.HeroId);
            Assert.AreEqual(before.Revision, after.Revision);
            Assert.AreEqual(before.HeroTrust, after.HeroTrust);
            Assert.AreEqual(before.EventLedger[0].EventId, after.EventLedger[0].EventId);
            Assert.IsNull(reopened.State.Cue);
        }

        [Test]
        public void CorruptionIsErrorAndMissingFixtureIsEmptyNeitherMintsAHero()
        {
            var fixture = new Fixture();
            fixture.Store(SyntheticProfileSlot.A).CorruptReads = true;
            fixture.Controller.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Error, fixture.Controller.State.Phase);
            Assert.AreEqual(HeadquartersFailure.CorruptSnapshot, fixture.Controller.State.Failure);
            Assert.IsNull(fixture.Store(SyntheticProfileSlot.A).Snapshot);
            int storeCalls = 0;
            var empty = new HeadquartersB0Controller(Rules(), fixture.Clock,
                profile => { storeCalls++; return fixture.Store(SyntheticProfileSlot.A); }, fixture.Acknowledgements, slot => null);
            empty.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Empty, empty.State.Phase);
            Assert.AreEqual(0, storeCalls);
            Assert.IsNull(empty.State.Cue);
        }

        [Test]
        public void CasConflictAndReadbackFailureKeepPriorVisibleRevisionUntilReconciled()
        {
            foreach (bool readback in new[] { false, true })
            {
                var fixture = new Fixture();
                HeadquartersB0Controller controller = fixture.Controller;
                controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
                long before = controller.State.Snapshot!.Revision;
                MemoryStore store = fixture.Store(SyntheticProfileSlot.A);
                if (readback) store.FailReadAfterNextWrite = true; else store.ConflictOnce = true;
                Assert.IsFalse(controller.ApplyCare(CareKind.Rest));
                Assert.AreEqual(before, controller.State.Snapshot!.Revision);
                Assert.IsNull(controller.State.Cue);
                CareEventId original = controller.PendingCommand!.EventId;
                Assert.IsTrue(controller.RetryPending());
                Assert.AreEqual(1, controller.State.Snapshot!.CareEventCount);
                Assert.AreEqual(original, controller.State.Snapshot.EventLedger[0].EventId);
            }
        }

        [Test]
        public void ProfileSwitchDoesNotLoseAnUncertainCommandAndRetryIoErrorFailsClosed()
        {
            var fixture = new Fixture();
            HeadquartersB0Controller controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            MemoryStore store = fixture.Store(SyntheticProfileSlot.A);
            store.FailAfterWriteOnce = true;
            Assert.IsFalse(controller.ApplyCare(CareKind.Feed));
            CareEventId id = controller.PendingCommand!.EventId;
            controller.SelectProfile(SyntheticProfileSlot.B); controller.CompleteReveal();
            Assert.IsFalse(controller.State.HasPending);
            controller.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(id, controller.PendingCommand!.EventId);
            store.ThrowNextLoad = true;
            Assert.IsFalse(controller.RetryPending());
            Assert.IsNull(controller.State.Cue);
            Assert.IsTrue(controller.State.HasPending);
            Assert.IsTrue(controller.RetryPending());
            Assert.AreEqual(1, controller.State.Snapshot!.CareEventCount);
        }

        [Test]
        public void PauseDuringWriteSuppressesCueAndDoesNotCreateAnotherCareEvent()
        {
            var fixture = new Fixture();
            HeadquartersB0Controller controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            fixture.Store(SyntheticProfileSlot.A).AfterWrite = controller.Pause;
            Assert.IsTrue(controller.ApplyCare(CareKind.Feed));
            Assert.AreEqual(HeadquartersB0Phase.Paused, controller.State.Phase);
            Assert.IsNull(controller.State.Cue);
            fixture.Store(SyntheticProfileSlot.A).AfterWrite = null;
            controller.Resume();
            Assert.AreEqual(1, controller.State.Snapshot!.CareEventCount);
            Assert.IsNull(controller.State.Cue);
        }

        [Test]
        public void PresenterShowsLocalOfflineConfirmationButNeverSavedOnFailure()
        {
            var fixture = new Fixture();
            var screen = new ScreenRecorder();
            using (var presenter = new HeadquartersB0Presenter(fixture.Controller, screen))
            {
                presenter.Select(SyntheticProfileSlot.A); presenter.CompleteReveal(); presenter.SetOffline(true);
                Assert.That(screen.Last!.Status, Does.Contain("офлайн"));
                Assert.That(screen.Last.Status, Does.Contain("на этом устройстве"));
                fixture.Store(SyntheticProfileSlot.A).RejectOnce = true;
                presenter.Care(CareKind.Rest);
                Assert.That(screen.Last.Status, Does.Not.Contain("Сохранено"));
                Assert.AreEqual(string.Empty, screen.Last.Reaction);
            }
        }

        [Test]
        public void RevealSurvivesPauseSwitchAndReopenUntilDurableAcknowledgement()
        {
            var fixture = new Fixture(); var controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A);
            var before = controller.State.Snapshot!;
            controller.Pause(); controller.Resume();
            Assert.AreEqual(HeadquartersB0Phase.Revealing, controller.State.Phase);
            controller.SelectProfile(SyntheticProfileSlot.B); controller.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Revealing, controller.State.Phase);
            var reopened = fixture.Reopen(); reopened.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Revealing, reopened.State.Phase);
            reopened.CompleteReveal();
            Assert.AreEqual(HeadquartersB0Phase.Ready, reopened.State.Phase);
            var codec = new HeadquartersLocalCodec(new SyntheticProfileProvider(), Rules());
            Assert.IsTrue(codec.TryEncode(before.ProfileId, before, out byte[] original, out _));
            Assert.IsTrue(codec.TryEncode(before.ProfileId, reopened.State.Snapshot!, out byte[] after, out _));
            CollectionAssert.AreEqual(original, after, "Ack must not change any domain field");
            var afterAckReopen = fixture.Reopen(); afterAckReopen.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Ready, afterAckReopen.State.Phase);
            Assert.AreEqual(before.HeroId, afterAckReopen.State.Snapshot!.HeroId);
        }

        [Test]
        public void AmbiguousArrivalReadbackDoesNotSkipFirstReveal()
        {
            var fixture = new Fixture();
            fixture.Store(SyntheticProfileSlot.A).FailReadAfterNextWrite = true;
            fixture.Controller.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Error, fixture.Controller.State.Phase);
            HeroId hero = fixture.Store(SyntheticProfileSlot.A).Snapshot!.HeroId;
            fixture.Controller.Reload();
            Assert.AreEqual(HeadquartersB0Phase.Revealing, fixture.Controller.State.Phase);
            Assert.AreEqual(hero, fixture.Controller.State.Snapshot!.HeroId);
            Assert.AreEqual(1, fixture.Controller.State.Snapshot.Revision);
        }

        [Test]
        public void AckFailureAndOrphanNeverSilentlyEnterReadyOrCreateAnotherHero()
        {
            var fixture = new Fixture(); var controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A);
            fixture.Acknowledgements.RejectConfirmOnce = true;
            controller.CompleteReveal();
            Assert.AreEqual(HeadquartersB0Phase.Error, controller.State.Phase);
            Assert.IsNull(controller.State.Cue);
            controller.Reload();
            Assert.AreEqual(HeadquartersB0Phase.Revealing, controller.State.Phase);
            controller.CompleteReveal();
            Assert.AreEqual(HeadquartersB0Phase.Ready, controller.State.Phase);
            fixture.Store(SyntheticProfileSlot.A).ForgetOnlyTestSnapshot();
            controller.Reload();
            Assert.AreEqual(HeadquartersB0Phase.Error, controller.State.Phase);
            Assert.IsNull(fixture.Store(SyntheticProfileSlot.A).Snapshot);
            Assert.IsNull(controller.State.Cue);
        }

        [Test]
        public void LostAckReadbackReconcilesOnReloadWithoutSecondArrival()
        {
            var fixture = new Fixture(); var controller = fixture.Controller;
            controller.SelectProfile(SyntheticProfileSlot.A);
            HeadquartersSnapshot before = controller.State.Snapshot!;
            fixture.Acknowledgements.FailReadAfterConfirmOnce = true;
            controller.CompleteReveal();
            Assert.AreEqual(HeadquartersB0Phase.Error, controller.State.Phase);
            Assert.IsNull(controller.State.Cue);
            controller.Reload();
            Assert.AreEqual(HeadquartersB0Phase.Ready, controller.State.Phase);
            Assert.AreEqual(before.Revision, controller.State.Snapshot!.Revision);
            Assert.AreEqual(before.HeroId, controller.State.Snapshot.HeroId);
            Assert.AreEqual(0, controller.State.Snapshot.EventLedger.Count);
        }

        [Test]
        public void CorruptOrDeniedAcknowledgementReadBlocksCareWithoutReassignment()
        {
            foreach (RevealAcknowledgementStatus status in new[]
                { RevealAcknowledgementStatus.Corrupt, RevealAcknowledgementStatus.Failure })
            {
                var fixture = new Fixture(); var controller = fixture.Controller;
                controller.SelectProfile(SyntheticProfileSlot.A);
                HeroId hero = controller.State.Snapshot!.HeroId;
                fixture.Acknowledgements.ForcedRead = status;
                controller.Reload();
                Assert.AreEqual(HeadquartersB0Phase.Error, controller.State.Phase);
                Assert.IsFalse(controller.State.CanCare);
                Assert.IsFalse(controller.ApplyCare(CareKind.Feed));
                Assert.AreEqual(hero, fixture.Store(SyntheticProfileSlot.A).Snapshot!.HeroId);
                Assert.AreEqual(1, fixture.Store(SyntheticProfileSlot.A).Snapshot!.Revision);
            }
        }

        [Test]
        public void TerminalUncommittedCareAcrossUtcMidnightAllowsOnlyANewExplicitAction()
        {
            var fixture = new Fixture(); var controller = fixture.Controller;
            fixture.Clock.UtcNow = new DateTimeOffset(2026, 9, 23, 23, 59, 59, TimeSpan.Zero);
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            long before = controller.State.Snapshot!.Revision;
            fixture.Store(SyntheticProfileSlot.A).RejectOnce = true;
            Assert.IsFalse(controller.ApplyCare(CareKind.Feed));
            CareEventId original = controller.PendingCommand!.EventId;
            fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddSeconds(2);
            controller.Reload(); Assert.IsTrue(controller.State.HasPending);
            Assert.IsFalse(controller.RetryPending());
            Assert.IsFalse(controller.State.HasPending);
            Assert.IsTrue(controller.State.CanCare);
            Assert.AreEqual(HeadquartersFailure.PastUtcDay, controller.State.Failure);
            Assert.AreEqual(before, controller.State.Snapshot!.Revision);
            Assert.AreEqual(0, controller.State.Snapshot.EventLedger.Count);
            Assert.IsNull(controller.State.Cue);
            Assert.IsTrue(controller.ApplyCare(CareKind.Feed));
            Assert.AreEqual(1, controller.State.Snapshot!.EventLedger.Count);
            Assert.AreNotEqual(original, controller.State.Snapshot.EventLedger[0].EventId);
            Assert.AreEqual(0, controller.State.Snapshot.TotalXp);
        }

        [Test]
        public void UnknownCommitAcrossMidnightKeepsOriginalEventUntilLedgerReadSucceeds()
        {
            var fixture = new Fixture(); var controller = fixture.Controller;
            fixture.Clock.UtcNow = new DateTimeOffset(2026, 9, 23, 23, 59, 59, TimeSpan.Zero);
            controller.SelectProfile(SyntheticProfileSlot.A); controller.CompleteReveal();
            var store = fixture.Store(SyntheticProfileSlot.A); store.FailAfterWriteOnce = true;
            Assert.IsFalse(controller.ApplyCare(CareKind.Feed));
            CareEventId original = controller.PendingCommand!.EventId;
            var committed = store.Snapshot!;
            fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddSeconds(2); store.ThrowNextLoad = true;
            Assert.IsFalse(controller.RetryPending());
            Assert.AreEqual(original, controller.PendingCommand!.EventId);
            Assert.IsTrue(controller.RetryPending());
            Assert.AreEqual(committed.Revision, controller.State.Snapshot!.Revision);
            Assert.AreEqual(committed.HeroTrust, controller.State.Snapshot.HeroTrust);
            Assert.AreEqual(1, controller.State.Snapshot.EventLedger.Count);
            Assert.AreEqual(original, controller.State.Snapshot.EventLedger[0].EventId);
        }

        [Test]
        public void SecurityExceptionFromStoreFactoryIsATypedErrorNotAFalseReady()
        {
            var fixture = new Fixture();
            var controller = new HeadquartersB0Controller(Rules(), fixture.Clock,
                profile => throw new SecurityException("Explicit owned test access failure"), fixture.Acknowledgements);
            controller.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual(HeadquartersB0Phase.Error, controller.State.Phase);
            Assert.AreEqual(HeadquartersFailure.StoreFailure, controller.State.Failure);
            Assert.IsNull(controller.State.Cue);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PresenterRetryRebindsAfterSelectProfileLoadFaultAndKeepsOriginalEvent(bool committed)
        {
            var fixture = new Fixture(); var screen = new ScreenRecorder();
            using (var presenter = new HeadquartersB0Presenter(fixture.Controller, screen))
            {
                presenter.Select(SyntheticProfileSlot.A); presenter.CompleteReveal();
                MemoryStore a = fixture.Store(SyntheticProfileSlot.A);
                if (committed) a.FailAfterWriteOnce = true; else a.RejectOnce = true;
                presenter.Care(CareKind.Feed);
                CareCommand original = fixture.Controller.PendingCommand!;
                HeadquartersSnapshot beforeRetry = a.Snapshot!;
                presenter.Select(SyntheticProfileSlot.B);
                presenter.Retry(); // B has no pending action; A's event must not be applied to B.
                Assert.AreEqual(0, fixture.Store(SyntheticProfileSlot.B).Snapshot!.CareEventCount);
                Assert.IsFalse(fixture.Controller.State.HasPending);
                a.ThrowNextLoad = true; presenter.Select(SyntheticProfileSlot.A);
                Assert.AreEqual(HeadquartersB0Phase.Error, screen.Last!.State.Phase);
                Assert.AreEqual(original.EventId, fixture.Controller.PendingCommand!.EventId);
                Assert.IsNull(screen.Last.State.Cue);
                presenter.Retry(); // This direct action must restore null host/profile, not no-op.
                HeadquartersSnapshot after = fixture.Controller.State.Snapshot!;
                Assert.AreEqual(HeadquartersB0Phase.Ready, screen.Last.State.Phase);
                Assert.IsFalse(fixture.Controller.State.HasPending);
                Assert.AreEqual(1, after.EventLedger.Count);
                Assert.AreEqual(original.EventId, after.EventLedger[0].EventId);
                Assert.AreEqual(original.OccurredAtUtc, after.EventLedger[0].OccurredAtUtc);
                Assert.AreEqual(committed ? beforeRetry.Revision : beforeRetry.Revision + 1, after.Revision);
                Assert.AreEqual(committed ? beforeRetry.HeroTrust : beforeRetry.HeroTrust + 2, after.HeroTrust);
                Assert.AreEqual(0, after.TotalXp); Assert.AreEqual(0, after.WalletSparks);
                Assert.AreEqual(0, fixture.Store(SyntheticProfileSlot.B).Snapshot!.CareEventCount);
            }
        }

        [TestCase(RetryFault.Io)]
        [TestCase(RetryFault.Security)]
        [TestCase(RetryFault.Corrupt)]
        [TestCase(RetryFault.ForeignSnapshot)]
        [TestCase(RetryFault.ForeignBinding)]
        public void DirectPresenterRetryAfterRebindFaultKeepsPendingAndRejectsForeignData(RetryFault fault)
        {
            var fixture = new Fixture(); var screen = new ScreenRecorder();
            using (var presenter = new HeadquartersB0Presenter(fixture.Controller, screen))
            {
                presenter.Select(SyntheticProfileSlot.A); presenter.CompleteReveal();
                MemoryStore a = fixture.Store(SyntheticProfileSlot.A); a.FailAfterWriteOnce = true;
                presenter.Care(CareKind.Rest);
                CareCommand original = fixture.Controller.PendingCommand!;
                HeadquartersSnapshot committed = a.Snapshot!;
                presenter.Select(SyntheticProfileSlot.B);
                a.ThrowNextLoad = true; presenter.Select(SyntheticProfileSlot.A);
                switch (fault)
                {
                    case RetryFault.Io: a.ThrowNextLoad = true; break;
                    case RetryFault.Security: a.ThrowSecurityNextLoad = true; break;
                    case RetryFault.Corrupt: a.CorruptReads = true; break;
                    case RetryFault.ForeignSnapshot: a.ReadOverride = fixture.Store(SyntheticProfileSlot.B).Snapshot; break;
                    case RetryFault.ForeignBinding: fixture.OverrideProfileA = SyntheticProfileSlot.B; break;
                }
                presenter.Retry();
                Assert.AreEqual(HeadquartersB0Phase.Error, screen.Last!.State.Phase);
                Assert.IsTrue(screen.Last.State.HasPending); Assert.IsNull(screen.Last.State.Cue);
                Assert.AreEqual(original.EventId, fixture.Controller.PendingCommand!.EventId);
                Assert.AreEqual(original.OccurredAtUtc, fixture.Controller.PendingCommand.OccurredAtUtc);
                Assert.AreEqual(committed.Revision, a.Snapshot!.Revision);
                Assert.AreEqual(committed.HeroTrust, a.Snapshot.HeroTrust);
                Assert.AreEqual(0, fixture.Store(SyntheticProfileSlot.B).Snapshot!.CareEventCount);
                a.CorruptReads = false; a.ReadOverride = null; fixture.OverrideProfileA = null;
                presenter.Retry();
                Assert.AreEqual(HeadquartersB0Phase.Ready, screen.Last.State.Phase);
                Assert.AreEqual(original.EventId, fixture.Controller.State.Snapshot!.EventLedger[0].EventId);
                Assert.AreEqual(committed.Revision, fixture.Controller.State.Snapshot.Revision);
            }
        }

        [Test]
        public void DirectPresenterRetryRebindsAfterAFactorySecurityFailure()
        {
            var fixture = new Fixture(); var screen = new ScreenRecorder();
            using (var presenter = new HeadquartersB0Presenter(fixture.Controller, screen))
            {
                presenter.Select(SyntheticProfileSlot.A); presenter.CompleteReveal();
                fixture.Store(SyntheticProfileSlot.A).FailAfterWriteOnce = true; presenter.Care(CareKind.Clean);
                CareEventId id = fixture.Controller.PendingCommand!.EventId;
                long revision = fixture.Store(SyntheticProfileSlot.A).Snapshot!.Revision;
                presenter.Select(SyntheticProfileSlot.B);
                fixture.ThrowFactoryAOnce = true; presenter.Select(SyntheticProfileSlot.A);
                Assert.AreEqual(HeadquartersB0Phase.Error, screen.Last!.State.Phase);
                presenter.Retry();
                Assert.AreEqual(HeadquartersB0Phase.Ready, screen.Last.State.Phase);
                Assert.AreEqual(id, screen.Last.State.Snapshot!.EventLedger[0].EventId);
                Assert.AreEqual(revision, screen.Last.State.Snapshot.Revision);
            }
        }

        [Test]
        public void PresenterRetryAfterRebindReleasesOnlyVerifiedPastUtcDayWithoutAutoCare()
        {
            var fixture = new Fixture(); var screen = new ScreenRecorder();
            fixture.Clock.UtcNow = new DateTimeOffset(2026, 9, 23, 23, 59, 59, TimeSpan.Zero);
            using (var presenter = new HeadquartersB0Presenter(fixture.Controller, screen))
            {
                presenter.Select(SyntheticProfileSlot.A); presenter.CompleteReveal();
                MemoryStore a = fixture.Store(SyntheticProfileSlot.A); long revision = a.Snapshot!.Revision;
                a.RejectOnce = true; presenter.Care(CareKind.Rest);
                CareEventId original = fixture.Controller.PendingCommand!.EventId;
                presenter.Select(SyntheticProfileSlot.B);
                a.ThrowNextLoad = true; presenter.Select(SyntheticProfileSlot.A);
                fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddSeconds(2);
                presenter.Retry();
                Assert.AreEqual(HeadquartersB0Phase.Ready, screen.Last!.State.Phase);
                Assert.AreEqual(HeadquartersFailure.PastUtcDay, screen.Last.State.Failure);
                Assert.IsFalse(screen.Last.State.HasPending); Assert.IsNull(screen.Last.State.Cue);
                Assert.That(screen.Last.Status, Does.Not.Contain("Сохранено"));
                Assert.AreEqual(revision, a.Snapshot!.Revision); Assert.AreEqual(0, a.Snapshot.EventLedger.Count);
                presenter.Care(CareKind.Rest); // Only this new explicit action creates the new event.
                Assert.AreEqual(1, a.Snapshot!.EventLedger.Count);
                Assert.AreNotEqual(original, a.Snapshot.EventLedger[0].EventId);
                Assert.AreEqual(0, fixture.Store(SyntheticProfileSlot.B).Snapshot!.CareEventCount);
            }
        }

        [UnityTest]
        public IEnumerator VisibleViewPreservesSemanticNamesReducedEffectsAndDisabledRoutes()
        {
            var fixture = new Fixture();
            var root = new GameObject("B0UiOwnedFixture");
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f));
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                // This test sprite is not V4 or art acceptance; exact V4 provenance is a separate gate.
                view.SetCourtyardV4(sprite);
                HeadquartersV2Layout l = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, l.SafeTop, l.Width, l.Height - l.SafeTop - l.SafeBottom), 1f);
                view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                yield return null;
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/Care0").gameObject.activeSelf);
                view.OpenCare(); yield return null;
                Assert.AreEqual(HeadquartersG3Panel.Care, view.OpenPanel);
                Assert.GreaterOrEqual(root.GetComponentsInChildren<HeadquartersAccessibleName>(true).Length, 8);
                Assert.AreEqual(7, root.GetComponentsInChildren<HeadquartersB0Pictograms>(true).Length);
                HeadquartersB0Pictograms[] pictograms =
                    root.GetComponentsInChildren<HeadquartersB0Pictograms>(true);
                foreach (HeadquartersB0Pictograms graphic in pictograms)
                {
                    Assert.IsNotNull(graphic.GetComponent<CanvasRenderer>(),
                        graphic.SemanticName + " must have the UGUI CanvasRenderer dependency");
                    Debug.Log("[DV-MESH-LIFECYCLE] phase=after-normal-frame pictogram=" + graphic.SemanticName +
                        " active=" + graphic.isActiveAndEnabled +
                        " canvasActive=" + (graphic.canvas != null && graphic.canvas.isActiveAndEnabled) +
                        " cull=" + graphic.canvasRenderer.cull +
                        " rect=" + graphic.rectTransform.rect +
                        " meshVertices=" + graphic.LastMeshVertexCount);
                }
                Canvas.ForceUpdateCanvases();
                foreach (HeadquartersB0Pictograms graphic in pictograms)
                {
                    graphic.Rebuild(CanvasUpdate.PreRender);
                    Debug.Log("[DV-MESH-LIFECYCLE] phase=after-existing-Rebuild pictogram=" + graphic.SemanticName +
                        " activeSelf=" + graphic.gameObject.activeSelf +
                        " activeInHierarchy=" + graphic.gameObject.activeInHierarchy +
                        " enabled=" + graphic.isActiveAndEnabled +
                        " canvasPresent=" + (graphic.canvas != null) +
                        " canvasActive=" + (graphic.canvas != null && graphic.canvas.isActiveAndEnabled) +
                        " cull=" + graphic.canvasRenderer.cull +
                        " rect=" + graphic.rectTransform.rect +
                        " meshVertices=" + graphic.LastMeshVertexCount);
                    LogGraphicsDiagnostic("VisibleView", root, view,
                        HeadquartersG3Layout.For(HeadquartersV2Profile.GalaxyS26Ultra, 1f),
                        new Rect(0, l.SafeTop, l.Width, l.Height - l.SafeTop - l.SafeBottom),
                        fixture.Controller.State.CanCare);
                    Assert.Greater(graphic.LastMeshVertexCount, 0, graphic.SemanticName + " actual mesh path");
                }
                string[] approvedNavigation = { "Дом", "Приключения", "Игры", "Друзья" };
                for (int i = 0; i < 4; i++)
                {
                    Text label = root.transform.Find("HeadquartersB0Canvas/Nav" + i + "/Label").GetComponent<Text>();
                    Assert.AreEqual(approvedNavigation[i], label.text.Replace("\n", string.Empty));
                    Assert.GreaterOrEqual(label.fontSize, 18);
                    Assert.AreEqual(23, root.transform.Find("HeadquartersB0Canvas/Route" + i + "/Label").GetComponent<Text>().fontSize);
                }
                Assert.AreEqual("Забота об Импульсе", root.transform.Find("HeadquartersB0Canvas/CareTitle").GetComponent<Text>().text);
                foreach (HeadquartersAccessibleName name in root.GetComponentsInChildren<HeadquartersAccessibleName>(true))
                    Assert.IsNotEmpty(name.Name);
                foreach (Button button in root.GetComponentsInChildren<Button>(true))
                    if (button.name.StartsWith("Route", StringComparison.Ordinal))
                    {
                        Assert.IsFalse(button.interactable);
                        long count = fixture.Controller.State.Snapshot!.CareEventCount!.Value;
                        button.onClick.Invoke();
                        Assert.AreEqual(count, fixture.Controller.State.Snapshot!.CareEventCount);
                    }
                view.ConfigureReducedEffects(true);
                Assert.IsTrue(fixture.Controller.ApplyCare(CareKind.Feed));
                Text reaction = root.transform.Find("HeadquartersB0Canvas/Reaction").GetComponent<Text>();
                Assert.IsNotEmpty(reaction.text);
                Assert.IsTrue(view.ReducedEffects);
                HeadquartersV2Layout narrow = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyA17);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyA17,
                    new Rect(0, narrow.SafeTop, narrow.Width, narrow.Height - narrow.SafeTop - narrow.SafeBottom), 1f);
                yield return null;
                for (int i = 0; i < 4; i++)
                {
                    Assert.IsNotEmpty(root.transform.Find("HeadquartersB0Canvas/Care" + i + "/Label").GetComponent<Text>().text);
                    Assert.IsTrue(root.transform.Find("HeadquartersB0Canvas/Care" + i + "/CarePictogram").gameObject.activeSelf);
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator G3PanelsBlockBackgroundRestoreFocusAndPreserveFourCareEvents()
        {
            var fixture = new Fixture(); var root = new GameObject("G3PanelFixture");
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.zero);
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                view.SetCourtyardV4(sprite);
                HeadquartersG3Layout layout = HeadquartersG3Layout.For(
                    HeadquartersV2Profile.GalaxyS26Ultra, 1f);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, layout.SafeTop, layout.Width,
                        layout.Height - layout.SafeTop - layout.SafeBottom), 1f);
                view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                yield return null;
                Transform ui = root.transform.Find("HeadquartersB0Canvas");
                Assert.IsTrue(view.LayoutFits);
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.IsFalse(ui.Find("Care0").gameObject.activeSelf);
                Assert.IsFalse(ui.Find("Route2").gameObject.activeSelf);
                ui.Find("Care0").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(0, fixture.Controller.State.Snapshot!.CareEventCount,
                    "A forced hidden-button event must not bypass the closed panel.");
                Button profile = ui.Find("ProfileCard").GetComponent<Button>();
                Assert.IsTrue(profile.interactable);

                ui.Find("MoreLauncher").GetComponent<Button>().onClick.Invoke();
                yield return null; // The next pointer event occurs after modal graphics join the canvas.
                Assert.AreEqual(HeadquartersG3Panel.More, view.OpenPanel);
                Image scrim = ui.Find("ModalScrim").GetComponent<Image>();
                Assert.IsTrue(scrim.gameObject.activeInHierarchy && scrim.raycastTarget);
                Assert.IsFalse(profile.interactable);
                profile.onClick.Invoke();
                Assert.AreEqual(SyntheticProfileSlot.A, fixture.Controller.State.Slot,
                    "A forced background event must not switch the profile under the sheet.");
                Assert.IsFalse(ui.Find("CareLauncher").GetComponent<Button>().interactable);
                Assert.IsTrue(ui.Find("Route2").gameObject.activeSelf);
                Assert.IsFalse(ui.Find("Route2").GetComponent<Button>().interactable);
                Assert.AreEqual(ui.Find("MoreClose").gameObject,
                    EventSystem.current.currentSelectedGameObject);
                Assert.IsTrue(ui.Find("MoreClose").GetComponent<Button>().interactable);
                Assert.AreEqual(Navigation.Mode.None,
                    ui.Find("MoreClose").GetComponent<Button>().navigation.mode);
                Assert.That(ui.Find("MoreClose").GetComponent<HeadquartersAccessibleName>().Name,
                    Does.Contain("Истории и Задачи"));
                Canvas.ForceUpdateCanvases();
                RectTransform profileRect = ui.Find("ProfileCard").GetComponent<RectTransform>();
                var pointer = new PointerEventData(EventSystem.current)
                {
                    button = PointerEventData.InputButton.Left,
                    position = RectTransformUtility.WorldToScreenPoint(null,
                        profileRect.TransformPoint(profileRect.rect.center))
                };
                var hits = new List<RaycastResult>();
                ui.GetComponent<GraphicRaycaster>().Raycast(pointer, hits);
                Debug.Log("[G3-POINTER] profileCenter=" + pointer.position +
                    " insideProfile=" + RectTransformUtility.RectangleContainsScreenPoint(
                        profileRect, pointer.position, null) +
                    " insideScrim=" + RectTransformUtility.RectangleContainsScreenPoint(
                        scrim.rectTransform, pointer.position, null) +
                    " hits=" + string.Join(",", hits.ConvertAll(hit => hit.gameObject.name)));
                Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(
                    scrim.rectTransform, pointer.position, null));
                Assert.IsNotEmpty(hits, "The live GraphicRaycaster must hit the modal layer.");
                Assert.IsTrue(hits[0].gameObject == ui.Find("ModalScrim").gameObject ||
                    hits[0].gameObject == ui.Find("MorePanel").gameObject,
                    "The background profile must be behind a pointer-blocking modal graphic.");
                ExecuteEvents.Execute(hits[0].gameObject, pointer,
                    ExecuteEvents.pointerClickHandler);
                Assert.AreEqual(SyntheticProfileSlot.A, fixture.Controller.State.Slot);
                view.OpenCare(); // A second group cannot be opened over the first.
                Assert.AreEqual(HeadquartersG3Panel.More, view.OpenPanel);
                ui.Find("MoreClose").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.AreEqual(ui.Find("MoreLauncher").gameObject,
                    EventSystem.current.currentSelectedGameObject);
                ui.Find("MoreLauncher").GetComponent<Button>().onClick.Invoke();
                var cancel = new BaseEventData(EventSystem.current);
                Assert.IsTrue(ExecuteEvents.Execute(EventSystem.current.currentSelectedGameObject,
                    cancel, ExecuteEvents.cancelHandler),
                    "The selected Close control must receive the EventSystem Cancel route.");
                Assert.IsTrue(cancel.used);
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.AreEqual(ui.Find("MoreLauncher").gameObject,
                    EventSystem.current.currentSelectedGameObject);
                Assert.IsFalse(view.HandleBack());
                ui.Find("CareLauncher").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Button careClose = ui.Find("CareClose").GetComponent<Button>();
                Assert.AreEqual(careClose, ui.Find("Care0").GetComponent<Button>().FindSelectableOnUp());
                Assert.AreEqual(ui.Find("Care0").GetComponent<Button>(),
                    careClose.FindSelectableOnDown());
                Assert.AreEqual(ui.Find("Care1").GetComponent<Button>(),
                    ui.Find("Care0").GetComponent<Button>().FindSelectableOnRight());
                RectTransform closeRect = careClose.GetComponent<RectTransform>();
                pointer.position = RectTransformUtility.WorldToScreenPoint(null,
                    closeRect.TransformPoint(closeRect.rect.center));
                // The simulated portrait sheet may lie outside the Editor's landscape GameView.
                // Background blocking above is a genuine raycast; Close uses the UI pointer route.
                Assert.IsTrue(ExecuteEvents.Execute(careClose.gameObject, pointer,
                    ExecuteEvents.pointerClickHandler));
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.AreEqual(ui.Find("CareLauncher").gameObject,
                    EventSystem.current.currentSelectedGameObject);

                for (int i = 0; i < 4; i++)
                {
                    ui.Find("CareLauncher").GetComponent<Button>().onClick.Invoke();
                    Assert.AreEqual(HeadquartersG3Panel.Care, view.OpenPanel);
                    Assert.IsFalse(profile.interactable);
                    Assert.AreEqual(ui.Find("Care0").gameObject,
                        EventSystem.current.currentSelectedGameObject);
                    Button action = ui.Find("Care" + i).GetComponent<Button>();
                    Assert.IsTrue(action.gameObject.activeSelf && action.interactable);
                    action.onClick.Invoke();
                    Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                    Assert.AreEqual(i + 1, fixture.Controller.State.Snapshot!.CareEventCount);
                    Assert.IsNotEmpty(ui.Find("Reaction").GetComponent<Text>().text);
                    Assert.AreEqual(ui.Find("CareLauncher").gameObject,
                        EventSystem.current.currentSelectedGameObject);
                }
                profile.onClick.Invoke();
                Assert.AreEqual(SyntheticProfileSlot.B, fixture.Controller.State.Slot);
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                profile.onClick.Invoke();
                Assert.AreEqual(SyntheticProfileSlot.A, fixture.Controller.State.Slot);
                view.OpenCare(); fixture.Controller.Pause();
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.IsFalse(ui.Find("Care0").gameObject.activeSelf);
                Assert.IsNull(EventSystem.current.currentSelectedGameObject);
            }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator G3CareFailureClosesSheetWithoutPositiveFeedback()
        {
            var fixture = new Fixture(); var root = new GameObject("G3FailureFixture");
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.zero);
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                view.SetCourtyardV4(sprite);
                HeadquartersG3Layout layout = HeadquartersG3Layout.For(
                    HeadquartersV2Profile.GalaxyS26Ultra, 1f);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, layout.SafeTop, layout.Width,
                        layout.Height - layout.SafeTop - layout.SafeBottom), 1f);
                view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                yield return null;
                view.OpenCare();
                Assert.AreEqual(HeadquartersG3Panel.Care, view.OpenPanel);
                fixture.Store(SyntheticProfileSlot.A).RejectOnce = true;
                Transform ui = root.transform.Find("HeadquartersB0Canvas");
                ui.Find("Care0").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(HeadquartersB0Phase.Error, fixture.Controller.State.Phase);
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.IsFalse(ui.Find("Care0").gameObject.activeSelf);
                Assert.AreEqual(0, fixture.Controller.State.Snapshot!.CareEventCount);
                Assert.AreEqual(string.Empty, ui.Find("Reaction").GetComponent<Text>().text);
                Assert.That(ui.Find("Status").GetComponent<Text>().text, Does.Not.Contain("Сохранено"));
                Assert.IsNull(EventSystem.current.currentSelectedGameObject);
            }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EarlyLocalRootSecurityFailureStaysVisibleAfterStart()
        {
            var fixture = new Fixture(); var root = new GameObject("Fix1SecurityViewFixture");
            try
            {
                var view = root.AddComponent<HeadquartersB0View>();
                int factoryCalls = 0;
                view.ConfigureLocalDemo(Rules(), fixture.Clock, Path.Combine(Path.GetTempPath(), "fix1-no-io"),
                    (path, provider, codec) => { factoryCalls++; throw new SecurityException("Owned early root fixture"); });
                yield return null;
                Text status = root.transform.Find("HeadquartersB0Canvas/Status").GetComponent<Text>();
                Assert.That(status.text, Does.Contain("Нет доступа"));
                Assert.That(status.text, Does.Not.Contain("Сохранено"));
                Assert.IsFalse(view.IsComposed);
                Button retry = root.transform.Find("HeadquartersB0Canvas/Retry").GetComponent<Button>();
                Assert.IsFalse(retry.gameObject.activeSelf);
                Assert.IsFalse(retry.interactable);
                retry.onClick.Invoke(); // Even a forced event must not imply a new composition/recovery.
                Assert.AreEqual(1, factoryCalls);
                Assert.That(status.text, Does.Contain("Нет доступа"));
                Assert.That(status.text, Does.Not.Contain("Повторить"));
            }
            finally { UnityEngine.Object.Destroy(root); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator BoundRetryButtonRestoresAAfterSelectionLoadFaultWithoutSecondCare()
        {
            var fixture = new Fixture(); var root = new GameObject("Fix2BoundRetryFixture");
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.zero);
            try
            {
                var view = root.AddComponent<HeadquartersB0View>(); view.SetCourtyardV4(sprite);
                var l = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, l.SafeTop, l.Width, l.Height - l.SafeTop - l.SafeBottom), 1f);
                view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                MemoryStore a = fixture.Store(SyntheticProfileSlot.A); a.FailAfterWriteOnce = true;
                fixture.Controller.ApplyCare(CareKind.Feed);
                CareEventId id = fixture.Controller.PendingCommand!.EventId;
                HeadquartersSnapshot committed = a.Snapshot!;
                root.transform.Find("HeadquartersB0Canvas/Profile1").GetComponent<Button>().onClick.Invoke();
                a.ThrowNextLoad = true;
                root.transform.Find("HeadquartersB0Canvas/Profile0").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Button retry = root.transform.Find("HeadquartersB0Canvas/Retry").GetComponent<Button>();
                Assert.IsTrue(view.IsComposed); Assert.IsTrue(retry.gameObject.activeSelf); Assert.IsTrue(retry.interactable);
                Assert.AreEqual(HeadquartersB0Phase.Error, fixture.Controller.State.Phase);
                retry.onClick.Invoke();
                Assert.AreEqual(HeadquartersB0Phase.Ready, fixture.Controller.State.Phase);
                Assert.IsFalse(fixture.Controller.State.HasPending);
                Assert.AreEqual(id, fixture.Controller.State.Snapshot!.EventLedger[0].EventId);
                Assert.AreEqual(committed.Revision, fixture.Controller.State.Snapshot.Revision);
                Assert.AreEqual(committed.HeroTrust, fixture.Controller.State.Snapshot.HeroTrust);
                Assert.AreEqual(1, fixture.Controller.State.Snapshot.CareEventCount);
                Assert.AreEqual(0, fixture.Store(SyntheticProfileSlot.B).Snapshot!.CareEventCount);
            }
            finally { UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ErrorEmptyAndPausedRemainSeparateFromSimultaneousLayoutWarning()
        {
            foreach (HeadquartersB0Phase phase in new[] { HeadquartersB0Phase.Error, HeadquartersB0Phase.Empty, HeadquartersB0Phase.Paused })
            {
                var fixture = new Fixture(phase == HeadquartersB0Phase.Empty);
                var root = new GameObject("Fix1FeedbackFixture"); var texture = new Texture2D(16, 16);
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.zero);
                try
                {
                    var view = root.AddComponent<HeadquartersB0View>(); view.SetCourtyardV4(sprite);
                    view.Configure(fixture.Controller);
                    if (phase != HeadquartersB0Phase.Empty) fixture.Controller.CompleteReveal();
                    if (phase == HeadquartersB0Phase.Error)
                    { fixture.Store(SyntheticProfileSlot.A).RejectOnce = true; fixture.Controller.ApplyCare(CareKind.Feed); }
                    if (phase == HeadquartersB0Phase.Paused) fixture.Controller.Pause();
                    view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyA17, new Rect(20, 52, 320, 684), 1.5f);
                    yield return null;
                    Assert.AreEqual(phase, fixture.Controller.State.Phase);
                    Assert.IsTrue(root.transform.Find("HeadquartersB0Canvas/UxReviewRequired").gameObject.activeSelf);
                    Assert.IsTrue(view.FeedbackZonesDoNotOverlap(), phase.ToString());
                }
                finally { UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture); }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator SixG3LayoutsAt100And150PercentMeasureClosedCareAndMore()
        {
            var fixture = new Fixture();
            var root = new GameObject("B0UiLayoutFixture");
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f));
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                view.SetCourtyardV4(sprite); view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                foreach (HeadquartersV2Profile profile in Enum.GetValues(typeof(HeadquartersV2Profile)))
                {
                    foreach (float scale in new[] { 1f, 1.5f })
                    {
                        HeadquartersG3Layout l = HeadquartersG3Layout.For(profile, scale);
                        view.ConfigureLayoutSimulation(profile,
                            new Rect(0, l.SafeTop, l.Width, l.Height - l.SafeTop - l.SafeBottom), scale);
                        yield return null;
                        LogGraphicsDiagnostic("SixLayouts profile=" + profile + " textScale=" + scale,
                            root, view, l,
                            new Rect(0, l.SafeTop, l.Width, l.Height - l.SafeTop - l.SafeBottom),
                            fixture.Controller.State.CanCare);
                        Assert.IsTrue(view.LayoutFits, profile + " text=" + scale + " closed");
                        Text adventures = root.transform.Find("HeadquartersB0Canvas/Nav1/Label")
                            .GetComponent<Text>();
                        Assert.AreEqual(scale == 1.5f ? 27 : 18, adventures.fontSize,
                            "The selected G3 target must not shrink the Adventures label.");
                        Assert.AreEqual(l.NavigationButton(1).width,
                            root.transform.Find("HeadquartersB0Canvas/Nav1")
                                .GetComponent<RectTransform>().rect.width, .01f);
                        view.OpenCare(); yield return null;
                        Assert.AreEqual(HeadquartersG3Panel.Care, view.OpenPanel);
                        Assert.IsTrue(view.LayoutFits, profile + " text=" + scale + " care");
                        view.ClosePanel();
                        view.OpenMore(); yield return null;
                        Assert.AreEqual(HeadquartersG3Panel.More, view.OpenPanel);
                        Assert.IsTrue(view.LayoutFits, profile + " text=" + scale + " more");
                        view.ClosePanel();
                    }
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator G3NeedLabelsAndTracksStayInsidePanelsAt100Percent()
        {
            var fixture = new Fixture();
            var root = new GameObject("B0UiNeedPanelFixture");
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f));
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                view.SetCourtyardV4(sprite); view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                foreach (HeadquartersV2Profile profile in Enum.GetValues(typeof(HeadquartersV2Profile)))
                {
                    HeadquartersG3Layout layout = HeadquartersG3Layout.For(profile, 1f);
                    view.ConfigureLayoutSimulation(profile,
                        new Rect(0, layout.SafeTop, layout.Width,
                            layout.Height - layout.SafeTop - layout.SafeBottom), 1f);
                    yield return null;
                    for (int index = 0; index < 3; index++)
                    {
                        Rect panel = layout.NeedPanel(index);
                        Text label = root.transform.Find("HeadquartersB0Canvas/Need" + index).GetComponent<Text>();
                        RectTransform track = root.transform.Find("HeadquartersB0Canvas/NeedTrack" + index)
                            .GetComponent<RectTransform>();
                        RectTransform icon = root.transform.Find("HeadquartersB0Canvas/NeedIcon" + index)
                            .GetComponent<RectTransform>();
                        float labelTop = -label.rectTransform.anchoredPosition.y;
                        float trackTop = -track.anchoredPosition.y;
                        Assert.AreEqual(44f, panel.height, profile + " approved NeedPanel height");
                        Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 1f,
                            profile + " Need" + index + " text must fit at 100%");
                        Assert.GreaterOrEqual(labelTop, panel.yMin);
                        Assert.LessOrEqual(labelTop + label.rectTransform.rect.height, trackTop,
                            profile + " label and track must not overlap");
                        Assert.LessOrEqual(icon.anchoredPosition.x + icon.rect.width,
                            track.anchoredPosition.x,
                            profile + " icon and track must not overlap horizontally");
                        Assert.LessOrEqual(trackTop + track.rect.height, panel.yMax,
                            profile + " track must remain inside approved panel");
                        Assert.AreEqual(panel.width - 32f, track.rect.width, 0.01f,
                            profile + " progress track length must not be shortened");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MeasureAllSixG3ProfilesAt100And150PercentWithoutAcceptance()
        {
            var fixture = new Fixture();
            var root = new GameObject("B0UiMeasurementOnlyFixture");
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f));
            int measurements = 0;
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                view.SetCourtyardV4(sprite); view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                foreach (HeadquartersV2Profile profile in Enum.GetValues(typeof(HeadquartersV2Profile)))
                {
                    foreach (float scale in new[] { 1f, 1.5f })
                    {
                        HeadquartersG3Layout layout = HeadquartersG3Layout.For(profile, scale);
                        string scaleId = scale == 1f ? "1" : "1.5";
                        string profileId = profile.ToString();
                        Rect safeArea = new Rect(0, layout.SafeTop, layout.Width,
                            layout.Height - layout.SafeTop - layout.SafeBottom);
                        view.ConfigureLayoutSimulation(profile, safeArea, scale);
                        yield return null;
                        measurements++;
                        Debug.Log("[DV-UI-MEASURE] profile=" + profileId + " scale=" + scaleId +
                            " measurementOnly=True index=" + measurements +
                            " screen=" + Screen.width + "x" + Screen.height +
                            " graphicsDeviceType=" + SystemInfo.graphicsDeviceType +
                            " layoutFits=" + view.LayoutFits +
                            " safeAreaCandidate=" + layout.FitsSafeArea(safeArea) +
                            " touchTargets=" + layout.MeetsTouchTargets() +
                            " needPanelHeight=" + layout.NeedPanel(0).height +
                            " gapNeedToHero=" + (layout.Hero.y - layout.NeedPanel(0).yMax));
                        for (int index = 0; index < 3; index++)
                        {
                            Text label = root.transform.Find("HeadquartersB0Canvas/Need" + index).GetComponent<Text>();
                            RectTransform track = root.transform.Find("HeadquartersB0Canvas/NeedTrack" + index)
                                .GetComponent<RectTransform>();
                            RectTransform icon = root.transform.Find("HeadquartersB0Canvas/NeedIcon" + index)
                                .GetComponent<RectTransform>();
                            Rect panel = layout.NeedPanel(index);
                            Debug.Log("[DV-UI-MEASURE] profile=" + profileId + " scale=" + scaleId +
                                " need=" + index + " chars=" + label.text.Length +
                                " fontSize=" + label.fontSize +
                                " preferredWidth=" + label.preferredWidth +
                                " preferredHeight=" + label.preferredHeight +
                                " labelRect=" + label.rectTransform.rect +
                                " labelTop=" + (-label.rectTransform.anchoredPosition.y) +
                                " panel=" + panel +
                                " trackRect=" + track.rect +
                                " trackTop=" + (-track.anchoredPosition.y) +
                                " iconRect=" + icon.rect +
                                " iconTop=" + (-icon.anchoredPosition.y));
                        }
                        for (int index = 0; index < 4; index++)
                        {
                            Text label = root.transform.Find("HeadquartersB0Canvas/Care" + index + "/Label")
                                .GetComponent<Text>();
                            RectTransform icon = root.transform.Find("HeadquartersB0Canvas/Care" + index +
                                "/CarePictogram").GetComponent<RectTransform>();
                            Debug.Log("[DV-UI-MEASURE] profile=" + profileId + " scale=" + scaleId +
                                " care=" + index + " chars=" + label.text.Length +
                                " fontSize=" + label.fontSize +
                                " preferredWidth=" + label.preferredWidth +
                                " preferredHeight=" + label.preferredHeight +
                                " labelRect=" + label.rectTransform.rect +
                                " iconRect=" + icon.rect +
                                " buttonRect=" + layout.CareButton(index));
                        }
                    }
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture);
            }
            Assert.AreEqual(12, measurements, "Measurement-only fixture must cover six G3 profiles at both text scales.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator UnboundComposerWithMissingReferencesShowsErrorWithoutCreatingHero()
        {
            var root = new GameObject("OwnedMissingCompositionFixture"); root.SetActive(false);
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                root.AddComponent<HeadquartersB0Composition>();
                root.SetActive(true);
                yield return null;
                Assert.IsFalse(view.IsComposed);
                Text status = root.transform.Find("HeadquartersB0Canvas/Status").GetComponent<Text>();
                Assert.That(status.text, Does.Contain("не подключён"));
                Assert.That(status.text, Does.Not.Contain("Сохранено"));
                Button retry = root.transform.Find("HeadquartersB0Canvas/Retry").GetComponent<Button>();
                Assert.IsFalse(retry.gameObject.activeSelf); Assert.IsFalse(retry.interactable);
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse").gameObject.activeSelf);
            }
            finally { UnityEngine.Object.Destroy(root); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TamperedComposerTextAssetCannotStartCareOrAssignment()
        {
            var root = new GameObject("OwnedTamperedCompositionFixture"); root.SetActive(false);
            var texture = new Texture2D(16, 16);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.zero);
            var invalid = new TextAsset("{\"schema_version\":1}");
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                HeadquartersB0Composition composer = root.AddComponent<HeadquartersB0Composition>();
                composer.BindReferences(view, invalid, sprite);
                root.SetActive(true);
                yield return null;
                Assert.IsFalse(view.IsComposed);
                Text status = root.transform.Find("HeadquartersB0Canvas/Status").GetComponent<Text>();
                Assert.That(status.text, Does.Contain("не проверены"));
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/Care0").GetComponent<Button>().interactable);
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/Retry").gameObject.activeSelf);
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse").gameObject.activeSelf);
            }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(invalid);
                UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator BoundComposerAwakeUsesRealProfileStoreAndDurableAckThenReopensSameHero()
        {
            Guid nonce = Guid.NewGuid();
            string ownedRoot = OwnedFixtureRoot(nonce);
            Assert.IsFalse(Directory.Exists(ownedRoot), "The synthetic fixture namespace must be fresh.");
            TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(HeadquartersB0Composition.BaselineAssetPath);
            Sprite courtyard = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png");
            Assert.IsNotNull(baseline); Assert.IsNotNull(courtyard);
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(baseline.bytes,
                out HeadquartersRules? rules, out _));
            var provider = new SyntheticProfileProvider();
            var codec = new HeadquartersLocalCodec(provider, rules!);
            GameObject? first = null; GameObject? reopened = null;
            try
            {
                first = new GameObject("OwnedB0PositiveComposer"); first.SetActive(false);
                HeadquartersB0View firstView = first.AddComponent<HeadquartersB0View>();
                HeadquartersB0Composition firstComposer = first.AddComponent<HeadquartersB0Composition>();
                var layout = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                firstView.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, layout.SafeTop, layout.Width, layout.Height - layout.SafeTop - layout.SafeBottom), 1f);
                firstComposer.BindReferences(firstView, baseline, courtyard);
                firstComposer.SetOwnedPlayModeFixture(nonce);
                first.SetActive(true); yield return null;
                Assert.AreEqual(1, firstComposer.ConfigureAttemptCount);
                Assert.IsTrue(firstView.IsComposed);
                Assert.IsTrue(Directory.Exists(ownedRoot));
                var store = new HeadquartersLocalStore(ownedRoot, provider, codec);
                SyntheticProfile a = provider.Get(SyntheticProfileSlot.A);
                SyntheticProfile b = provider.Get(SyntheticProfileSlot.B);
                StoreLoadResult arrival = store.Load(a.ProfileId);
                Assert.AreEqual(StoreLoadStatus.Found, arrival.Status);
                Assert.AreEqual(1, arrival.Snapshot!.Level);
                Assert.AreEqual(a.Assignment.HeroId, arrival.Snapshot.HeroId);
                Assert.AreEqual(HeroBondState.Provisional, arrival.Snapshot.BondState);
                Assert.AreEqual(0, arrival.Snapshot.CareEventCount);
                var acknowledgement = new HeadquartersRevealAcknowledgementStore(ownedRoot, provider);
                Assert.AreEqual(RevealAcknowledgementStatus.Missing, acknowledgement.Read(a, arrival.Snapshot));
                Button reveal = first.transform.Find("HeadquartersB0Canvas/Reveal").GetComponent<Button>();
                Assert.IsTrue(reveal.gameObject.activeSelf); Assert.IsTrue(reveal.interactable);
                reveal.onClick.Invoke();
                Assert.AreEqual(RevealAcknowledgementStatus.Confirmed,
                    acknowledgement.Read(a, store.Load(a.ProfileId).Snapshot));
                Assert.AreEqual(HeadquartersG3Panel.Closed, firstView.OpenPanel);
                firstView.OpenCare();
                Assert.AreEqual(HeadquartersG3Panel.Care, firstView.OpenPanel);
                Button care = first.transform.Find("HeadquartersB0Canvas/Care0").GetComponent<Button>();
                Debug.Log("[DV-GRAPHICS-DIAG] case=BoundComposer care0Interactable=" + care.interactable +
                    " composed=" + firstView.IsComposed + " durableAck=Confirmed" +
                    " modelCanCare=UNAVAILABLE_PUBLIC_API");
                LogGraphicsDiagnostic("BoundComposer", first, firstView,
                    HeadquartersG3Layout.For(HeadquartersV2Profile.GalaxyS26Ultra, 1f),
                    new Rect(0, layout.SafeTop, layout.Width,
                        layout.Height - layout.SafeTop - layout.SafeBottom), null);
                Assert.IsTrue(care.interactable, "The user care action must actually be offered.");
                care.onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.Closed, firstView.OpenPanel);
                HeadquartersSnapshot cared = store.Load(a.ProfileId).Snapshot!;
                Assert.AreEqual(1, cared.CareEventCount); Assert.AreEqual(1, cared.EventLedger.Count);
                Assert.AreEqual(2, cared.HeroTrust); Assert.AreEqual(0, cared.TotalXp);
                Assert.AreEqual(0, cared.WalletSparks);
                CareEventId careId = cared.EventLedger[0].EventId;
                Button profileB = first.transform.Find("HeadquartersB0Canvas/Profile1").GetComponent<Button>();
                Assert.IsTrue(profileB.interactable);
                profileB.onClick.Invoke();
                HeadquartersSnapshot other = store.Load(b.ProfileId).Snapshot!;
                Assert.AreEqual(b.Assignment.HeroId, other.HeroId);
                Assert.AreNotEqual(cared.HeroId, other.HeroId);
                Assert.AreEqual(0, other.CareEventCount);
                UnityEngine.Object.Destroy(first); first = null; yield return null;

                reopened = new GameObject("OwnedB0ReopenedComposer"); reopened.SetActive(false);
                HeadquartersB0View nextView = reopened.AddComponent<HeadquartersB0View>();
                HeadquartersB0Composition nextComposer = reopened.AddComponent<HeadquartersB0Composition>();
                nextComposer.BindReferences(nextView, baseline, courtyard);
                nextComposer.SetOwnedPlayModeFixture(nonce);
                reopened.SetActive(true); yield return null;
                Assert.AreEqual(1, nextComposer.ConfigureAttemptCount);
                Assert.IsTrue(nextView.IsComposed);
                Assert.IsFalse(reopened.transform.Find("HeadquartersB0Canvas/Reveal").gameObject.activeSelf);
                HeadquartersSnapshot persisted = store.Load(a.ProfileId).Snapshot!;
                Assert.AreEqual(cared.HeroId, persisted.HeroId);
                Assert.AreEqual(1, persisted.CareEventCount);
                Assert.AreEqual(careId, persisted.EventLedger[0].EventId);
                Assert.AreEqual(RevealAcknowledgementStatus.Confirmed, acknowledgement.Read(a, persisted));
            }
            finally
            {
                if (first != null) UnityEngine.Object.Destroy(first);
                if (reopened != null) UnityEngine.Object.Destroy(reopened);
                CleanupOwnedFixture(nonce, ownedRoot);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ComposerOwnedDirectorySecurityFailureShowsErrorWithoutHeroOrRetry()
        {
            Guid nonce = Guid.NewGuid();
            string ownedRoot = OwnedFixtureRoot(nonce);
            Assert.IsFalse(Directory.Exists(ownedRoot));
            TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(HeadquartersB0Composition.BaselineAssetPath);
            Sprite courtyard = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png");
            Assert.IsNotNull(baseline); Assert.IsNotNull(courtyard);
            var root = new GameObject("OwnedB0DeniedComposer"); root.SetActive(false);
            int ensureCalls = 0;
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                HeadquartersB0Composition composer = root.AddComponent<HeadquartersB0Composition>();
                composer.BindReferences(view, baseline, courtyard);
                Assert.Throws<ArgumentException>(() => composer.SetOwnedPlayModeFixture(Guid.Empty));
                composer.SetOwnedPlayModeFixture(nonce, path =>
                {
                    ensureCalls++; Assert.AreEqual(ownedRoot, path);
                    throw new SecurityException("Owned PlayMode directory fault");
                });
                root.SetActive(true); yield return null;
                Assert.AreEqual(1, ensureCalls);
                Assert.AreEqual(0, composer.ConfigureAttemptCount);
                Assert.IsFalse(view.IsComposed);
                Assert.IsFalse(Directory.Exists(ownedRoot));
                Text status = root.transform.Find("HeadquartersB0Canvas/Status").GetComponent<Text>();
                Assert.That(status.text, Does.Contain("недоступно"));
                Assert.That(status.text, Does.Not.Contain("Сохранено"));
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse").gameObject.activeSelf);
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/Care0").GetComponent<Button>().interactable);
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/Retry").gameObject.activeSelf);
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
                CleanupOwnedFixture(nonce, ownedRoot); // No-op unless this exact fresh fixture was created.
            }
            yield return null;
        }

        private static string OwnedFixtureRoot(Guid nonce)
        {
            Assert.AreNotEqual(Guid.Empty, nonce);
            Assert.IsTrue(HeadquartersB0Composition.TryResolveDemoRoot(Application.persistentDataPath,
                out string productionRoot));
            string parent = Path.GetFullPath(Path.Combine(productionRoot,
                HeadquartersB0Composition.FixtureDirectoryName));
            string owned = Path.GetFullPath(Path.Combine(parent, nonce.ToString("N")));
            Assert.IsTrue(owned.StartsWith(parent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
            return owned;
        }

        private static void CleanupOwnedFixture(Guid nonce, string ownedRoot)
        {
            string expected = OwnedFixtureRoot(nonce);
            string full = Path.GetFullPath(ownedRoot);
            Assert.AreEqual(expected, full, "Only this test's nonce-derived directory may be removed.");
            if (!Directory.Exists(full)) return;
            DirectoryInfo? current = new DirectoryInfo(full);
            string fixtureParent = Path.GetDirectoryName(full)!;
            while (current != null)
            {
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Refusing cleanup through a reparse ancestor.");
                if (string.Equals(current.FullName, fixtureParent, StringComparison.OrdinalIgnoreCase)) break;
                current = current.Parent;
            }
            if (current == null) throw new IOException("Owned fixture parent was not found.");
            Directory.Delete(full, true); // Fresh nonce root only; never the production demo root.
        }
#endif

        // Test-only telemetry for genuine UI measurement; no layout/action gates are changed.
        private static void LogGraphicsDiagnostic(string testId, GameObject root, HeadquartersB0View view,
            HeadquartersG3Layout layout, Rect simulatedSafeArea, bool? controllerCanCare)
        {
            try
            {
                bool geometryCandidate = layout.MeetsTouchTargets() && layout.FitsSafeArea(simulatedSafeArea);
                Debug.Log("[DV-GRAPHICS-DIAG] case=" + testId +
                    " screen=" + Screen.width + "x" + Screen.height +
                    " screenSafeArea=" + Screen.safeArea +
                    " graphicsDeviceType=" + SystemInfo.graphicsDeviceType +
                    " simulatedSafeArea=" + simulatedSafeArea +
                    " geometryCandidate=" + geometryCandidate +
                    " geometryFits=UNAVAILABLE_PRIVATE_FIELD" +
                    " layoutFits=" + view.LayoutFits +
                    " controllerCanCare=" + (controllerCanCare.HasValue ? controllerCanCare.Value.ToString() :
                        "UNAVAILABLE_PUBLIC_API") +
                    " feedbackZonesDoNotOverlap=" + view.FeedbackZonesDoNotOverlap());
                Transform canvas = root.transform.Find("HeadquartersB0Canvas");
                if (canvas == null)
                {
                    Debug.Log("[DV-GRAPHICS-DIAG] case=" + testId + " canvas=ABSENT");
                    return;
                }
                foreach (Text text in canvas.GetComponentsInChildren<Text>(false))
                {
                    Debug.Log("[DV-GRAPHICS-DIAG] case=" + testId + " text=" + text.name +
                        " parent=" + (text.transform.parent == null ? "<none>" : text.transform.parent.name) +
                        " active=" + text.isActiveAndEnabled +
                        " chars=" + (text.text == null ? 0 : text.text.Length) +
                        " fontSize=" + text.fontSize +
                        " preferredHeight=" + text.preferredHeight +
                        " rectHeight=" + text.rectTransform.rect.height);
                }
            }
            catch (Exception error)
            {
                Debug.Log("[DV-GRAPHICS-DIAG] case=" + testId +
                    " telemetryUnavailable=" + error.GetType().Name);
            }
        }

        private sealed class ScreenRecorder : IHeadquartersB0Screen
        {
            public HeadquartersB0RenderModel? Last { get; private set; }
            public void Render(HeadquartersB0RenderModel model) => Last = model;
        }

        private sealed class Fixture
        {
            private readonly SyntheticProfileProvider profiles = new SyntheticProfileProvider();
            private readonly Dictionary<ProfileId, MemoryStore> stores = new Dictionary<ProfileId, MemoryStore>();
            private int eventNumber;
            public readonly FixedClock Clock = new FixedClock();
            public readonly HeadquartersB0Controller Controller;
            public readonly MemoryAcknowledgements Acknowledgements = new MemoryAcknowledgements();
            private readonly bool missingProfile;
            public bool ThrowFactoryAOnce { get; set; }
            public SyntheticProfileSlot? OverrideProfileA { get; set; }

            public Fixture(bool missingProfile = false)
            {
                this.missingProfile = missingProfile;
                Controller = Reopen();
            }
            public HeadquartersB0Controller Reopen() => new HeadquartersB0Controller(Rules(), Clock,
                    profile =>
                    {
                        if (profile.ProfileId == profiles.Get(SyntheticProfileSlot.A).ProfileId && ThrowFactoryAOnce)
                        { ThrowFactoryAOnce = false; throw new SecurityException("Owned A factory fixture"); }
                        return Store(profile.ProfileId);
                    },
                    Acknowledgements, slot => missingProfile ? null :
                        profiles.Get(slot == SyntheticProfileSlot.A && OverrideProfileA.HasValue ? OverrideProfileA.Value : slot),
                    () => new CareEventId("b0-ui-test-" + ++eventNumber));
            public MemoryStore Store(SyntheticProfileSlot slot) => Store(profiles.Get(slot).ProfileId);
            private MemoryStore Store(ProfileId id)
            {
                if (!stores.TryGetValue(id, out MemoryStore? result))
                {
                    result = new MemoryStore(); stores.Add(id, result);
                }
                return result;
            }
        }

        private sealed class FixedClock : IUtcClock
        {
            public DateTimeOffset UtcNow { get; set; } =
                new DateTimeOffset(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
        }

        private sealed class MemoryAcknowledgements : IHeadquartersRevealAcknowledgementStore
        {
            private readonly HashSet<ProfileId> confirmed = new HashSet<ProfileId>();
            public bool RejectConfirmOnce { get; set; }
            public bool FailReadAfterConfirmOnce { get; set; }
            public RevealAcknowledgementStatus? ForcedRead { get; set; }
            private bool failRead;
            public RevealAcknowledgementStatus Read(SyntheticProfile profile, HeadquartersSnapshot? snapshot)
            {
                if (failRead) { failRead = false; return RevealAcknowledgementStatus.Failure; }
                if (ForcedRead.HasValue) return ForcedRead.Value;
                if (!confirmed.Contains(profile.ProfileId)) return RevealAcknowledgementStatus.Missing;
                return snapshot == null ? RevealAcknowledgementStatus.Orphaned : RevealAcknowledgementStatus.Confirmed;
            }
            public RevealAcknowledgementWriteStatus Confirm(SyntheticProfile profile, HeadquartersSnapshot snapshot)
            {
                if (RejectConfirmOnce) { RejectConfirmOnce = false; return RevealAcknowledgementWriteStatus.Failure; }
                confirmed.Add(profile.ProfileId);
                if (FailReadAfterConfirmOnce) { FailReadAfterConfirmOnce = false; failRead = true; }
                return RevealAcknowledgementWriteStatus.Confirmed;
            }
        }

        private sealed class MemoryStore : IHeadquartersStore
        {
            public HeadquartersSnapshot? Snapshot { get; private set; }
            public bool FailAfterWriteOnce { get; set; }
            public bool RejectOnce { get; set; }
            public bool ConflictOnce { get; set; }
            public bool CorruptReads { get; set; }
            public bool ThrowNextLoad { get; set; }
            public bool ThrowSecurityNextLoad { get; set; }
            public HeadquartersSnapshot? ReadOverride { get; set; }
            public bool FailReadAfterNextWrite { get; set; }
            public Action? AfterWrite { get; set; }
            private bool failRead;
            public void ForgetOnlyTestSnapshot() => Snapshot = null;
            public StoreLoadResult Load(ProfileId id)
            {
                if (ThrowNextLoad) { ThrowNextLoad = false; throw new IOException("Owned UI fault fixture"); }
                if (ThrowSecurityNextLoad) { ThrowSecurityNextLoad = false; throw new SecurityException("Owned A reload access fixture"); }
                if (CorruptReads) return StoreLoadResult.Corrupt();
                if (ReadOverride != null) return StoreLoadResult.Found(ReadOverride);
                if (failRead) { failRead = false; return StoreLoadResult.Failure(); }
                return Snapshot == null ? StoreLoadResult.NotFound() : StoreLoadResult.Found(Snapshot);
            }
            public StoreSaveStatus TrySave(ProfileId id, HeadquartersSnapshot candidate, long expectedRevision)
            {
                if (RejectOnce) { RejectOnce = false; return StoreSaveStatus.Failure; }
                if (ConflictOnce) { ConflictOnce = false; return StoreSaveStatus.Conflict; }
                if ((Snapshot?.Revision ?? 0) != expectedRevision || candidate.ProfileId != id)
                    return StoreSaveStatus.Conflict;
                Snapshot = candidate.DeepCopy();
                AfterWrite?.Invoke();
                if (FailReadAfterNextWrite) { FailReadAfterNextWrite = false; failRead = true; }
                if (FailAfterWriteOnce) { FailAfterWriteOnce = false; return StoreSaveStatus.Failure; }
                return StoreSaveStatus.Saved;
            }
        }

        private static HeadquartersRules Rules()
        {
            // Exact test-only BaselineRules from accepted domain/Headquarters.Checks/Program.cs.
            // Production composition supplies the reviewed rules object, not this private fixture.
            var progression = new BalanceRules("balance-0.1.0", new HeroRules(30, 100, 80),
                new StepRules(new[] { new StepBand(1000, 4) }, 100, 200),
                new StoryRules(new long[] { 20, 10, 5 }, 1, 1, 3),
                new PuzzleRules(10, 1, 1, 6),
                new LegacyCompetitionRules(0, 0, 0, 0, 0),
                new LegacyCompetitionRules(0, 0, 0, 0, 0), new CareRules(0, 0, 10));
            return new HeadquartersRules(progression, 0, 100, 70, TimeSpan.FromMinutes(10), 1,
                TimeSpan.FromHours(1), 60, 80, 70, 20, 20, 10, 100, 2, 6,
                new[] { 20, 60, 120 });
        }
    }
}
