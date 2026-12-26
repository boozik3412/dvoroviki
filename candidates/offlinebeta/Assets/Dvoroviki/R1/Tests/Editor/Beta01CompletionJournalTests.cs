#nullable enable
using System;
using System.IO;
using System.Text;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.R1.Tests
{
    // Prepared for the separately authorized Unity test run. Not executed by source checks.
    public sealed class Beta01CompletionJournalTests
    {
        private string root = "";
        private sealed class FixtureProtector : IPayloadProtector
        {
            public byte[] Protect(byte[] value) => (byte[])value.Clone();
            public byte[] Unprotect(byte[] value) => (byte[])value.Clone();
        }
        [SetUp] public void Setup()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Assert.That(project.Replace('\\','/'), Is.EqualTo("X:/DvorovikiBuilds/dv-beta-c08-20261030/client"), "Only the new owned beta projection may run these fixtures.");
            root = Path.Combine(project, "Beta01TestScratch", Guid.NewGuid().ToString("N"));
        }
        private R1LocalProfile Local(string slot = "A", string key = "profile-a")
        {
            var value = new R1LocalProfile(root, slot, new FixtureProtector());
            value.Bind(new ProfileState { profile_key = key, revision = 0 }, new Uri("http://127.0.0.1:18089"));return value;
        }
        private static Ticket Ticket(string id = "ticket-one") => new Ticket { ticket_id = id, kind = "puzzle", content_id = "route-01", revision = 7 };
        private static byte[] Bytes(string id) => Encoding.UTF8.GetBytes("{\"event_id\":\"" + id + "\",\"answer\":\"first\"}");
        [Test] public void DoubleCheckReusesOriginalEventAndPayload()
        {
            var journal = new R1ContentCompletionJournal(Local(), "profile-a");int encoded = 0;
            var first = journal.GetOrCreate("puzzle", "route-01", Ticket(), id => { encoded++;return Bytes(id); });
            var second = journal.GetOrCreate("puzzle", "route-01", Ticket(), _ => throw new Exception("Second command must not be encoded"));
            Assert.That(second.EventId, Is.EqualTo(first.EventId));Assert.That(second.Payload, Is.EqualTo(first.Payload));Assert.That(encoded, Is.EqualTo(1));
        }
        [Test] public void RestartBeforeEnqueueRetainsIntent()
        {
            var first = new R1ContentCompletionJournal(Local(), "profile-a").GetOrCreate("puzzle", "route-01", Ticket(), Bytes);
            var restored = new R1ContentCompletionJournal(Local(), "profile-a").Pending("puzzle", "route-01");
            Assert.That(restored, Is.Not.Null);Assert.That(restored!.EventId, Is.EqualTo(first.EventId));Assert.That(restored.Payload, Is.EqualTo(first.Payload));
        }
        [Test] public void PendingContentDoesNotAcceptSecondTicket()
        {
            var journal = new R1ContentCompletionJournal(Local(), "profile-a");var first = journal.GetOrCreate("puzzle", "route-01", Ticket(), Bytes);
            var next = journal.GetOrCreate("puzzle", "route-01", Ticket("new-ticket"), _ => throw new Exception("Unresolved intent replaced"));
            Assert.That(next.EventId, Is.EqualTo(first.EventId));
        }
        [Test] public void ConfirmedTicketNeverCreatesAnotherAwardCommand()
        {
            var journal = new R1ContentCompletionJournal(Local(), "profile-a");var first = journal.GetOrCreate("puzzle", "route-01", Ticket(), Bytes);
            journal.ConfirmIfOwned(first.EventId, new Receipt { event_id = first.EventId, receipt_id = "receipt-one", xp_delta = 10 });
            var next = journal.GetOrCreate("puzzle", "route-01", Ticket(), _ => throw new Exception("Confirmed ticket replaced"));
            Assert.That(next.Receipt, Is.Not.Null);Assert.That(journal.Pending("puzzle", "route-01"), Is.Null);
        }
        [Test] public void ProfileBDoesNotInheritProfileAIntent()
        {
            new R1ContentCompletionJournal(Local(), "profile-a").GetOrCreate("puzzle", "route-01", Ticket(), Bytes);
            Assert.That(new R1ContentCompletionJournal(Local("B", "profile-b"), "profile-b").Pending("puzzle", "route-01"), Is.Null);
        }
        [Test] public void WrongReceiptAndWrongContentFailWithoutReplacingIntent()
        {
            var journal = new R1ContentCompletionJournal(Local(), "profile-a");var first = journal.GetOrCreate("puzzle", "route-01", Ticket(), Bytes);
            Assert.Throws<InvalidDataException>(() => journal.ConfirmIfOwned(first.EventId, new Receipt { event_id = "foreign", receipt_id = "receipt-one" }));
            Assert.Throws<InvalidDataException>(() => journal.GetOrCreate("story", "route-01", Ticket(), Bytes));
            Assert.That(journal.Pending("puzzle", "route-01")!.EventId, Is.EqualTo(first.EventId));
        }
        [Test] public void CallerCannotMutateRetainedPayload()
        {
            var journal = new R1ContentCompletionJournal(Local(), "profile-a");var first = journal.GetOrCreate("puzzle", "route-01", Ticket(), Bytes);
            byte[] copy = first.Payload;copy[0] = 0;Assert.That(journal.Pending("puzzle", "route-01")!.Payload[0], Is.Not.EqualTo(0));
        }
        [Test] public void EncodingFailureDoesNotReserveOrEnqueueAnything()
        {
            var journal = new R1ContentCompletionJournal(Local(), "profile-a");
            Assert.Throws<IOException>(() => journal.GetOrCreate("puzzle", "route-01", Ticket(), _ => throw new IOException("fixture")));
            Assert.That(journal.Pending("puzzle", "route-01"), Is.Null);
        }
    }
}
