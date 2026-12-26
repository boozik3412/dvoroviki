using System;
using System.Collections.Generic;
using Dvoroviki.ReceiptPrototype.Client;
using NUnit.Framework;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptDiagnosticControllerTests
    {
        [Test]
        public void TicketIssuanceIsRefusedBeforePostWhileCompletionNeedsRecovery()
        {
            var store = new MemoryStore();
            var delivery = new ReceiptDelivery(store);
            var controller = new ReceiptDiagnosticController(delivery);
            Guid profile = ReceiptDelivery.ProfileA;
            Guid ticket = Guid.Parse("20000000-0000-4000-8000-000000000001");
            Guid hero = Guid.Parse("00000000-0000-4000-8000-000000000011");
            Guid eventId = Guid.Parse("30000000-0000-4000-8000-000000000001");
            Assert.That(controller.TryPrepareTicket(profile, out string initial), Is.True);
            Assert.That(initial, Does.Contain("\"content_id\":\"PUZ-001\""));
            delivery.SaveTicket(profile, "{\"ticket_id\":\"" + ticket + "\",\"profile_id\":\"" + profile +
                "\",\"kind\":\"puzzle_completed\",\"content_id\":\"PUZ-001\",\"content_version\":\"puzzle-fixtures-0.1.0\",\"balance_version\":\"balance-0.1.0\",\"day_key\":\"2026-09-14\",\"issued_at\":\"2026-09-14T00:00:00Z\",\"expires_at\":\"2026-09-15T00:00:00Z\",\"bound_hero_ids\":[\"" + hero + "\"],\"active_hero_id\":\"" + hero + "\"}");
            Assert.That(controller.TryPrepareTicket(profile, out string issued), Is.False);
            Assert.That(issued, Is.Null);
            controller.QueueOfflinePuzzle(eventId, DateTimeOffset.Parse("2026-09-14T08:00:00Z"));
            Assert.That(controller.TryPrepareTicket(profile, out string pending), Is.False);
            Assert.That(pending, Is.Null);
            delivery.AcceptReceipt(profile, "{\"receipt_id\":\"40000000-0000-4000-8000-000000000001\",\"event_id\":\"" + eventId +
                "\",\"status\":\"accepted\",\"xp_delta\":40,\"sparks_delta\":3,\"expedition_delta\":0,\"trust_delta\":0,\"hero_xp_deltas\":[{\"hero_id\":\"" + hero +
                "\",\"xp_delta\":40,\"total_xp\":40,\"level\":1}],\"reasons\":[\"first_solution\"],\"balance_version\":\"balance-0.1.0\",\"content_version\":\"puzzle-fixtures-0.1.0\",\"day_key\":\"2026-09-14\",\"state_revision\":2}");
            Assert.That(controller.TryPrepareTicket(profile, out string needsState), Is.False);
            Assert.That(needsState, Is.Null);
            delivery.AcceptState(profile, "{\"profile_id\":\"" + profile +
                "\",\"revision\":2,\"wallet_sparks\":3,\"heroes\":[{\"hero_id\":\"" + hero +
                "\",\"total_xp\":40,\"level\":1}],\"rewarded_puzzles_by_day\":{},\"solved_puzzle_ids\":[],\"outbox_count\":1}");
            Assert.That(controller.TryPrepareTicket(profile, out string beforeAck), Is.False);
            Assert.That(beforeAck, Is.Null);
            delivery.Acknowledge(profile);
            Assert.That(controller.TryPrepareTicket(profile, out string next), Is.True);
            Assert.That(next, Does.Contain("\"profile_id\":\"" + profile + "\""));
        }

        [Test]
        public void LateAStatusDoesNotAppearOnTheVisibleBProfile()
        {
            var controller = new ReceiptDiagnosticController(new ReceiptDelivery(new MemoryStore()));
            controller.SetMessage(ReceiptDelivery.ProfileA, "A ticket sent");
            Assert.That(controller.CurrentMessage, Is.EqualTo("A ticket sent"));
            controller.SelectProfile(ReceiptDelivery.ProfileB);
            Assert.That(controller.CurrentMessage, Is.Empty);
            controller.SetMessage(ReceiptDelivery.ProfileA, "A receipt arrived late");
            Assert.That(controller.CurrentMessage, Is.Empty);
            controller.SelectProfile(ReceiptDelivery.ProfileA);
            Assert.That(controller.CurrentMessage, Is.EqualTo("A receipt arrived late"));
        }

        [Test]
        public void OfflineCompletionStaysPendingAndLateAResultCannotChangeVisibleB()
        {
            var store = new MemoryStore();
            var delivery = new ReceiptDelivery(store);
            Guid a = ReceiptDelivery.ProfileA;
            Guid b = ReceiptDelivery.ProfileB;
            Guid hero = Guid.Parse("00000000-0000-4000-8000-000000000011");
            Guid ticket = Guid.Parse("20000000-0000-4000-8000-000000000001");
            Guid eventId = Guid.Parse("30000000-0000-4000-8000-000000000001");
            delivery.SaveTicket(a, "{\"ticket_id\":\"" + ticket + "\",\"profile_id\":\"" + a +
                "\",\"kind\":\"puzzle_completed\",\"content_id\":\"PUZ-001\",\"content_version\":\"puzzle-fixtures-0.1.0\",\"balance_version\":\"balance-0.1.0\",\"day_key\":\"2026-09-14\",\"issued_at\":\"2026-09-14T00:00:00Z\",\"expires_at\":\"2026-09-15T00:00:00Z\",\"bound_hero_ids\":[\"" + hero + "\"],\"active_hero_id\":\"" + hero + "\"}");

            var controller = new ReceiptDiagnosticController(delivery);
            controller.QueueOfflinePuzzle(eventId, DateTimeOffset.Parse("2026-09-14T08:00:00Z"));
            Assert.That(controller.CurrentView.Phase, Is.EqualTo("pending_send"));
            string aRequest = delivery.PendingRequest(a);
            controller.SelectProfile(b);
            Assert.That(controller.CurrentView.Phase, Is.EqualTo("empty"));
            Assert.Throws<InvalidOperationException>(() => controller.QueueOfflinePuzzle(Guid.NewGuid(), DateTimeOffset.UtcNow));

            // The network operation captured A before the UI switched to B.
            delivery.AcceptReceipt(a, "{\"receipt_id\":\"40000000-0000-4000-8000-000000000001\",\"event_id\":\"" + eventId +
                "\",\"status\":\"accepted\",\"xp_delta\":40,\"sparks_delta\":3,\"expedition_delta\":0,\"trust_delta\":0,\"hero_xp_deltas\":[{\"hero_id\":\"" + hero +
                "\",\"xp_delta\":40,\"total_xp\":40,\"level\":1}],\"reasons\":[\"first_solution\"],\"balance_version\":\"balance-0.1.0\",\"content_version\":\"puzzle-fixtures-0.1.0\",\"day_key\":\"2026-09-14\",\"state_revision\":2}");
            Assert.That(controller.CurrentView.Phase, Is.EqualTo("empty"));
            controller.SelectProfile(a);
            Assert.That(controller.CurrentView.Phase, Is.EqualTo("needs_state"));
            Assert.That(store.Read(a), Does.Contain(eventId.ToString("D")));
            Assert.That(aRequest, Does.Contain(eventId.ToString("D")));
        }

        private sealed class MemoryStore : IReceiptJournalStore
        {
            private readonly Dictionary<Guid, string> values = new Dictionary<Guid, string>();
            public string Read(Guid id) => values.TryGetValue(id, out string value) ? value : null;
            public void Write(Guid id, string json) => values[id] = json;
        }
    }
}
