#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    public sealed class CareViewStateTests
    {
        private static CareViewState View(long revision = 5) => new CareViewState(new object(), new object(), new object(), "profile-A", "A", 7, revision);
        private static CareState Needs(long revision, long hunger = 40) => new CareState { revision = revision, hunger = hunger, energy = 50, mood = 60 };
        private static Receipt Receipt(string id = "event-one", long revision = 6) => new Receipt { event_id = id, receipt_id = "receipt-one", revision = revision, trust_delta = 2, xp_delta = 0 };

        [Test] public void StaleProfileViewAndSessionCannotOwnContinuation()
        {
            object api = new object(), credentials = new object(), local = new object();
            var view = new CareViewState(api, credentials, local, "profile-A", "A", 7, 5);
            bool Current(object? active, bool open = true, string page = "care", object? a = null, object? c = null,
                object? l = null, string key = "profile-A", string slot = "A", long generation = 7) =>
                view.IsCurrent(active, open, page, a ?? api, c ?? credentials, l ?? local, key, slot, generation);
            Assert.That(Current(view), Is.True);
            Assert.That(Current(new CareViewState(api, credentials, local, "profile-A", "A", 7, 5)), Is.False);
            Assert.That(Current(view, open: false), Is.False);
            Assert.That(Current(view, page: "team"), Is.False);
            Assert.That(Current(view, a: new object()), Is.False);
            Assert.That(Current(view, c: new object()), Is.False);
            Assert.That(Current(view, l: new object()), Is.False);
            Assert.That(Current(view, key: "profile-B"), Is.False);
            Assert.That(Current(view, slot: "B"), Is.False);
            Assert.That(Current(view, generation: 8), Is.False);
        }
        [Test] public void AcknowledgedReceiptNeedsFreshActualValuesBeforeNextAction()
        {
            var view = View(); view.BeginRefresh(); Assert.That(view.ApplyNeeds(Needs(5)), Is.True);
            Assert.That(view.CanSubmit, Is.True); view.BeginAction(); view.Queued("event-one");
            Assert.That(view.CanSubmit, Is.False); Assert.That(view.Confirmation, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => view.Acknowledged(Receipt("foreign")));
            Assert.That(view.PendingCare, Is.EqualTo(1)); Assert.That(view.Confirmation, Is.Empty);
            view.Acknowledged(Receipt());
            Assert.That(view.Confirmation, Does.Contain("Доверие: 2, XP: 0"));
            Assert.That(view.Needs!.Hunger, Is.EqualTo(40)); // No optimistic +delta.
            Assert.That(view.CanSubmit, Is.False);
            view.BeginRefresh(); view.ObservePending(0); Assert.That(view.ApplyNeeds(Needs(6, 73)), Is.True);
            Assert.That(view.Needs!.Hunger, Is.EqualTo(73)); Assert.That(view.CanSubmit, Is.True);
            Assert.That(view.Confirmation, Does.Contain("Сервер подтвердил"));
        }
        [Test] public void UnknownOrReopenedPendingCareBlocksFreshCommand()
        {
            var view = View(); view.ApplyNeeds(Needs(5)); view.BeginAction(); view.Queued("event-one"); view.RequestFailed();
            Assert.That(view.PendingCare, Is.EqualTo(1)); Assert.That(view.Confirmation, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => view.BeginAction());
            view.BeginRefresh(); view.ApplyNeeds(Needs(5, 42));
            Assert.That(view.CanSubmit, Is.False); // A successful GET is not acknowledgement.
            var reopened = View(); reopened.ObservePending(1); reopened.ApplyNeeds(Needs(6));
            Assert.That(reopened.CanSubmit, Is.False);
            Assert.Throws<InvalidOperationException>(() => reopened.BeginAction());
            reopened.ObservePending(0); reopened.BeginRefresh(); reopened.ApplyNeeds(Needs(6));
            Assert.That(reopened.CanSubmit, Is.True); // Existing queue resolution, no synthetic receipt.
            Assert.That(reopened.Confirmation, Is.Empty);
        }
        [Test] public void FailedOrOlderRefreshRetainsReceiptWithoutInventingNeeds()
        {
            var view = View(); var initial = Needs(5); view.ApplyNeeds(initial); initial.hunger = 99;
            Assert.That(view.Needs!.Hunger, Is.EqualTo(40));
            view.BeginAction(); view.Queued("event-one"); view.Acknowledged(Receipt()); view.RequestFailed();
            string confirmation = view.Confirmation;
            Assert.That(view.CanSubmit, Is.False); Assert.That(confirmation, Is.Not.Empty);
            view.BeginRefresh(); Assert.That(view.ApplyNeeds(Needs(5, 90)), Is.False);
            Assert.That(view.Needs!.Hunger, Is.EqualTo(40)); Assert.That(view.CanSubmit, Is.False);
            Assert.That(view.Confirmation, Is.EqualTo(confirmation));
            view.RequireRevision(8); Assert.That(view.ApplyNeeds(Needs(7)), Is.False);
            Assert.That(view.ApplyNeeds(Needs(8, 21)), Is.True);
            Assert.That(view.Needs!.Hunger, Is.EqualTo(21)); Assert.That(view.CanSubmit, Is.True);
        }
    }
}
