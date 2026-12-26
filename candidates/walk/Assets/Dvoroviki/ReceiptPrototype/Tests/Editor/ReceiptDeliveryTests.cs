using System;
using System.Collections.Generic;
using Dvoroviki.ReceiptPrototype.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptDeliveryTests
    {
        private static readonly Guid ProfileA = Guid.Parse("00000000-0000-4000-8000-000000000001");
        private static readonly Guid ProfileB = Guid.Parse("00000000-0000-4000-8000-000000000002");
        private static readonly Guid HeroA = Guid.Parse("10000000-0000-4000-8000-000000000001");
        private static readonly Guid HeroB = Guid.Parse("10000000-0000-4000-8000-000000000002");
        private static readonly Guid TicketA = Guid.Parse("20000000-0000-4000-8000-000000000001");
        private static readonly Guid TicketB = Guid.Parse("20000000-0000-4000-8000-000000000002");
        private static readonly Guid Event = Guid.Parse("30000000-0000-4000-8000-000000000001");
        private static readonly Guid ReceiptA = Guid.Parse("40000000-0000-4000-8000-000000000001");
        private static readonly Guid ReceiptB = Guid.Parse("40000000-0000-4000-8000-000000000002");
        private static readonly DateTimeOffset Occurred = DateTimeOffset.Parse("2026-09-14T08:00:00Z");

        [Test]
        public void FirstSavedTicketContainsNoUnityInlineNullReceiptPlaceholder()
        {
            var store = new MemoryJournalStore();
            new ReceiptDelivery(store).SaveTicket(ProfileA, TicketJson(ProfileA, TicketA, HeroA));
            string bytes = store.Read(ProfileA);
            Assert.That(bytes, Does.Contain("\"receipt_json\":\"\""));
            Assert.That(bytes, Does.Not.Contain("\"receipt\":"));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("ticket_ready"));
            Assert.That(store.Read(ProfileA), Is.EqualTo(bytes));
        }

        [Test]
        public void PendingCompletionSurvivesRestartWithTheExactOriginalRequest()
        {
            var store = new MemoryJournalStore();
            var delivery = new ReceiptDelivery(store);
            delivery.SaveTicket(ProfileA, TicketJson(ProfileA, TicketA, HeroA));
            delivery.QueuePuzzle(ProfileA, "PUZ-001", new[] { "D", "D", "D", "R", "R", "R" }, Event, Occurred);
            string first = delivery.PendingRequest(ProfileA);
            Assert.That(first, Does.Contain("\"authorization_id\":\"" + TicketA + "\""));
            Assert.That(first, Does.Contain("\"event_id\":\"" + Event + "\""));
            Assert.That(first, Does.Not.Contain("xp_delta"));
            Assert.That(new ReceiptDelivery(store).PendingRequest(ProfileA), Is.EqualTo(first));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("pending_send"));
        }

        [Test]
        public void UnknownServerOutcomeKeepsTheSameEventAndNeedsServerState()
        {
            var store = new MemoryJournalStore();
            var delivery = PendingA(store);
            string original = delivery.PendingRequest(ProfileA);
            // The server decides expiry; a locally unknown committed outcome cannot be discarded.
            Assert.That(new ReceiptDelivery(store).PendingRequest(ProfileA), Is.EqualTo(original));
            delivery.AcceptReceipt(ProfileA, ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("needs_state"));
            Assert.That(new ReceiptDelivery(store).PendingRequest(ProfileA), Is.Null);
            new ReceiptDelivery(store).AcceptState(ProfileA, StateJson(ProfileA, 2, 3));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("state_reconciled"));
            new ReceiptDelivery(store).Acknowledge(ProfileA);
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("acknowledged"));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).WalletSparks, Is.EqualTo(3));
        }

        [Test]
        public void ReceiptIsDurableBeforeStateAndAnOlderStateCannotRollbackCache()
        {
            var store = new MemoryJournalStore();
            ReceiptDelivery delivery = PendingA(store);
            delivery.AcceptReceipt(ProfileA, ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 3));
            ReceiptDelivery restarted = new ReceiptDelivery(store);
            Assert.That(restarted.View(ProfileA).Phase, Is.EqualTo("needs_state"));
            Assert.Throws<InvalidOperationException>(() => restarted.AcceptState(ProfileA, StateJson(ProfileA, 2, 3)));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("needs_state"));
            restarted.AcceptState(ProfileA, StateJson(ProfileA, 4, 9));
            restarted.Acknowledge(ProfileA);
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Revision, Is.EqualTo(4));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).WalletSparks, Is.EqualTo(9));
            Assert.Throws<InvalidOperationException>(() => restarted.AcceptState(ProfileA, StateJson(ProfileA, 3, 6)));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Revision, Is.EqualTo(4));
        }

        [Test]
        public void IdenticalEventIdsAcrossProfilesAndLateAReceiptNeverUpdateB()
        {
            var store = new MemoryJournalStore();
            var delivery = PendingA(store);
            delivery.SaveTicket(ProfileB, TicketJson(ProfileB, TicketB, HeroB));
            delivery.QueuePuzzle(ProfileB, "PUZ-001", new[] { "D", "D", "D", "R", "R", "R" }, Event, Occurred);
            string bPending = delivery.PendingRequest(ProfileB);
            delivery.AcceptReceipt(ProfileA, ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("needs_state"));
            Assert.That(new ReceiptDelivery(store).PendingRequest(ProfileB), Is.EqualTo(bPending));
            Assert.That(new ReceiptDelivery(store).View(ProfileB).ReceiptId, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptReceipt(ProfileB, ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2)));
            delivery.AcceptReceipt(ProfileB, ReceiptJson(Event, ReceiptB, HeroB, 40, 3, 2));
            Assert.That(new ReceiptDelivery(store).View(ProfileB).ReceiptId, Is.EqualTo(ReceiptB.ToString("D")));
        }

        [Test]
        public void ZeroReceiptNeverLocallyCreditsTheWallet()
        {
            var store = new MemoryJournalStore();
            var delivery = PendingA(store);
            delivery.AcceptReceipt(ProfileA, ReceiptJson(Event, ReceiptA, HeroA, 0, 0, 2));
            Assert.That(delivery.View(ProfileA).WalletSparks, Is.Zero);
            delivery.AcceptState(ProfileA, StateJson(ProfileA, 2, 0));
            delivery.Acknowledge(ProfileA);
            Assert.That(delivery.View(ProfileA).ReceiptId, Is.EqualTo(ReceiptA.ToString("D")));
            Assert.That(delivery.View(ProfileA).WalletSparks, Is.Zero);
        }

        [Test]
        public void MismatchedTicketBindingAndCrossProfileStateFailWithoutMutation()
        {
            var store = new MemoryJournalStore();
            var delivery = PendingA(store);
            string original = store.Read(ProfileA);
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptReceipt(ProfileA,
                ReceiptJson(Event, ReceiptA, HeroB, 40, 3, 2)));
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptReceipt(ProfileA,
                ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2).Replace("balance-0.1.0", "balance-evil")));
            Assert.That(store.Read(ProfileA), Is.EqualTo(original));
            delivery.AcceptReceipt(ProfileA, ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2));
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptState(ProfileA, StateJson(ProfileB, 2, 3)));
            Assert.That(delivery.View(ProfileA).Phase, Is.EqualTo("needs_state"));
        }

        [Test]
        public void TerminalHttpErrorRetainsImmutableEvent()
        {
            var store = new MemoryJournalStore();
            var delivery = PendingA(store);
            string original = delivery.PendingRequest(ProfileA);
            delivery.RecordError(ProfileA, 400, "answer_invalid");
            ReceiptDelivery restarted = new ReceiptDelivery(store);
            Assert.That(restarted.View(ProfileA).Phase, Is.EqualTo("terminal_error"));
            Assert.That(restarted.View(ProfileA).LastError, Is.EqualTo("answer_invalid"));
            Assert.That(restarted.View(ProfileA).EventId, Is.EqualTo(Event.ToString("D")));
            Assert.That(JsonUtility.FromJson<JournalProbe>(store.Read(ProfileA)).request_json, Is.EqualTo(original));
            Assert.That(restarted.PendingRequest(ProfileA), Is.Null);
            Assert.Throws<InvalidOperationException>(() => restarted.QueuePuzzle(ProfileA, "PUZ-001", new[] { "R" }, Guid.NewGuid(), Occurred));
        }

        [Test]
        public void CorruptJournalFailsClosedWithoutErasingItsBytes()
        {
            var store = new MemoryJournalStore();
            store.Write(ProfileA, "{broken");
            Assert.Throws<InvalidOperationException>(() => new ReceiptDelivery(store).View(ProfileA));
            Assert.That(store.Read(ProfileA), Is.EqualTo("{broken"));
        }

        [Test]
        public void LegacyInlineReceiptJournalFailsClosedWithoutRewritingItsBytes()
        {
            var store = new MemoryJournalStore();
            string legacy = "{\"schema_version\":1,\"profile_id\":\"" + ProfileA +
                "\",\"phase\":\"ticket_ready\",\"ticket\":" + TicketJson(ProfileA, TicketA, HeroA) +
                ",\"event_id\":\"\",\"request_json\":\"\",\"receipt\":{},\"state_json\":\"\",\"last_error\":\"\"}";
            store.Write(ProfileA, legacy);
            Assert.Throws<InvalidOperationException>(() => new ReceiptDelivery(store).View(ProfileA));
            Assert.That(store.Read(ProfileA), Is.EqualTo(legacy));
        }

        [Test]
        public void MissingOrWrongTypedStateFieldsCannotAdvanceTheDurableJournal()
        {
            var store = new MemoryJournalStore();
            ReceiptDelivery delivery = PendingA(store);
            delivery.AcceptReceipt(ProfileA, ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2));
            string before = store.Read(ProfileA);
            string valid = StateJson(ProfileA, 2, 3);
            foreach (string invalid in new[] {
                valid.Replace("\"wallet_sparks\":3,", string.Empty),
                valid.Replace("\"wallet_sparks\":3", "\"wallet_sparks\":\"3\""),
                valid.Replace("\"heroes\":[{\"hero_id\":\"" + HeroA + "\",\"total_xp\":40,\"level\":1}],", string.Empty),
                valid.Replace("\"rewarded_puzzles_by_day\":{},", string.Empty),
                valid.Replace(",\"outbox_count\":1", string.Empty)
            })
            {
                Assert.Throws<InvalidOperationException>(() => delivery.AcceptState(ProfileA, invalid));
                Assert.That(store.Read(ProfileA), Is.EqualTo(before));
                Assert.Throws<InvalidOperationException>(() => new ReceiptDelivery(store).Acknowledge(ProfileA));
            }
        }

        [Test]
        public void WellFormedButNestedCorruptPendingJournalCannotBeSentOrErased()
        {
            var store = new MemoryJournalStore();
            string invalid = "{\"schema_version\":1,\"profile_id\":\"" + ProfileA +
                "\",\"phase\":\"pending_send\",\"ticket\":{},\"event_id\":\"" + Event +
                "\",\"request_json\":\"not-json\",\"state_json\":\"\",\"last_error\":\"\"}";
            store.Write(ProfileA, invalid);
            Assert.Throws<InvalidOperationException>(() => new ReceiptDelivery(store).PendingRequest(ProfileA));
            Assert.Throws<InvalidOperationException>(() => new ReceiptDelivery(store).View(ProfileA));
            Assert.That(store.Read(ProfileA), Is.EqualTo(invalid));
        }

        [Test]
        public void MissingReasonsOrWrongTypedReceiptDeltaDoesNotCommitLocally()
        {
            var store = new MemoryJournalStore();
            ReceiptDelivery delivery = PendingA(store);
            string before = store.Read(ProfileA);
            string valid = ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2);
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptReceipt(ProfileA,
                valid.Replace("[\"first_solution\"]", "[]")));
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptReceipt(ProfileA,
                valid.Replace("\"xp_delta\":40", "\"xp_delta\":\"40\"")));
            Assert.That(store.Read(ProfileA), Is.EqualTo(before));
        }

        [Test]
        public void FailedEventReceiptStateAndAckWritesRecoverFromThePreviousDurablePhase()
        {
            var store = new MemoryJournalStore();
            var delivery = new ReceiptDelivery(store);
            delivery.SaveTicket(ProfileA, TicketJson(ProfileA, TicketA, HeroA));
            store.FailNextWrite = true;
            Assert.Throws<InvalidOperationException>(() => delivery.QueuePuzzle(ProfileA, "PUZ-001",
                new[] { "D", "D", "D", "R", "R", "R" }, Event, Occurred));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("ticket_ready"));
            delivery.QueuePuzzle(ProfileA, "PUZ-001", new[] { "D", "D", "D", "R", "R", "R" }, Event, Occurred);
            string request = delivery.PendingRequest(ProfileA);
            store.FailNextWrite = true;
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptReceipt(ProfileA,
                ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2)));
            Assert.That(new ReceiptDelivery(store).PendingRequest(ProfileA), Is.EqualTo(request));
            delivery.AcceptReceipt(ProfileA, ReceiptJson(Event, ReceiptA, HeroA, 40, 3, 2));
            store.FailNextWrite = true;
            Assert.Throws<InvalidOperationException>(() => delivery.AcceptState(ProfileA, StateJson(ProfileA, 2, 3)));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("needs_state"));
            delivery.AcceptState(ProfileA, StateJson(ProfileA, 2, 3));
            store.FailNextWrite = true;
            Assert.Throws<InvalidOperationException>(() => delivery.Acknowledge(ProfileA));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Phase, Is.EqualTo("state_reconciled"));
            new ReceiptDelivery(store).Acknowledge(ProfileA);
            Assert.That(new ReceiptDelivery(store).View(ProfileA).Revision, Is.EqualTo(2));
            Assert.That(new ReceiptDelivery(store).View(ProfileA).WalletSparks, Is.EqualTo(3));
        }

        private static ReceiptDelivery PendingA(MemoryJournalStore store)
        {
            var delivery = new ReceiptDelivery(store);
            delivery.SaveTicket(ProfileA, TicketJson(ProfileA, TicketA, HeroA));
            delivery.QueuePuzzle(ProfileA, "PUZ-001", new[] { "D", "D", "D", "R", "R", "R" }, Event, Occurred);
            return delivery;
        }

        private static string TicketJson(Guid profile, Guid ticket, Guid hero)
        {
            return "{\"ticket_id\":\"" + ticket + "\",\"profile_id\":\"" + profile +
                "\",\"kind\":\"puzzle_completed\",\"content_id\":\"PUZ-001\",\"content_version\":\"puzzle-fixtures-0.1.0\",\"balance_version\":\"balance-0.1.0\",\"day_key\":\"2026-09-14\",\"issued_at\":\"2026-09-14T00:00:00Z\",\"expires_at\":\"2026-09-15T00:00:00Z\",\"bound_hero_ids\":[\"" + hero + "\"],\"active_hero_id\":\"" + hero + "\"}";
        }

        private static string ReceiptJson(Guid eventId, Guid receiptId, Guid hero, long xp, long sparks, long revision)
        {
            return "{\"receipt_id\":\"" + receiptId + "\",\"event_id\":\"" + eventId +
                "\",\"status\":\"accepted\",\"xp_delta\":" + xp + ",\"sparks_delta\":" + sparks +
                ",\"expedition_delta\":0,\"trust_delta\":0,\"hero_xp_deltas\":[{\"hero_id\":\"" + hero +
                "\",\"xp_delta\":" + xp + ",\"total_xp\":" + xp + ",\"level\":1}],\"reasons\":[\"" +
                (xp == 0 ? "repeat_solution" : "first_solution") +
                "\"],\"balance_version\":\"balance-0.1.0\",\"content_version\":\"puzzle-fixtures-0.1.0\",\"day_key\":\"2026-09-14\",\"state_revision\":" + revision + "}";
        }

        private static string StateJson(Guid profile, long revision, long sparks)
        {
            return "{\"profile_id\":\"" + profile + "\",\"revision\":" + revision +
                ",\"wallet_sparks\":" + sparks + ",\"heroes\":[{\"hero_id\":\"" +
                (profile == ProfileB ? HeroB : HeroA) +
                "\",\"total_xp\":40,\"level\":1}],\"rewarded_puzzles_by_day\":{},\"solved_puzzle_ids\":[],\"outbox_count\":1}";
        }

        private sealed class MemoryJournalStore : IReceiptJournalStore
        {
            private readonly Dictionary<Guid, string> values = new Dictionary<Guid, string>();
            public bool FailNextWrite { get; set; }

            public string Read(Guid profileId) => values.TryGetValue(profileId, out string value) ? value : null;
            public void Write(Guid profileId, string json)
            {
                if (FailNextWrite) { FailNextWrite = false; throw new InvalidOperationException("Injected owned journal write fault."); }
                values[profileId] = json;
            }
        }

        [Serializable]
        private sealed class JournalProbe
        {
            public string request_json;
        }
    }
}
