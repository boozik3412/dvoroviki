#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    /// <summary>Actual uGUI/control interactions on synthetic public snapshots, not transport or gameplay re-tests.</summary>
    public sealed class ArenaPlayflow03Tests
    {
        private readonly List<GameObject> roots = new List<GameObject>();
        private GameObject Root(string name, params Type[] types)
        { var value = new GameObject(name, types); roots.Add(value); return value; }
        private Text Label(string name) => Root(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        private Button Button(string name, Transform? parent = null)
        {
            GameObject value = Root(name, typeof(RectTransform), typeof(Image), typeof(Button));
            if (parent != null) value.transform.SetParent(parent, false);
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(value.transform, false);
            return value.GetComponent<Button>();
        }
        private Button[] Board(Transform? parent = null) => Enumerable.Range(0, 25).Select(i => Button("Cell" + i, parent)).ToArray();
        private static void Refresh(object component) =>
            component.GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, null);
        private static MatchSnapshot Chalk() => new MatchSnapshot {
            match_id = "chalk-flow", mode = "chalk", state = "running", revision = 1, self_seat = 0,
            seats = new[] { new Seat { seat = 0, role = "x", connected = true }, new Seat { seat = 1, role = "o", connected = true } },
            chalk = new ChalkView { size = 5, line_length = 4, current_seat = 0,
                board = Enumerable.Repeat("empty", 25).ToArray(), clocks_ms = new long[] { 59000, 60000 } } };
        private static MatchSnapshot Coop(long self = 1) => new MatchSnapshot {
            match_id = "coop-flow", mode = "varezhka", state = "running", revision = 1, self_seat = self, server_time = "frame1",
            seats = new[] { new Seat { seat = 0, role = "executor", connected = true },
                new Seat { seat = 1, role = "observer", connected = true }, new Seat { seat = 2, role = "support", connected = true } },
            varezhka = new VarezhkaView { round_index = 0, step_index = 0, round_remaining_ms = 25000, observer_seat = 1, executor_seat = 0 },
            private_clue = new PrivateClue { direction = "left" } };

        [UnityTest] public IEnumerator SelectedAndPendingCellsStayUnmarkedUntilActualSnapshotConfirmsMove()
        {
            MatchSnapshot state = Chalk(); object connection = new object(), profile = new object();
            ChalkTurnContext current = new ChalkTurnContext(state, connection, profile, "A", 1, true, true, false, true);
            bool busy = false;
            var selection = new ChalkSelection(); var observed = new ChalkBoardObservation();
            var controls = Root("ChalkLive").AddComponent<ChalkLiveControls>();
            Button[] cells = Board(); Button confirm = Button("Confirm");
            controls.Configure(() => current, () => busy, () => true, selection, cells, confirm, Label("Stage"), Label("Clock"), observed);
            cells[7].onClick.AddListener(() => { selection.Select(current, 7); Refresh(controls); });
            cells[7].onClick.Invoke();
            Assert.That(confirm.interactable, Is.True);
            Assert.That(state.chalk!.board[7], Is.EqualTo("empty"));
            busy = true; Refresh(controls); Assert.That(confirm.interactable, Is.False);
            busy = false;
            Assert.That(selection.Consume(current, out _), Is.True);
            current = new ChalkTurnContext(state, connection, profile, "A", 1, true, true, true, true); Refresh(controls);
            Assert.That(observed.PendingCell, Is.EqualTo(7));
            Assert.That(state.chalk.board[7], Is.EqualTo("empty"));
            Assert.That(cells[7].interactable, Is.False);
            state.revision++; state.chalk.board[7] = "x"; state.chalk.current_seat = 1;
            current = new ChalkTurnContext(state, connection, profile, "A", 1, true, true, false, true); Refresh(controls);
            Assert.That(observed.LastConfirmed, Is.EqualTo(7)); Assert.That(observed.PendingCell, Is.EqualTo(-1));
            Assert.That(cells[7].GetComponentInChildren<Text>().text, Is.EqualTo("×"));
            Assert.That(confirm.interactable, Is.False);
            yield return null;
        }

        [UnityTest] public IEnumerator SkippedSnapshotsAndChangedRecipientDoNotInventLastConfirmedCell()
        {
            MatchSnapshot state = Chalk(); object connection = new object(), profile = new object();
            ChalkTurnContext Current(long generation = 1) => new ChalkTurnContext(state, connection, profile, "A", generation, true, true, false, true);
            var seen = new ChalkBoardObservation(); seen.Observe(Current(), -1);
            state.chalk!.board[0] = "x"; state.revision++; seen.Observe(Current(), -1);
            Assert.That(seen.LastConfirmed, Is.EqualTo(0));
            state.chalk.board[1] = "o"; state.chalk.board[2] = "x"; state.revision += 2; seen.Observe(Current(), -1);
            Assert.That(seen.LastConfirmed, Is.EqualTo(-1));
            state.chalk.board[3] = "o"; state.revision++; seen.Observe(Current(), -1);
            Assert.That(seen.LastConfirmed, Is.EqualTo(3));
            seen.Observe(Current(2), -1); Assert.That(seen.LastConfirmed, Is.EqualTo(-1));
            yield return null;
        }

        [UnityTest] public IEnumerator WholeBoardRemainsInsideCompactViewportAfterResize()
        {
            var root = Root("Board", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            var rect = root.GetComponent<RectTransform>();
            var grid = root.GetComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 5;
            Button[] cells = Board(root.transform);
            var presentation = root.AddComponent<ChalkBoardPresentation>();
            rect.sizeDelta = new Vector2(260, 400); presentation.Configure(cells, 1.5f);
            foreach (float width in new[] { 260f, 336f })
            {
                rect.sizeDelta = new Vector2(width, 420); Refresh(presentation);
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
                var parentCorners = new Vector3[4]; rect.GetWorldCorners(parentCorners);
                foreach (Button cell in cells)
                {
                    var corners = new Vector3[4]; ((RectTransform)cell.transform).GetWorldCorners(corners);
                    Assert.That(corners[0].x, Is.GreaterThanOrEqualTo(parentCorners[0].x - .1f));
                    Assert.That(corners[2].x, Is.LessThanOrEqualTo(parentCorners[2].x + .1f));
                    Assert.That(((RectTransform)cell.transform).rect.width, Is.GreaterThanOrEqualTo(44));
                }
            }
            yield return null;
        }

        [UnityTest] public IEnumerator ReplayNextAndBackRenderRecordedMarksWithoutEnablingBoardInput()
        {
            var payload = new MatchReplay { match_id = "chalk-flow", state = "settled", rules_version = WireContractPin.ChalkRules,
                moves = new[] { new MatchReplayMovesItem { seat = 0, row = 0, column = 0 },
                    new MatchReplayMovesItem { seat = 1, row = 1, column = 1 } } };
            var replay = R1ChalkReplay.Read(payload, "chalk-flow");
            var controls = Root("Replay").AddComponent<ChalkReplayControls>();
            Button[] cells = Board();
            controls.Configure(replay, 0, cells, Button("Play"), Button("Previous"), Button("Next"), Label("Frame"), Label("Move"));
            controls.Next(); controls.Next();
            Assert.That(cells[0].GetComponentInChildren<Text>().text, Is.EqualTo("×"));
            Assert.That(cells[6].GetComponentInChildren<Text>().text, Is.EqualTo("○"));
            controls.Previous(); Refresh(controls);
            Assert.That(cells[6].GetComponentInChildren<Text>().text, Is.EqualTo("·"));
            Assert.That(cells.All(cell => !cell.interactable), Is.True);
            yield return null;
        }

        [UnityTest] public IEnumerator PrivateClueClearsOnPauseAndStaleStepWhileControlsStayDisabled()
        {
            MatchSnapshot state = Coop(); object connection = new object(), profile = new object();
            VarezhkaContext current = new VarezhkaContext(state, connection, profile, "A", 1, true, true, false, true);
            var stamp = new VarezhkaViewStamp(current); var gate = new VarezhkaPrivateViewGate(stamp);
            var controls = Root("Coop").AddComponent<VarezhkaLiveControls>();
            Text clue = Label("PrivateClue"); Button signal = Button("Signal");
            controls.Configure(() => current, () => false, stamp, gate,
                new[] { new VarezhkaControlBinding(signal, VarezhkaAction.Signal, "left") },
                Label("Status"), Label("Role"), Label("Step"), Label("Progress"), Label("Clock"), Label("Message"), clue);
            Assert.That(clue.gameObject.activeSelf, Is.True); Assert.That(signal.interactable, Is.True);
            typeof(VarezhkaLiveControls).GetMethod("OnApplicationPause", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(controls, new object[] { true });
            Assert.That(clue.text, Is.Empty); Assert.That(clue.gameObject.activeSelf, Is.False);
            Assert.That(signal.interactable, Is.False);
            typeof(VarezhkaLiveControls).GetMethod("OnApplicationPause", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(controls, new object[] { false });
            Assert.That(clue.text, Is.Empty);
            state.varezhka!.step_index = 1; state.revision++; state.server_time = "frame2"; Refresh(controls);
            Assert.That(clue.text, Is.Empty); Assert.That(signal.interactable, Is.False);
            controls.gameObject.SetActive(false); Assert.That(clue.text, Is.Empty);
            yield return null;
        }

        [UnityTest] public IEnumerator OnlyCurrentRoleActionsAreVisibleAndExecutorCanChooseBeforeMessage()
        {
            foreach (long seat in new long[] { 0, 1, 2 })
            {
                MatchSnapshot state = Coop(seat);
                var context = new VarezhkaContext(state, new object(), new object(), "A", 1, true, true, false, true);
                var stamp = new VarezhkaViewStamp(context); var gate = new VarezhkaPrivateViewGate(stamp);
                var controls = Root("Coop" + seat).AddComponent<VarezhkaLiveControls>();
                Button signal = Button("Signal"), choice = Button("Choice"), support = Button("Support");
                controls.Configure(() => context, () => false, stamp, gate, new[] {
                    new VarezhkaControlBinding(signal, VarezhkaAction.Signal, "left"),
                    new VarezhkaControlBinding(choice, VarezhkaAction.Choose, "left"),
                    new VarezhkaControlBinding(support, VarezhkaAction.Support, "thanks") },
                    Label("Status"), Label("Role"), Label("Step"), Label("Progress"), Label("Clock"), Label("Message"), Label("Clue"));
                Assert.That(signal.gameObject.activeSelf, Is.EqualTo(seat == 1));
                Assert.That(choice.gameObject.activeSelf, Is.EqualTo(seat == 0));
                Assert.That(support.gameObject.activeSelf, Is.EqualTo(seat == 2));
                Assert.That(state.varezhka!.last_message, Is.Null);
                Assert.That(choice.interactable, Is.EqualTo(seat == 0));
            }
            yield return null;
        }
        [UnityTearDown] public IEnumerator Cleanup()
        {
            foreach (GameObject root in roots) if (root != null) UnityEngine.Object.Destroy(root);
            roots.Clear(); yield return null;
        }
    }
}
