#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    /// <summary>Actual presentation interactions only; does not create a server/session or replace protected commands.</summary>
    public sealed class CompetitionPlayflow05Tests
    {
        private GameObject? root;
        private R1Panel Panel()
        {
            root = new GameObject("CompetitionUI");
            R1Panel panel = root.AddComponent<R1Panel>();
            typeof(R1Panel).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, null);
            return panel;
        }
        private static MethodInfo Method(string name) =>
            typeof(R1Panel).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

        [UnityTest] public IEnumerator FindAndCodeJoinRemainSeparateExplicitActionsWhileInputIsEdited()
        {
            R1Panel panel = Panel(); int find = 0, join = 0; string entered = "";
            Method("Competition05EntryCards").Invoke(panel, new object[] {
                "Меловая дуэль · 2 участника", "", new Action<string>(value => entered = value),
                new Action(() => find++), new Action(() => join++) });
            InputField code = root!.GetComponentsInChildren<InputField>(false).Single(field => field.name == "RoomCode");
            code.text = "ROOM-7";
            Assert.That(entered, Is.EqualTo("ROOM-7")); Assert.That(find + join, Is.Zero);
            root.GetComponentsInChildren<Button>(false).Single(button => button.name == "CreateLobbyRoom").onClick.Invoke();
            Assert.That(find, Is.EqualTo(1)); Assert.That(join, Is.Zero);
            root.GetComponentsInChildren<Button>(false).Single(button => button.name == "JoinLobbyRoom").onClick.Invoke();
            Assert.That(find, Is.EqualTo(1)); Assert.That(join, Is.EqualTo(1));
            Assert.That(code.text, Is.EqualTo("ROOM-7"));
            yield return null;
        }

        [UnityTest] public IEnumerator SuppressedPublicationCreatesNoRowObjectsEvenIfPayloadContainsRows()
        {
            R1Panel panel = Panel();
            var board = new Leaderboard { state = "small_sample", scope = "yard", season_id = "test-season",
                rows = new[] { new LeaderboardRow { alias = "not-to-display", rank = 1, score_rounded = 999 } } };
            foreach (string state in new[] { "small_sample", "policy_pending", "unpublished" })
            {
                board.state = state;
                var rows = (IEnumerable<(LeaderboardRow Row, RectTransform Card)>)Method("Competition05PublishedRows").Invoke(panel, new object[] { board })!;
                Assert.That(rows.ToArray(), Is.Empty);
                Assert.That(root!.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("PublishedRankingRow-", StringComparison.Ordinal)), Is.False);
            }
            yield return null;
        }

        [UnityTest] public IEnumerator PublishedAliasesAreLiteralAndServerRanksTiesOrderAreNotRecalculated()
        {
            R1Panel panel = Panel();
            string alias = "<size=90>literal alias</size>";
            var board = new Leaderboard { state = "published", scope = "yard", season_id = "test-season",
                rows = new[] { new LeaderboardRow { alias = alias, rank = 3, score_rounded = 40 },
                    new LeaderboardRow { alias = "another", rank = 3, score_rounded = 40 } } };
            var result = (IEnumerable<(LeaderboardRow Row, RectTransform Card)>)Method("Competition05PublishedRows").Invoke(panel, new object[] { board })!;
            var rows = result.ToArray();
            Assert.That(rows.Length, Is.EqualTo(2)); Assert.That(rows[0].Row, Is.SameAs(board.rows[0]));
            Assert.That(rows[1].Row, Is.SameAs(board.rows[1]));
            foreach (var row in rows)
                Assert.That(row.Card.GetComponentsInChildren<Text>().Single(text => text.name == "Rank").text, Is.EqualTo("3"));
            Text shownAlias = rows[0].Card.GetComponentsInChildren<Text>().Single(text => text.name == "Alias");
            Assert.That(shownAlias.supportRichText, Is.False); Assert.That(shownAlias.text, Is.EqualTo(alias));
            yield return null;
        }
        [UnityTearDown] public IEnumerator Cleanup()
        { if (root != null) UnityEngine.Object.Destroy(root); root = null; yield return null; }
    }
}
