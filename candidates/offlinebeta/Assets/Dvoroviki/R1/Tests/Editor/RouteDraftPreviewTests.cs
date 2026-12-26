#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    public sealed class RouteDraftPreviewTests
    {
        private static R1Puzzle Puzzle()
        {
#if UNITY_EDITOR
            byte[] bytes = UnityEngine.Resources.Load<UnityEngine.TextAsset>("R1Content/puzzles/PUZ-007").bytes;
#else
            byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "route-feedback-fixtures", "PUZ-007.json"));
#endif
            return R1Puzzle.Parse(bytes, "12fec33d658b8f1091f632a08bff7bedbd177b77372e1f588e43d083fc2b939c");
        }
        private static string[] Commands(string value) => value.Select(c => c.ToString()).ToArray();
        private static RouteDraftPreview Preview(string value) => Puzzle().Route!.Preview(Commands(value));
        private static PuzzleAnswer Evaluate(string value) => Puzzle().Evaluate(new JObject { ["commands"] = new JArray(Commands(value)) }.ToString(Formatting.None));
        private static string Snapshot(RouteDraftPreview value) => string.Join(";", value.Path.Select(p => p.X + "," + p.Y)) + "|" + value.FailureStep + "|" + value.StatusText;

        [Test] public void EmptyDraftShowsStartButCannotSubmitEmptyAnswer()
        {
            var p = Preview("");
            Assert.That(p.Current, Is.EqualTo(new GridPoint(0, 1)));
            Assert.That(p.Path.Count, Is.EqualTo(1));
            Assert.That(p.CellCaption(p.Current), Is.EqualTo("СТ\n●"));
            Assert.That(p.StatusText, Does.Contain("Черновик"));
            Assert.That(Evaluate("").Kind, Is.EqualTo(AnswerKind.Invalid));
        }
        [Test] public void AuthorRouteMarksPathAndCurrentGoalWithoutGrantingReward()
        {
            var p = Preview("DDRRUR");
            Assert.That(p.Path, Is.EqualTo(new[] { new GridPoint(0,1), new GridPoint(0,2), new GridPoint(0,3), new GridPoint(1,3), new GridPoint(2,3), new GridPoint(2,2), new GridPoint(3,2) }));
            Assert.That(p.CellCaption(new GridPoint(0,1)), Is.EqualTo("СТ\n·"));
            Assert.That(p.CellCaption(new GridPoint(1,3)), Is.EqualTo("□\n·"));
            Assert.That(p.CellCaption(p.Current), Is.EqualTo("Ц\n●"));
            Assert.That(p.StatusText, Does.Contain("Проверить решение"));
            Assert.That(Evaluate("DDRRUR").Kind, Is.EqualTo(AnswerKind.Solved));
        }
        [Test] public void FirstWallStopsAtLastValidCellAndRetainsAllCommands()
        {
            var commands = new List<string>(Commands("DRU")); var p = Puzzle().Route!.Preview(commands);
            Assert.That(p.FailureStep, Is.EqualTo(2)); Assert.That(p.Failure, Is.EqualTo(RouteStepFailure.Wall));
            Assert.That(p.Current, Is.EqualTo(new GridPoint(0,2))); Assert.That(p.Path.Count, Is.EqualTo(2));
            Assert.That(p.CellCaption(new GridPoint(1,2)), Is.EqualTo("■\n!"));
            Assert.That(commands, Is.EqualTo(Commands("DRU"))); Assert.That(p.Commands, Is.EqualTo(commands));
            Assert.That(p.FailureMessage, Is.EqualTo(Evaluate("DRU").Message));
        }
        [Test] public void FirstOutsideStepKeepsPositionAndIdentifiesEdge()
        {
            var p = Preview("ULL");
            Assert.That(p.FailureStep, Is.EqualTo(2)); Assert.That(p.Failure, Is.EqualTo(RouteStepFailure.Outside));
            Assert.That(p.Current, Is.EqualTo(new GridPoint(0,0)));
            Assert.That(p.AttemptedCell, Is.EqualTo(new GridPoint(-1,0)));
            Assert.That(p.StatusText, Does.Contain("дальше край поля"));
            Assert.That(p.FailureMessage, Is.EqualTo(Evaluate("ULL").Message));
        }
        [Test] public void UndoInvalidLastStepRestoresValidDraft()
        {
            var route = new List<string>(Commands("DR")); var map = Puzzle().Route!;
            Assert.That(map.Preview(route).FailureStep, Is.EqualTo(2));
            route.RemoveAt(route.Count - 1); var p = map.Preview(route);
            Assert.That(p.FailureStep, Is.Zero); Assert.That(p.Current, Is.EqualTo(new GridPoint(0,2)));
            Assert.That(p.CellCaption(new GridPoint(1,2)), Is.EqualTo("■\n "));
        }
        [Test] public void UndoAfterFailureDoesNotHideEarlierInvalidStep()
        {
            var route = new List<string>(Commands("DRUU")); var map = Puzzle().Route!;
            route.RemoveAt(route.Count - 1);
            Assert.That(map.Preview(route).FailureStep, Is.EqualTo(2));
            route.RemoveAt(route.Count - 1);
            Assert.That(map.Preview(route).FailureStep, Is.EqualTo(2));
            route.RemoveAt(route.Count - 1);
            Assert.That(map.Preview(route).FailureStep, Is.Zero);
        }
        [Test] public void SerializedDraftReopenProducesSamePathAndError()
        {
            foreach (string input in new[] { "", "DDRRUR", "DRU", "ULL", "DUD" })
            {
                string saved = new JObject { ["commands"] = new JArray(Commands(input)) }.ToString(Formatting.None);
                string[] restored = JObject.Parse(saved)["commands"]!.Values<string>().Select(x => x!).ToArray();
                Assert.That(Snapshot(Puzzle().Route!.Preview(restored)), Is.EqualTo(Snapshot(Preview(input))));
            }
        }
        [Test] public void RevisitedCellsRetainOrderedStepsAndCurrentMarker()
        {
            var p = Preview("DUD");
            Assert.That(p.Path.Count, Is.EqualTo(4)); Assert.That(p.Path[0], Is.EqualTo(p.Path[2]));
            Assert.That(p.Path[1], Is.EqualTo(p.Path[3]));
            Assert.That(p.CellCaption(new GridPoint(0,1)), Is.EqualTo("СТ\n·"));
            Assert.That(p.CellCaption(new GridPoint(0,2)), Is.EqualTo("□\n●"));
        }
        [Test] public void GoalThenExtraValidStepIsNotSolved()
        {
            var p = Preview("DDRRURU");
            Assert.That(p.FailureStep, Is.Zero); Assert.That(p.Current, Is.EqualTo(new GridPoint(3,1)));
            Assert.That(p.CellCaption(new GridPoint(3,2)), Is.EqualTo("Ц\n·"));
            Assert.That(p.StatusText, Does.Not.Contain("заканчивается у цели"));
            Assert.That(Evaluate("DDRRURU").Kind, Is.EqualTo(AnswerKind.Unsolved));
        }
        [Test] public void GoalThenDetourReturningToGoalRemainsAllowed()
        {
            var p = Preview("DDRRURUD");
            Assert.That(p.Path.Count, Is.EqualTo(9)); Assert.That(p.Current, Is.EqualTo(new GridPoint(3,2)));
            Assert.That(Evaluate("DDRRURUD").Kind, Is.EqualTo(AnswerKind.Solved));
        }
        [Test] public void GoalThenOutsideStepReportsFailureInsteadOfSuccess()
        {
            var p = Preview("DDRRURR");
            Assert.That(p.Current, Is.EqualTo(new GridPoint(3,2))); Assert.That(p.FailureStep, Is.EqualTo(7));
            Assert.That(p.StatusText, Does.Contain("край поля")); Assert.That(p.StatusText, Does.Not.Contain("заканчивается у цели"));
            Assert.That(Evaluate("DDRRURR").Kind, Is.EqualTo(AnswerKind.Unsolved));
        }
        [Test] public void IndependentDraftProjectionsDoNotShareState()
        {
            var a = new List<string>(Commands("DD")); var b = new List<string>(Commands("U")); var map = Puzzle().Route!;
            var firstA = map.Preview(a); var firstB = map.Preview(b); a.Add("R");
            Assert.That(Snapshot(map.Preview(b)), Is.EqualTo(Snapshot(firstB)));
            Assert.That(firstA.Current, Is.EqualTo(new GridPoint(0,3))); Assert.That(firstA.Commands.Count, Is.EqualTo(2));
            Assert.That(map.Preview(a).Current, Is.EqualTo(new GridPoint(1,3)));
        }
        [Test] public void InvalidDirectionAndOverlongInputStillReject()
        {
            Assert.Throws<InvalidDataException>(() => Preview("Q"));
            Assert.Throws<InvalidDataException>(() => Preview("DUDUDUDUDUDUD"));
            Assert.That(Evaluate("Q").Kind, Is.EqualTo(AnswerKind.Invalid));
            Assert.That(Evaluate("DUDUDUDUDUDUD").Kind, Is.EqualTo(AnswerKind.Invalid));
            Assert.That(Preview("DUDUDUDUDUDU").Path.Count, Is.EqualTo(13));
        }
        [Test] public void ExistingVerdictMessagesRemainExact()
        {
            Assert.That(Evaluate("R").Message, Is.EqualTo("Шаг 1: здесь стена. Выбери другой путь."));
            Assert.That(Evaluate("L").Message, Is.EqualTo("Шаг 1: дальше край поля. Исправь маршрут."));
            Assert.That(Evaluate("D").Message, Is.EqualTo("Маршрут закончился раньше цели. Можно попробовать снова."));
            Assert.That(Evaluate("DDRRUR").Message, Is.EqualTo("Цель достигнута!"));
        }
        [Test] public void PublishedPreviewCannotBeMutatedThroughCollections()
        {
            var p = Preview("DD");
            Assert.Throws<NotSupportedException>(() => ((IList<GridPoint>)p.Path)[0] = new GridPoint(3,3));
            Assert.Throws<NotSupportedException>(() => ((IList<string>)p.Commands)[0] = "L");
            Assert.That(p.Current, Is.EqualTo(new GridPoint(0,3)));
        }
        [Test] public void UntouchedGoalAndWallRemainDistinguishable()
        {
            var p = Preview("D");
            Assert.That(p.CellCaption(new GridPoint(3,2)), Is.EqualTo("Ц\n "));
            Assert.That(p.CellCaption(new GridPoint(1,1)), Is.EqualTo("■\n "));
            Assert.That(p.CellCaption(new GridPoint(3,3)), Is.EqualTo("□\n "));
            Assert.Throws<ArgumentOutOfRangeException>(() => p.CellCaption(new GridPoint(-1,0)));
        }
    }
}
