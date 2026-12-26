#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    public sealed class TeamLegacyCompatibilityTests
    {
        private const string Key = "11111111-1111-4111-8111-111111111111";
        private const string OtherKey = "22222222-2222-4222-8222-222222222222";
        private const string HeroId = "33333333-3333-4333-8333-333333333333";
        private sealed class FixtureProtector : IPayloadProtector
        { public byte[] Protect(byte[] value) => (byte[])value.Clone(); public byte[] Unprotect(byte[] value) => (byte[])value.Clone(); }
        private static string NewRoot()
        {
#if UNITY_EDITOR
            return Path.Combine(UnityEngine.Application.temporaryCachePath, "team-compat-fixtures", Guid.NewGuid().ToString("N"));
#else
            return Path.Combine(ManagedFixtureEnvironment.Root, Guid.NewGuid().ToString("N"));
#endif
        }
        private static ProfileState Profile(long revision = 10) => new ProfileState {
            profile_key = Key, revision = revision, active_hero_id = HeroId,
            heroes = new[] { new Hero { hero_id = HeroId, archetype = "impulse", level = 4, stage = 1 } },
            inventory = new[] { "fixture.cosmetic.ribbon" }, equipped_item_ids = new[] { "fixture.cosmetic.ribbon" }
        };
        private static WireCodec Codec()
        {
#if UNITY_EDITOR
            return new WireCodec(UnityEngine.Resources.Load<UnityEngine.TextAsset>(WireContractPin.ResourceName).bytes);
#else
            return new WireCodec(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "team-loadout-fixtures", "contract-v1.3-e02-loadout02.json")));
#endif
        }
        private static R1LocalProfile Local(string root)
        { var local = new R1LocalProfile(root, "A", new FixtureProtector()); local.Bind(Profile(), new Uri("http://127.0.0.1:18314")); return local; }
        private static Receipt Receipt(string id) => new Receipt { event_id = id, receipt_id = Guid.NewGuid().ToString("D"), status = "accepted", reward_state = "granted", rules_version = "r1-rules-1", revision = 11 };

        [Test] public void LegacyCacheRequiresRefreshWithoutChangingOriginalBytesOrIdentity()
        {
            string root = NewRoot(); var local = Local(root);
            JObject legacy = JObject.FromObject(Profile()); legacy.Remove("equipped_item_ids");
            local.WriteFeatureRecord("server-state", legacy);
            string path = Path.Combine(root, "slot-A", "server-state" + R1PlatformSecurity.ProtectedExtension);
            byte[] before = File.ReadAllBytes(path);
            Assert.That(local.CachedProfile, Is.Null); Assert.That(local.CachedProfileRequiresRefresh, Is.True);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before)); Assert.That(local.ProfileKey, Is.EqualTo(Key));
            Assert.Throws<InvalidDataException>(() => Codec().Decode<ProfileState>(Encoding.UTF8.GetBytes(legacy.ToString(Formatting.None))));
            local.SaveSnapshot(Codec().Decode<ProfileState>(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Profile(11)))));
            Assert.That(local.CachedProfileRequiresRefresh, Is.False);
            Assert.That(local.CachedProfile!.equipped_item_ids, Is.EqualTo(new[] { "fixture.cosmetic.ribbon" }));
            Assert.That(File.ReadAllBytes(path + ".previous"), Is.EqualTo(before));
            legacy["equipped_item_ids"] = JValue.CreateNull(); local.WriteFeatureRecord("server-state", legacy); before = File.ReadAllBytes(path);
            Assert.That(local.CachedProfile, Is.Null); Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
            legacy["profile_key"] = OtherKey; local.WriteFeatureRecord("server-state", legacy); before = File.ReadAllBytes(path);
            Assert.Throws<InvalidDataException>(() => { _ = local.CachedProfile; });
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        }
        [Test] public void Previous4ebTypedPendingKeepsExactHashPayloadEventThroughAcknowledgement()
        {
            var local = Local(NewRoot()); var queue = new ProtectedReceiptQueue(local.QueueRoot, Key, new FixtureProtector());
            var journal = new R1ContentCompletionJournal(local, Key); var codec = Codec();
            var ticket = new Ticket { ticket_id = "44444444-4444-4444-8444-444444444444", kind = "puzzle", content_id = "PUZ-007", revision = 10 };
            var intent = journal.GetOrCreate("puzzle", "PUZ-007", ticket, id => codec.Encode(new Completion {
                command_id = id, event_id = id, expected_revision = 10, ticket_id = ticket.ticket_id,
                kind = "puzzle", answer = new RouteCommandsAnswer { commands = new[] { "D" } }
            }));
            queue.Enqueue(intent.EventId, R1ContentCompletionJournal.PreviousEquipmentContract, intent.Payload);
            string file = Directory.GetFiles(local.QueueRoot, "*.rq1", SearchOption.AllDirectories).Single(); byte[] before = File.ReadAllBytes(file);
            Assert.That(journal.TryPendingForReplay(queue, intent.EventId, intent.Payload, out PendingSubmission? retained), Is.True);
            Assert.That(retained!.ContractHash, Is.EqualTo(R1ContentCompletionJournal.PreviousEquipmentContract));
            Assert.That(retained.Payload, Is.EqualTo(intent.Payload)); Assert.That(File.ReadAllBytes(file), Is.EqualTo(before));
            codec.ValidatePendingRequest<Completion>(retained.Payload);
            Assert.Throws<InvalidDataException>(() => queue.Enqueue(intent.EventId, WireContractPin.Sha256, intent.Payload)); // Caller must skip retagging enqueue.
            Receipt receipt = Receipt(intent.EventId); journal.ConfirmAndAcknowledge(queue, intent.EventId, intent.Payload, receipt);
            var ack = queue.Acknowledged().Single(); Assert.That(ack.EventId, Is.EqualTo(intent.EventId)); Assert.That(ack.Payload, Is.EqualTo(intent.Payload));
            Assert.That(Encoding.UTF8.GetString(File.ReadAllBytes(file)), Does.Contain(R1ContentCompletionJournal.PreviousEquipmentContract));
            Assert.That(queue.Pending(), Is.Empty);
            string careId = Guid.NewGuid().ToString("D"); byte[] care = codec.Encode(new Care { command_id = careId, event_id = careId, expected_revision = 11, action = "feed" });
            queue.Enqueue(careId, R1ContentCompletionJournal.PreviousEquipmentContract, care, ReceiptSubmissionKind.Care);
            var pendingCare = queue.Pending().Single();
            Assert.That(R1ContentCompletionJournal.SupportsPendingContract(pendingCare.ContractHash, pendingCare.Kind), Is.True);
            codec.ValidatePendingRequest<Care>(pendingCare.Payload); Assert.That(pendingCare.Payload, Is.EqualTo(care));
        }
        [Test] public void UnknownOrOrphanPendingBlocksReplacementAndRejectsChangedPayloadOrProfile()
        {
            var local = Local(NewRoot()); var queue = new ProtectedReceiptQueue(local.QueueRoot, Key, new FixtureProtector());
            var journal = new R1ContentCompletionJournal(local, Key);
            var ticket = new Ticket { ticket_id = "unresolved", kind = "puzzle", content_id = "PUZ-007", revision = 10 };
            var intent = journal.GetOrCreate("puzzle", "PUZ-007", ticket, id => Encoding.UTF8.GetBytes("{\"event_id\":\"" + id + "\"}"));
            queue.Enqueue(intent.EventId, new string('a', 64), intent.Payload);
            Assert.That(journal.HasUnmappedPendingCompletion(queue), Is.True);
            Assert.That(journal.TryPendingForReplay(queue, intent.EventId, intent.Payload, out PendingSubmission? retained), Is.False);
            Assert.That(retained!.EventId, Is.EqualTo(intent.EventId)); Assert.That(retained.ContractHash, Is.EqualTo(new string('a', 64)));
            bool encodedReplacement = false;
            var same = journal.GetOrCreate("puzzle", "PUZ-007", new Ticket { ticket_id = "new-ticket", kind = "puzzle", content_id = "PUZ-007" }, id => { encodedReplacement = true; return new byte[] { 1 }; });
            Assert.That(encodedReplacement, Is.False); Assert.That(same.EventId, Is.EqualTo(intent.EventId));
            Assert.Throws<InvalidDataException>(() => journal.TryPendingForReplay(queue, intent.EventId, new byte[] { 1 }, out _));
            Assert.Throws<InvalidDataException>(() => journal.TryPendingForReplay(new ProtectedReceiptQueue(local.QueueRoot, OtherKey, new FixtureProtector()), intent.EventId, intent.Payload, out _));
            string orphan = Guid.NewGuid().ToString("D"); queue.Enqueue(orphan, R1ContentCompletionJournal.PreviousEquipmentContract, new byte[] { 1 });
            Assert.That(journal.HasUnmappedPendingCompletion(queue), Is.True); Assert.That(queue.Pending().Count, Is.EqualTo(2));
            Assert.That(R1ContentCompletionJournal.SupportsPendingContract(new string('a', 64), ReceiptSubmissionKind.Completion), Is.False);
            Assert.That(R1ContentCompletionJournal.SupportsPendingContract(R1ContentCompletionJournal.PreviousEquipmentContract, (ReceiptSubmissionKind)99), Is.False);
        }
    }
}
