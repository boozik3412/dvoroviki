#nullable enable
using System;
using System.IO;
using System.Text;
using Dvoroviki.ExpeditionEvents.Client.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.ExpeditionEvents.Client.Tests.Editor
{
    public sealed class ExpeditionEventContractTests
    {
        [OneTimeSetUp]
        public void CreateOneOwnedTechnicalSceneDuringFirstEditorFixture()
        {
            string path = Path.Combine(Application.dataPath, "Dvoroviki", "ExpeditionEvents",
                "Scenes", "ExpeditionEventDemo.unity");
            Assert.IsFalse(File.Exists(path), "The new technical scene must be fresh.");
            ExpeditionEventSceneBuilder.CreateOnce();
            Assert.IsTrue(File.Exists(path));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(ExpeditionEventSceneBuilder.ScenePath));
        }

        [Test]
        public void FourBytePinnedPayloadsKeepExactSourcesAndText()
        {
            string[] names = { "event500", "event1500", "event3000", "event5000" };
            string[] ids = { "EVENT-001", "DV-CONTENT002-E1500",
                "DV-CONTENT002-E3000", "DV-CONTENT002-E5000" };
            long[] thresholds = { 500, 1500, 3000, 5000 };
            ExpeditionEventCard[] cards = ExpeditionEventCatalog.LoadPinned();
            Assert.AreEqual(4, cards.Length);
            for (int i = 0; i < cards.Length; i++)
            {
                TextAsset resource = Resources.Load<TextAsset>(ExpeditionEventCatalog.ResourcePrefix + names[i]);
                Assert.IsNotNull(resource);
                string source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
                    "content", "p1", "expedition-events-source-v001", names[i] + ".json"));
                CollectionAssert.AreEqual(File.ReadAllBytes(source), resource.bytes);
                ExpeditionEventCard parsed = ExpeditionEventCatalog.ReadPinned(names[i], resource.bytes);
                Assert.AreEqual(ids[i], parsed.SourceId);
                Assert.AreEqual(thresholds[i], parsed.Threshold);
                Assert.AreEqual(i + 1, parsed.NodeOrder);
                Assert.AreEqual(3, parsed.Panels.Length); Assert.AreEqual(2, parsed.Replies.Length);
                Assert.That(parsed.Title, Is.Not.Empty);
                Assert.AreEqual(0, parsed.AdditionalXp); Assert.AreEqual(0, parsed.AdditionalSparks);
            }
        }

        [Test]
        public void UnknownCorruptAndUnversionedPayloadsRefuseSuccess()
        {
            byte[] source = Resources.Load<TextAsset>(ExpeditionEventCatalog.ResourcePrefix + "event500").bytes;
            Assert.Throws<InvalidDataException>(() => ExpeditionEventCatalog.ReadPinned("unknown", source));
            byte[] corrupt = (byte[])source.Clone(); corrupt[corrupt.Length / 2] ^= 1;
            Assert.Throws<InvalidDataException>(() => ExpeditionEventCatalog.ReadPinned("event500", corrupt));
            string json = Encoding.UTF8.GetString(source);
            byte[] version2 = Encoding.UTF8.GetBytes(json.Replace("\"schema_version\": 1",
                "\"schema_version\": 2"));
            Assert.Throws<InvalidDataException>(() => ExpeditionEventCatalog.ReadPinned("event500", version2));
            Assert.Throws<InvalidDataException>(() => ExpeditionEventCatalog.ReadPinned("event500", Array.Empty<byte>()));
            CollectionAssert.AreEqual(source,
                Resources.Load<TextAsset>(ExpeditionEventCatalog.ResourcePrefix + "event500").bytes);
        }

        [Test]
        public void WeightedAccumulatedThresholdBoundariesNeverUseRawSteps()
        {
            ExpeditionEventCard[] cards = ExpeditionEventCatalog.LoadPinned();
            var reader = new ExpeditionEventTechnicalSession(cards);
            Assert.AreEqual("accumulated_weighted_expedition_progress", ExpeditionEventCatalog.ThresholdUnit);
            for (int i = 0; i < cards.Length; i++)
            {
                reader.SetSnapshot(TechnicalEventSlot.A, cards[i].Threshold - 1, true);
                Assert.IsFalse(reader.CanOpen(i));
                reader.SetSnapshot(TechnicalEventSlot.A, cards[i].Threshold, true);
                Assert.IsTrue(reader.CanOpen(i));
                for (int previous = 0; previous < i; previous++) Assert.IsTrue(reader.CanOpen(previous));
                if (i < cards.Length - 1) Assert.IsFalse(reader.CanOpen(i + 1));
            }
            Assert.AreEqual(5000, reader.WeightedProgress);
            Assert.AreEqual(0, reader.XpGranted); Assert.AreEqual(0, reader.SparksGranted);
        }

        [Test]
        public void UnconfirmedAndSyntheticProfilesCannotCrossUnlock()
        {
            var reader = new ExpeditionEventTechnicalSession(ExpeditionEventCatalog.LoadPinned());
            reader.SetSnapshot(TechnicalEventSlot.A, 5000, false); // Includes unknown/pending_review zero.
            reader.SetSnapshot(TechnicalEventSlot.B, 0, true);
            for (int i = 0; i < 4; i++) Assert.IsFalse(reader.CanOpen(i));
            Assert.Throws<InvalidOperationException>(() => reader.Open(0));
            reader.SetSnapshot(TechnicalEventSlot.A, 500, true);
            Assert.IsTrue(reader.CanOpen(0)); Assert.IsFalse(reader.CanOpen(1));
            reader.Open(0); reader.Next();
            reader.SelectSlot(TechnicalEventSlot.B);
            Assert.AreEqual(TechnicalEventPage.Catalogue, reader.Page);
            Assert.IsFalse(reader.CanOpen(0));
            reader.SelectSlot(TechnicalEventSlot.A);
            Assert.AreEqual(TechnicalEventPage.Panel2, reader.Page);
            reader.SetSnapshot(TechnicalEventSlot.A, 5000, false);
            Assert.AreEqual(TechnicalEventPage.Catalogue, reader.Page);
            Assert.IsFalse(reader.CanOpen(0));
        }

        [Test]
        public void EquivalentRepliesPreserveFullE5000FragmentAndBothFindCategories()
        {
            ExpeditionEventCard card = ExpeditionEventCatalog.LoadPinned()[3];
            Assert.AreEqual(2, card.Categories.Length);
            Assert.That(card.Fragment, Does.StartWith("«Первый след оказался"));
            Assert.That(card.Fragment, Does.EndWith("Меловых кварталов»."));
            Assert.That(card.Fragment.Length, Is.GreaterThan(200));
            for (int reply = 0; reply < 2; reply++)
            {
                var reader = new ExpeditionEventTechnicalSession(ExpeditionEventCatalog.LoadPinned());
                reader.SetSnapshot(TechnicalEventSlot.A, 5000, true);
                reader.Open(3); reader.Next(); reader.Next(); reader.Next();
                Assert.AreEqual(TechnicalEventPage.Choices, reader.Page);
                reader.Choose(reply);
                Assert.AreEqual(TechnicalEventPage.Result, reader.Page);
                Assert.AreEqual(reply, reader.ReplyIndex);
                Assert.AreEqual(card.Outcome, reader.CurrentCard!.Outcome);
                Assert.AreEqual(card.Fragment, reader.CurrentCard.Fragment);
                CollectionAssert.AreEqual(card.Categories, reader.CurrentCard.Categories);
                Assert.AreEqual(0, reader.XpGranted); Assert.AreEqual(0, reader.FindGrants);
            }
        }

        [Test]
        public void RepeatAndReopenAreOnlyLocalReadingWithoutAwards()
        {
            ExpeditionEventCard[] cards = ExpeditionEventCatalog.LoadPinned();
            var reader = new ExpeditionEventTechnicalSession(cards);
            reader.SetSnapshot(TechnicalEventSlot.A, 500, true);
            reader.Open(0); reader.Next(); reader.Next(); reader.Next(); reader.Choose(0);
            Assert.IsTrue(reader.WasSeen(TechnicalEventSlot.A, 0));
            reader.BackToCatalogue(); reader.Open(0);
            Assert.AreEqual(TechnicalEventPage.Panel1, reader.Page);
            Assert.IsTrue(reader.WasSeen(TechnicalEventSlot.A, 0));
            Assert.AreEqual(0, reader.FindGrants);
            var reopened = new ExpeditionEventTechnicalSession(cards);
            reopened.SetSnapshot(TechnicalEventSlot.A, 500, true); // Explicit snapshot; no saved unlock.
            Assert.AreEqual(TechnicalEventPage.Catalogue, reopened.Page);
            Assert.IsFalse(reopened.WasSeen(TechnicalEventSlot.A, 0));
            Assert.IsFalse(reopened.WasSeen(TechnicalEventSlot.B, 0));
            Assert.AreEqual(0, reopened.FindGrants);
            Assert.AreEqual(0, reopened.XpGranted); Assert.AreEqual(0, reopened.SparksGranted);
        }
    }
}
