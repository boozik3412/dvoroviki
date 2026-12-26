#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    public sealed class AutomaticsDraft20Tests
    {
        // Fixture-only access across the Editor/runtime assembly boundary; production remains internal.
        private static JObject? ReadRecord(R1LocalProfile local, string name) => (JObject?)typeof(R1LocalProfile)
            .GetMethod("ReadFeatureRecord", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(local, new object[] { name });
        private static void WriteRecord(R1LocalProfile local, string name, JObject value) => typeof(R1LocalProfile)
            .GetMethod("WriteFeatureRecord", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(local, new object[] { name, value });
        private string root = string.Empty;
        private sealed class FixtureProtector : IPayloadProtector
        {
            public byte[] Protect(byte[] bytes) => (byte[])bytes.Clone();
            public byte[] Unprotect(byte[] bytes) => (byte[])bytes.Clone();
        }
        [SetUp] public void Setup()
        {
            // A fresh synthetic directory only, no app/device/profile save is loaded.
            root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "AutomaticsDraft20Fixtures", Guid.NewGuid().ToString("N")));
        }
        private R1LocalProfile Local(string slot = "A") => new R1LocalProfile(root, slot, new FixtureProtector());
        private static MatchSnapshot Match(string state = "waiting") => new MatchSnapshot
        {
            match_id = "draft20-match", mode = "automatics", state = state, self_seat = 0,
            seats = new[] { new Seat { seat = 0 }, new Seat { seat = 1 } },
            automatics = new AutomaticsView { rules_version = WireContractPin.AutomaticsRules }
        };
        private static bool Apply(MatchSnapshot? state, bool connected = true, bool fresh = true, bool pending = false,
            string match = "draft20-match", long seat = 0, string? rules = null, AutomaticsBlueprint? blueprint = null) =>
            AutomaticsDraft20Apply.Allowed(state, match, seat, rules ?? WireContractPin.AutomaticsRules,
                connected, fresh, pending, blueprint ?? R1AutomaticsProgram.Default());

        [Test] public void MissingDraftNeedsNoAccountAndIsNotWrittenOnOpen()
        {
            var profile = Local(); var draft = new AutomaticsDraft20Store(profile).Load();
            Assert.That(draft.State, Is.EqualTo(AutomaticsDraft20State.Empty));
            Assert.That(R1AutomaticsProgram.Check(draft.Blueprint).Valid, Is.True);
            Assert.That(Directory.Exists(root), Is.False);
        }
        [Test] public void SavedModulesAndOrderedCardsSurviveProfileAndStoreRecreation()
        {
            var store = new AutomaticsDraft20Store(Local()); var record = store.Load();
            AutomaticsBlueprint draft = record.Blueprint!;
            draft.modules = new[] { "move", "impulse", "dash" };
            draft.cards[0] = new AutomaticsCard { condition = "energy_at_least", threshold = 5, action = "dash" };
            draft.cards[1] = new AutomaticsCard { condition = "always", threshold = 0, action = "move" };
            draft.cards = draft.cards.Reverse().ToArray();
            store.Save(record, draft);
            AutomaticsDraft20Record reopened = new AutomaticsDraft20Store(Local()).Load();
            Assert.That(reopened.State, Is.EqualTo(AutomaticsDraft20State.Loaded));
            Assert.That(reopened.Blueprint!.modules, Is.EqualTo(draft.modules));
            Assert.That(reopened.Blueprint.cards.Select(card => card.action), Is.EqualTo(new[] { "move", "dash" }));
            Assert.That(reopened.Blueprint.cards[1].threshold, Is.EqualTo(5));
        }
        [Test] public void ProfileBDoesNotLoadOrOverwriteProfileADraft()
        {
            var a = new AutomaticsDraft20Store(Local()); a.Save(a.Load(), R1AutomaticsProgram.Default());
            var b = new AutomaticsDraft20Store(Local("B")); Assert.That(b.Load().State, Is.EqualTo(AutomaticsDraft20State.Empty));
            var changed = R1AutomaticsProgram.Default(); changed.modules = new[] { "move", "impulse", "dash" };
            b.Save(b.Load(), changed);
            Assert.That(new AutomaticsDraft20Store(Local()).Load().Blueprint!.modules, Does.Contain("repair"));
            Assert.That(new AutomaticsDraft20Store(Local("B")).Load().Blueprint!.modules, Does.Contain("dash"));
        }
        [Test] public void InvalidBudgetAndRemovedActionAreRetainedWithRepairReasons()
        {
            var store = new AutomaticsDraft20Store(Local()); var record = store.Load(); var draft = record.Blueprint!;
            draft.modules = new[] { "move", "impulse", "repair", "dash" };
            draft.cards[0].action = "shield";
            store.Save(record, draft);
            var reopened = new AutomaticsDraft20Store(Local()).Load(); var check = R1AutomaticsProgram.Check(reopened.Blueprint);
            Assert.That(reopened.CanWrite, Is.True); Assert.That(check.Valid, Is.False);
            Assert.That(check.Problems.Any(reason => reason.Contains("Бюджет")), Is.True);
            Assert.That(check.CardProblems[0].Any(reason => reason.Contains("снят")), Is.True);
            Assert.That(reopened.Blueprint!.cards[0].action, Is.EqualTo("shield"));
            Assert.That(Apply(Match(), blueprint: reopened.Blueprint), Is.False);
        }
        [Test] public void InvalidThresholdIsNotSilentlyNormalizedAndCanBeExplicitlyRepaired()
        {
            var store = new AutomaticsDraft20Store(Local()); var record = store.Load(); var draft = record.Blueprint!;
            draft.cards[0].condition = "hp_at_most"; draft.cards[0].threshold = 13;
            record = store.Save(record, draft); Assert.That(record.Blueprint!.cards[0].threshold, Is.EqualTo(13));
            Assert.That(R1AutomaticsProgram.Check(record.Blueprint).Valid, Is.False);
            var repaired = AutomaticsDraft20Store.Copy(record.Blueprint); repaired.cards[0].threshold = 12;
            store.Save(record, repaired); Assert.That(R1AutomaticsProgram.Check(new AutomaticsDraft20Store(Local()).Load().Blueprint).Valid, Is.True);
        }
        [Test] public void UnknownRulesAndContentKeepOriginalRecordAndRejectOverwrite()
        {
            string parent = root;
            foreach (string field in new[] { "rules_version", "content_version" })
            {
                root = Path.Combine(parent, field);
                var local = Local(); var store = new AutomaticsDraft20Store(local); store.Save(store.Load(), R1AutomaticsProgram.Default());
                JObject original = ReadRecord(local, AutomaticsDraft20Store.RecordName)!; original[field] = "obsolete";
                WriteRecord(local, AutomaticsDraft20Store.RecordName, original);
                var reopened = store.Load(); Assert.That(reopened.State, Is.EqualTo(AutomaticsDraft20State.Unsupported));
                Assert.Throws<InvalidDataException>(() => store.Save(reopened, R1AutomaticsProgram.Default()));
                Assert.That(JToken.DeepEquals(original, ReadRecord(local, AutomaticsDraft20Store.RecordName)), Is.True);
            }
        }
        [Test] public void ForeignSlotUnknownFieldAndBrokenCardAreNotReset()
        {
            string parent = root;
            foreach (Action<JObject> corrupt in new Action<JObject>[] {
                value => value["slot"] = "B", value => value["unknown"] = "fixture",
                value => value["blueprint"]!["cards"] = new JArray(), value => value["blueprint"]!["cards"]![0]!["threshold"] = true })
            {
                root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
                var local = Local(); var store = new AutomaticsDraft20Store(local); store.Save(store.Load(), R1AutomaticsProgram.Default());
                JObject original = ReadRecord(local, AutomaticsDraft20Store.RecordName)!; corrupt(original); WriteRecord(local, AutomaticsDraft20Store.RecordName, original);
                var reopened = store.Load(); Assert.That(reopened.State, Is.EqualTo(AutomaticsDraft20State.Damaged));
                Assert.That(reopened.Blueprint, Is.Null); Assert.Throws<InvalidDataException>(() => store.Save(reopened, R1AutomaticsProgram.Default()));
                Assert.That(JToken.DeepEquals(original, ReadRecord(local, AutomaticsDraft20Store.RecordName)), Is.True);
            }
        }
        [Test] public void StaleOrOtherProfileRecordCannotReplaceNewerLocalDraft()
        {
            var local = Local(); var first = new AutomaticsDraft20Store(local); var old = first.Load();
            var second = new AutomaticsDraft20Store(local); var changed = R1AutomaticsProgram.Default(); changed.cards = changed.cards.Reverse().ToArray();
            second.Save(second.Load(), changed);
            Assert.Throws<InvalidDataException>(() => first.Save(old, R1AutomaticsProgram.Default()));
            Assert.Throws<InvalidDataException>(() => new AutomaticsDraft20Store(Local("B")).Save(old, changed));
            Assert.That(first.Load().Blueprint!.cards[0].action, Is.EqualTo("move"));
        }
        [Test] public void MalformedProtectedRecordRemainsUnavailableWithoutResetOrOverwrite()
        {
            var local = Local(); var store = new AutomaticsDraft20Store(local); store.Save(store.Load(), R1AutomaticsProgram.Default());
            string file = Path.Combine(root, "slot-A", AutomaticsDraft20Store.RecordName + R1PlatformSecurity.ProtectedExtension);
            byte[] corrupt = System.Text.Encoding.UTF8.GetBytes("{not-valid-json");
            File.WriteAllBytes(file, corrupt); // Only our isolated identity-protector fixture, no real protected data.
            var opened = new AutomaticsDraft20Store(Local()).Load();
            Assert.That(opened.State, Is.EqualTo(AutomaticsDraft20State.Unavailable));
            Assert.Throws<InvalidDataException>(() => store.Save(opened, R1AutomaticsProgram.Default()));
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(corrupt));
        }
        [Test] public void SavingDraftCreatesNoBindingSessionMatchOutboxOrRewardFields()
        {
            var local = Local(); var store = new AutomaticsDraft20Store(local); store.Save(store.Load(), R1AutomaticsProgram.Default());
            JObject saved = ReadRecord(local, AutomaticsDraft20Store.RecordName)!;
            Assert.That(saved.Properties().Select(p => p.Name).OrderBy(name => name),
                Is.EqualTo(new[] { "blueprint", "content_version", "rules_version", "schema", "slot" }));
            foreach (string name in new[] { "binding", "session", "match", "server-state", "automatics-c05", "automatics-c03" })
                Assert.That(ReadRecord(local, name), Is.Null);
            Assert.That(Directory.Exists(local.QueueRoot), Is.False);
        }
        [Test] public void ApplyRejectsWrongMatchSeatRulesReadyRunningPendingAndDisconnected()
        {
            Assert.That(Apply(Match()), Is.True); Assert.That(Apply(Match("ready")), Is.True);
            Assert.That(Apply(null), Is.False); Assert.That(Apply(Match(), match: "other"), Is.False);
            Assert.That(Apply(Match(), seat: 1), Is.False); Assert.That(Apply(Match(), rules: "old"), Is.False);
            Assert.That(Apply(Match(), connected: false), Is.False); Assert.That(Apply(Match(), fresh: false), Is.False);
            Assert.That(Apply(Match(), pending: true), Is.False);
            foreach (string state in new[] { "running", "settled", "cancelled", "interrupted" }) Assert.That(Apply(Match(state)), Is.False);
            var ready = Match(); ready.seats[0].ready = true; Assert.That(Apply(ready), Is.False);
            var wrongRules = Match(); wrongRules.automatics!.rules_version = "old"; Assert.That(Apply(wrongRules), Is.False);
        }
        [Test] public void DraftCopiesAndCanonicalSubmissionDoNotAliasStoredProgram()
        {
            var store = new AutomaticsDraft20Store(Local()); var saved = store.Save(store.Load(), R1AutomaticsProgram.Default());
            var copy = AutomaticsDraft20Store.Copy(saved.Blueprint!); copy.cards[0].action = "shield";
            Assert.That(saved.Blueprint!.cards[0].action, Is.EqualTo("impulse"));
            AutomaticSubmission submission = R1AutomaticsProgram.Submit(saved.Blueprint);
            Assert.That(submission.rules_version, Is.EqualTo(WireContractPin.AutomaticsRules));
            Assert.That(submission.blueprint_sha256, Has.Length.EqualTo(64));
            Assert.That(new AutomaticsDraft20Store(Local()).Load().Blueprint!.cards[0].action, Is.EqualTo("impulse"));
        }
    }
}
