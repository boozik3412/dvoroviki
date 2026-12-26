#nullable enable
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ExpeditionEvents.Client.Tests.Editor
{
    public sealed class ExpeditionEventCardImmutabilityTests
    {
        [Test]
        public void CallerArrayMutationCannotChangePinnedCardsSessionOrResources()
        {
            string[] names = { "event500", "event1500", "event3000", "event5000" };
            ExpeditionEventCard[] loaded = ExpeditionEventCatalog.LoadPinned();
            Assert.AreEqual(4, loaded.Length);
            var originalPanels = new string[4][];
            var originalReplies = new string[4][];
            var originalCategories = new string[4][];
            var originalLabels = new string[4][];
            var originalBytes = new byte[4][];
            for (int i = 0; i < loaded.Length; i++)
            {
                originalPanels[i] = (string[])loaded[i].Panels.Clone();
                originalReplies[i] = (string[])loaded[i].Replies.Clone();
                originalCategories[i] = (string[])loaded[i].Categories.Clone();
                originalLabels[i] = (string[])loaded[i].WorkingLabels.Clone();
                TextAsset resource = Resources.Load<TextAsset>(
                    ExpeditionEventCatalog.ResourcePrefix + names[i]);
                Assert.IsNotNull(resource);
                originalBytes[i] = (byte[])resource.bytes.Clone();

                loaded[i].Panels[0] = "FORGED PANEL";
                loaded[i].Replies[0] = "FORGED REPLY";
                loaded[i].Categories[0] = "FORGED CATEGORY";
                loaded[i].WorkingLabels[0] = "FORGED LABEL";
                CollectionAssert.AreEqual(originalPanels[i], loaded[i].Panels);
                CollectionAssert.AreEqual(originalReplies[i], loaded[i].Replies);
                CollectionAssert.AreEqual(originalCategories[i], loaded[i].Categories);
                CollectionAssert.AreEqual(originalLabels[i], loaded[i].WorkingLabels);
            }

            var session = new ExpeditionEventTechnicalSession(loaded);
            ExpeditionEventCard[] externalCards = session.Cards;
            externalCards[0] = loaded[3]; // Replacing the outer array cannot replace session card 0.
            Assert.AreEqual("EVENT-001", session.Cards[0].SourceId);
            externalCards[3].Panels[1] = "FORGED SESSION PANEL";
            externalCards[3].Replies[1] = "FORGED SESSION REPLY";
            externalCards[3].Categories[1] = "FORGED SESSION CATEGORY";
            externalCards[3].WorkingLabels[1] = "FORGED SESSION LABEL";
            session.SetSnapshot(TechnicalEventSlot.A, 5000, true);
            session.Open(3);
            ExpeditionEventCard current = session.CurrentCard!;
            current.Panels[2] = "FORGED CURRENT PANEL";
            current.Replies[0] = "FORGED CURRENT REPLY";
            current.Categories[0] = "FORGED CURRENT CATEGORY";
            current.WorkingLabels[0] = "FORGED CURRENT LABEL";
            CollectionAssert.AreEqual(originalPanels[3], session.CurrentCard!.Panels);
            CollectionAssert.AreEqual(originalReplies[3], session.CurrentCard.Replies);
            CollectionAssert.AreEqual(originalCategories[3], session.CurrentCard.Categories);
            CollectionAssert.AreEqual(originalLabels[3], session.CurrentCard.WorkingLabels);
            Assert.That(session.CurrentCard.Fragment, Does.StartWith("«Первый след оказался"));
            Assert.That(session.CurrentCard.Fragment, Does.EndWith("Меловых кварталов»."));
            Assert.AreEqual(2, session.CurrentCard.Categories.Length);
            Assert.AreEqual("Фрагмент истории", session.CurrentCard.Categories[0]);
            Assert.AreEqual("региональный сувенир", session.CurrentCard.Categories[1]);

            // The nonpublic constructor itself must not retain the caller's array aliases.
            ConstructorInfo[] constructors = typeof(ExpeditionEventCard).GetConstructors(
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual(1, constructors.Length);
            string[] incomingPanels = { "panel one", "panel two", "panel three" };
            string[] incomingReplies = { "reply one", "reply two" };
            string[] incomingCategories = { "category one", "category two" };
            string[] incomingLabels = { "label one", "label two" };
            var constructed = (ExpeditionEventCard)constructors[0].Invoke(new object[] {
                "LOCAL", "Title", "Prerequisite", 1, 500L, incomingPanels,
                incomingReplies, "Outcome", incomingCategories, incomingLabels, "Fragment" });
            incomingPanels[0] = "FORGED INPUT PANEL";
            incomingReplies[0] = "FORGED INPUT REPLY";
            incomingCategories[0] = "FORGED INPUT CATEGORY";
            incomingLabels[0] = "FORGED INPUT LABEL";
            Assert.AreEqual("panel one", constructed.Panels[0]);
            Assert.AreEqual("reply one", constructed.Replies[0]);
            Assert.AreEqual("category one", constructed.Categories[0]);
            Assert.AreEqual("label one", constructed.WorkingLabels[0]);

            ExpeditionEventCard[] reread = ExpeditionEventCatalog.LoadPinned();
            for (int i = 0; i < reread.Length; i++)
            {
                CollectionAssert.AreEqual(originalPanels[i], reread[i].Panels);
                CollectionAssert.AreEqual(originalReplies[i], reread[i].Replies);
                CollectionAssert.AreEqual(originalCategories[i], reread[i].Categories);
                CollectionAssert.AreEqual(originalLabels[i], reread[i].WorkingLabels);
                CollectionAssert.AreEqual(originalBytes[i], Resources.Load<TextAsset>(
                    ExpeditionEventCatalog.ResourcePrefix + names[i]).bytes);
            }
        }
    }
}
