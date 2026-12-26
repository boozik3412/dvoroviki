#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using Dvoroviki.Activity.Client;
using Dvoroviki.R1.Platform;

namespace Dvoroviki.R1.Tests
{
    public sealed class R1CoreIntegrationTests
    {
        [Test]
        public void CanonicalVarezhkaSignalUsesDirectionAndPublishedErratum()
        {
            TextAsset source = Resources.Load<TextAsset>(WireContractPin.ResourceName);
            var codec = new WireCodec(source.bytes);
            var contract = Newtonsoft.Json.Linq.JObject.Parse(source.text);
            Assert.AreEqual(WireContractPin.VarezhkaRules, (string)contract["rules"]!["varezhka"]!["version"]!);
            byte[] frame = codec.Encode(new MatchCommand { match_id = Guid.NewGuid().ToString("D"), command_id = Guid.NewGuid().ToString("D"),
                expected_revision = 1, action = "varezhka.signal", payload = new Direction { direction = "left" } });
            var json = Newtonsoft.Json.Linq.JObject.Parse(System.Text.Encoding.UTF8.GetString(frame));
            Assert.AreEqual("left", (string)json["payload"]!["direction"]!);
            Assert.IsNull(json["payload"]!["preset"]);
            Assert.Throws<InvalidDataException>(() => codec.Encode(new MatchCommand { match_id = Guid.NewGuid().ToString("D"), command_id = Guid.NewGuid().ToString("D"),
                action = "varezhka.signal", payload = new Preset { preset = "left" } }));
        }
        [Test]
        public void NearbyTwoThroughSixGuestsHideCardsAndRequireFullOrder()
        {
            for (int guests = 2; guests <= 6; guests++)
            {
                var game = new NearbyCodeGame(guests, 2048 + guests);
                var order = new string[6];
                for (int participant = 0; participant < guests; participant++)
                {
                    foreach (string clue in game.RevealCard().Split('\n'))
                        order[int.Parse(clue.Substring(0, 1)) - 1] = clue.Substring(3);
                    Assert.Throws<InvalidOperationException>(() => game.RevealCard());
                    game.HideAndPass(); Assert.IsFalse(game.CardVisible);
                }
                Assert.IsTrue(game.Ready); Assert.IsFalse(game.Check());
                foreach (string symbol in order) game.Add(symbol);
                Assert.IsTrue(game.Check()); Assert.AreEqual(6, game.Answer.Count);
            }
        }
        [Test]
        public void MeasuredWalkSeamPreservesMissingBaselineAndRejectsForeignCarrier()
        {
            Assert.Throws<InvalidOperationException>(() => R1MeasuredWalkAdapter.PrepareStart(Guid.NewGuid(), 0, "bound-device", "region", CounterAvailability.SensorUnavailable));
            var segment = new LocalStepSegment { segment_id = Guid.NewGuid().ToString("N"), synthetic_carrier = "A", phase = "Gap", gap_reason = "MissingBaseline" };
            ActivityFinish finish = R1MeasuredWalkAdapter.PrepareFinish(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid().ToString("D"), SyntheticCarrier.A, new[] { segment });
            Assert.AreEqual(0, finish.segments[0].measured_steps); Assert.AreEqual("gap", finish.segments[0].phase);
            Assert.AreEqual(-1, finish.segments[0].start_utc_ms);
            Assert.Throws<InvalidDataException>(() => R1MeasuredWalkAdapter.PrepareFinish(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid().ToString("D"), SyntheticCarrier.B, new[] { segment }));
        }
        [Test]
        public void PinnedWholeCatalogueAndTypedWireLoadInUnity()
        {
            R1Catalogue catalogue = R1Catalogue.Load(relative =>
            {
                string path = relative == "README.md" ? "R1ContentRaw/README" : "R1Content/" + relative.Substring(0, relative.Length - 5);
                TextAsset asset = Resources.Load<TextAsset>(path);
                Assert.IsNotNull(asset, path); return asset.bytes;
            });
            Assert.AreEqual(12, catalogue.Stories.Count); Assert.AreEqual(36, catalogue.Puzzles.Count);
            Assert.AreEqual(12, catalogue.Events.Count); Assert.AreEqual(12, catalogue.Decor.Count);
            Assert.IsFalse(catalogue.IsProductionApproved);
            TextAsset contract = Resources.Load<TextAsset>(WireContractPin.ResourceName);
            Assert.IsNotNull(contract);
            var codec = new WireCodec(contract.bytes);
            byte[] move = codec.Encode(new MatchCommand { match_id = Guid.NewGuid().ToString("D"), command_id = Guid.NewGuid().ToString("D"),
                expected_revision = 0, action = "chalk.move", payload = new ChalkMove { row = 1, column = 2 } });
            Assert.Greater(move.Length, 0);
            Debug.Log("R1_NATIVE_CATALOGUE entries=72 fixtureCases=" + catalogue.ValidatedFixtureCases + " contract=" + WireContractPin.Version + " publication=false");
        }
        [Test]
        public void WindowsProofAndProtectedOutboxWorkUnderUnityMono()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../..", "reports/DV-R1-CLIENT", "editor-fixture-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            string publicIdentity;
            using (var signer = new WindowsDeviceProof(Path.Combine(root, "owned-proof"), true))
            {
                publicIdentity = signer.PublicKeySpkiBase64;
                Assert.AreEqual(91, Convert.FromBase64String(publicIdentity).Length);
                Assert.AreEqual(64, Convert.FromBase64String(signer.Sign("synthetic-unity-challenge")).Length);
            }
            using (var reopened = new WindowsDeviceProof(Path.Combine(root, "owned-proof"), false))
                Assert.IsTrue(reopened.PublicKeySpkiBase64 == publicIdentity, "Device identity changed; values are deliberately not printed.");
            var queue = new ProtectedReceiptQueue(Path.Combine(root, "queue"), "unity-synthetic-profile");
            queue.Enqueue("unity-event", WireContractPin.Sha256, new byte[] { 10, 20, 30 });
            Assert.AreEqual(1, new ProtectedReceiptQueue(Path.Combine(root, "queue"), "unity-synthetic-profile").Pending().Count);
            queue.Acknowledge("unity-event", "synthetic-receipt", new byte[] { 40 });
            Assert.AreEqual(0, queue.Pending().Count);
            string legacy = Path.Combine(root, "legacy"); Directory.CreateDirectory(Path.Combine(legacy, "StoriesPuzzles-local-v1/profile-a"));
            string relative = "StoriesPuzzles-local-v1/profile-a/story-progress-STORY-001.json";
            File.WriteAllText(Path.Combine(legacy, relative), "retained-story");
            var migration = new MvpMigration(legacy, Path.Combine(root, "r1-data"));
            string backup = migration.CreateBackup();
            string restored = Path.Combine(root, "restored"); migration.RestoreIntoFreshDirectory(backup, restored);
            Assert.AreEqual("retained-story", File.ReadAllText(Path.Combine(restored, relative)));
            Debug.Log("R1_NATIVE_PROTECTION shape/reopen/outbox PASS; no credential values emitted");
        }
    }
}
