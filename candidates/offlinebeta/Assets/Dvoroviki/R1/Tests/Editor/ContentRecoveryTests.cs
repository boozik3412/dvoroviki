#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    // Real changed journal/queue methods, disposable synthetic state only; not a network/server/protector proof.
    public sealed class ContentRecoveryTests
    {
        private const string Key="11111111-1111-4111-8111-111111111111";
        private string root="";
        private sealed class FixtureProtector : IPayloadProtector
        {
            public bool FailNextWrite;
            public byte[] Protect(byte[] value)
            { if(FailNextWrite){FailNextWrite=false;throw new IOException("injected before durable write");}return (byte[])value.Clone(); }
            public byte[] Unprotect(byte[] value)=>(byte[])value.Clone();
        }
        [SetUp] public void Setup()
        { root=Path.Combine(AppContext.BaseDirectory,"content-recovery-fixtures",Guid.NewGuid().ToString("N")); }
        private R1LocalProfile Local(string slot="A",string key=Key,FixtureProtector? protector=null)
        {
            var local=new R1LocalProfile(root,slot,protector??new FixtureProtector());
            if(local.ProfileKey==null)local.Bind(new ProfileState{profile_key=key,revision=0},new Uri("http://127.0.0.1:18314"));
            return local;
        }
        private static Ticket Ticket(string id="ticket-one",string content="route01")=>new Ticket{ticket_id=id,kind="puzzle",content_id=content,revision=7};
        private static byte[] Bytes(string id)=>Encoding.UTF8.GetBytes("{\"command_id\":\""+id+"\",\"event_id\":\""+id+"\",\"expected_revision\":7}");
        private static Receipt Receipt(string id,string receipt="receipt-one")=>new Receipt{event_id=id,receipt_id=receipt,xp_delta=10};
        private static byte[] ReceiptBytes(Receipt receipt)=>Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(receipt));
        private static R1ContentCompletionJournal.Intent Create(R1ContentCompletionJournal journal,string ticket="ticket-one",string content="route01")=>journal.GetOrCreate("puzzle",content,Ticket(ticket,content),Bytes);
        private void NonCommit(string code)
        {
            var local=Local();var j=new R1ContentCompletionJournal(local,Key);var first=Create(j);
            var q=new ProtectedReceiptQueue(local.QueueRoot,Key,new FixtureProtector());q.Enqueue(first.EventId,WireContractPin.Sha256,first.Payload);
            Assert.That(j.RejectIfOwned(first.EventId,first.Payload,code),Is.True);
            var restored=new R1ContentCompletionJournal(Local(),Key);
            Assert.That(restored.Pending("puzzle","route01"),Is.Null);Assert.That(restored.NeedsRestart("puzzle","route01"),Is.True);
            Assert.Throws<InvalidOperationException>(()=>Create(restored,"ticket-two"));
            restored.AuthorizeRestart("puzzle","route01");var next=Create(restored,"ticket-two");
            Assert.That(next.EventId,Is.Not.EqualTo(first.EventId));Assert.That(restored.Find(first.EventId)!.Payload,Is.EqualTo(first.Payload));
            Assert.That(restored.Find(first.EventId)!.TerminalCode,Is.EqualTo(code));Assert.That(q.Pending().Single().Payload,Is.EqualTo(first.Payload));
        }
        [Test] public void StaleRevisionRequiresExplicitFreshTicketAndRetainsAudit()=>NonCommit("stale_revision");
        [Test] public void ExpiredDeliveryRequiresExplicitFreshTicketAndRetainsAudit()=>NonCommit("delivery_expired");
        [Test] public void UnknownOutcomeCannotRejectOrMakeAnotherEvent()
        {
            var j=new R1ContentCompletionJournal(Local(),Key);var first=Create(j);
            foreach(string code in new[]{"network_timeout","network_unavailable","completion_unknown","duplicate_payload"})
                Assert.Throws<InvalidDataException>(()=>j.RejectIfOwned(first.EventId,first.Payload,code));
            Assert.Throws<InvalidOperationException>(()=>j.AuthorizeRestart("puzzle","route01"));
            Assert.That(Create(j,"ticket-two").EventId,Is.EqualTo(first.EventId));Assert.That(j.Pending("puzzle","route01")!.Payload,Is.EqualTo(first.Payload));
        }
        [Test] public void JournalFirstAckWriteFailureRecoversWithoutNewEvent()
        {
            var local=Local();var j=new R1ContentCompletionJournal(local,Key);var first=Create(j);
            var fault=new FixtureProtector();var q=new ProtectedReceiptQueue(local.QueueRoot,Key,fault);q.Enqueue(first.EventId,WireContractPin.Sha256,first.Payload);
            fault.FailNextWrite=true;Assert.Throws<IOException>(()=>j.ConfirmAndAcknowledge(q,first.EventId,first.Payload,Receipt(first.EventId)));
            var restored=new R1ContentCompletionJournal(Local(),Key);var durable=restored.Find(first.EventId)!;
            Assert.That(durable.Receipt,Is.Not.Null);Assert.That(q.Pending().Count,Is.EqualTo(1));
            restored.ConfirmAndAcknowledge(q,first.EventId,first.Payload,durable.Receipt!);
            Assert.That(q.Pending().Count,Is.EqualTo(0));Assert.That(q.Acknowledged().Single().Payload,Is.EqualTo(first.Payload));
        }
        [Test] public void LegacyAckThenJournalFailureRecoversFromDiskAfterRestart()
        {
            var fault=new FixtureProtector();var local=Local(protector:fault);var j=new R1ContentCompletionJournal(local,Key);var first=Create(j);
            var q=new ProtectedReceiptQueue(local.QueueRoot,Key,new FixtureProtector());q.Enqueue(first.EventId,WireContractPin.Sha256,first.Payload);
            var receipt=Receipt(first.EventId);q.Acknowledge(first.EventId,receipt.receipt_id,ReceiptBytes(receipt));
            fault.FailNextWrite=true;Assert.Throws<IOException>(()=>j.ConfirmIfOwned(first.EventId,first.Payload,receipt));
            Assert.That(q.Pending().Count,Is.EqualTo(0));Assert.That(j.Pending("puzzle","route01"),Is.Not.Null);
            var restored=new R1ContentCompletionJournal(Local(),Key);Assert.That(restored.RecoverAcknowledged(q),Is.EqualTo(1));
            Assert.That(restored.Pending("puzzle","route01"),Is.Null);Assert.That(restored.RecoverAcknowledged(q),Is.EqualTo(0));
            Assert.That(restored.Find(first.EventId)!.Receipt!.receipt_id,Is.EqualTo(receipt.receipt_id));
        }
        [Test] public void AckRecoveryRejectsForeignProfileAndChangedPayload()
        {
            var local=Local();var j=new R1ContentCompletionJournal(local,Key);var first=Create(j);
            var other=Local("B","22222222-2222-4222-8222-222222222222");var foreign=new ProtectedReceiptQueue(other.QueueRoot,other.ProfileKey!,new FixtureProtector());
            Assert.Throws<InvalidDataException>(()=>j.RecoverAcknowledged(foreign));
            var q=new ProtectedReceiptQueue(local.QueueRoot,Key,new FixtureProtector());q.Enqueue(first.EventId,WireContractPin.Sha256,Encoding.UTF8.GetBytes("changed"));
            var receipt=Receipt(first.EventId);q.Acknowledge(first.EventId,receipt.receipt_id,ReceiptBytes(receipt));
            Assert.Throws<InvalidDataException>(()=>j.RecoverAcknowledged(q));Assert.That(j.Pending("puzzle","route01"),Is.Not.Null);
        }
        [Test] public void AckRecoveryRejectsMismatchedReceiptAndConflictingConfirmation()
        {
            var local=Local();var j=new R1ContentCompletionJournal(local,Key);var first=Create(j);
            var q=new ProtectedReceiptQueue(local.QueueRoot,Key,new FixtureProtector());q.Enqueue(first.EventId,WireContractPin.Sha256,first.Payload);
            q.Acknowledge(first.EventId,"receipt-one",ReceiptBytes(Receipt(first.EventId,"different")));
            Assert.Throws<InvalidDataException>(()=>j.RecoverAcknowledged(q));
            j.ConfirmIfOwned(first.EventId,first.Payload,Receipt(first.EventId));var changed=Receipt(first.EventId);changed.xp_delta=99;
            Assert.Throws<InvalidDataException>(()=>j.ConfirmIfOwned(first.EventId,first.Payload,changed));
            Assert.That(j.Find(first.EventId)!.Receipt!.xp_delta,Is.EqualTo(10));
        }
        [Test] public void TerminalItemDoesNotPreventOtherJournalConfirmation()
        {
            var local=Local();var j=new R1ContentCompletionJournal(local,Key);var first=Create(j);var second=Create(j,"ticket-two","route02");
            var q=new ProtectedReceiptQueue(local.QueueRoot,Key,new FixtureProtector());
            q.Enqueue(first.EventId,WireContractPin.Sha256,first.Payload);q.Enqueue(second.EventId,WireContractPin.Sha256,second.Payload);
            j.RejectIfOwned(first.EventId,first.Payload,"stale_revision");
            foreach(var pending in q.Pending())
            {
                if(j.Find(pending.EventId)!.Rejected)continue;
                j.ConfirmAndAcknowledge(q,pending.EventId,pending.Payload,Receipt(pending.EventId));
            }
            Assert.That(j.Find(second.EventId)!.Receipt,Is.Not.Null);Assert.That(q.Pending().Single().EventId,Is.EqualTo(first.EventId));
        }
        [Test] public void FallbackNoticeIsOnTargetPageAndResetIsolatesProfile()
        {
            var feedback=new R1OperationFeedback();
            foreach(string target in new[]{"story-page","puzzle"})
            {
                feedback.Information(target,"Локальный материал без серверной награды");
                Assert.That(feedback.ForPage(target),Is.EqualTo("Локальный материал без серверной награды"));
                Assert.That(feedback.ForPage(target=="puzzle"?"puzzles":"stories"),Is.EqualTo(""));
            }
            feedback.ResetContext();Assert.That(feedback.ForPage("story-page"),Is.EqualTo(""));Assert.That(feedback.ForPage("puzzle"),Is.EqualTo(""));
        }
    }
}
