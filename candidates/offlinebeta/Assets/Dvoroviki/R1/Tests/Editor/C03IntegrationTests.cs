#nullable enable
using System;
using System.IO;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
namespace Dvoroviki.R1.Tests
{
    public sealed class C03IntegrationTests
    {
        private static WireCodec Codec() => new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
        [Test] public void ActualE01WireResourceAndApprovedProgramAreConcrete()
        {
            WireCodec codec = Codec(); var blueprint = R1AutomaticsProgram.Default();
            var submission = R1AutomaticsProgram.Submit(blueprint);
            Assert.AreEqual("r1-wire-1.3.0", WireContractPin.Version); Assert.AreEqual(10, R1AutomaticsProgram.Budget(blueprint));
            byte[] bytes = codec.Encode(new MatchCommand { match_id = Guid.NewGuid().ToString("D"), command_id = Guid.NewGuid().ToString("D"), action = "automatics.submit", payload = submission });
            codec.ValidatePendingRequest<MatchCommand>(bytes); Assert.AreEqual(64, submission.blueprint_sha256.Length);
        }
        [Test] public void FullFrozenCatalogueRemainsAvailable()
        {
            R1Catalogue catalogue = R1Catalogue.Load(relative => Resources.Load<TextAsset>(relative == "README.md" ? "R1ContentRaw/README" : "R1Content/" + relative.Substring(0, relative.Length - 5)).bytes);
            Assert.AreEqual(12, catalogue.Stories.Count); Assert.AreEqual(36, catalogue.Puzzles.Count); Assert.AreEqual(12, catalogue.Events.Count); Assert.AreEqual(12, catalogue.Decor.Count);
            Assert.IsFalse(catalogue.IsProductionApproved);
        }
        [TestCase("home")][TestCase("yard")][TestCase("school")][TestCase("district")][TestCase("city")][TestCase("country")]
        public void FourDistinctCategoriesExistForEachScope(string scope)
        {
            WireCodec codec = Codec(); foreach (string category in new[] { "chalk", "automatics", "varezhka", "adventure" })
                Assert.AreEqual("profile_session", codec.ValidateRoute("GET", "/v1/leaderboards?scope=" + scope + "&community_id=10000000-0000-0000-0000-000000000001&category=" + category, null, "Leaderboard"));
        }
        [Test] public void OverBudgetDoesNotBecomeAnAcceptedProgram()
        { var blueprint = R1AutomaticsProgram.Default(); blueprint.modules = new[] { "move", "impulse", "repair", "dash" }; Assert.Throws<InvalidDataException>(() => R1AutomaticsProgram.Submit(blueprint)); }
        [Test] public void ValidatedSubmissionDoesNotFollowMutableEditorDraft()
        { var blueprint = R1AutomaticsProgram.Default(); var request = R1AutomaticsProgram.Submit(blueprint); blueprint.cards[0].action = "shield"; Assert.AreEqual("impulse", request.blueprint.cards[0].action); }
    }
}
