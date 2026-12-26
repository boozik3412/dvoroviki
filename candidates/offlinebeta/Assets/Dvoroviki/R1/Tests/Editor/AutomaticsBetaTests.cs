#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
namespace Dvoroviki.R1.Tests
{
    public sealed class AutomaticsBetaTests
    {
        private static MatchSnapshot Match(string state = "waiting") => new MatchSnapshot
        { match_id = "match-A", mode = "automatics", state = state, self_seat = 0, seats = new[] { new Seat { seat = 0 }, new Seat { seat = 1 } } };
        private static RobotTick Robot(long x) => new RobotTick
        { hp_before = 12, hp_after = 10, refilled_energy = 4, energy_after = 2, x = x, y = 2, selected_card = 0, action = "impulse", reason = "selected", incoming_damage = 2 };
        private static MatchReplay Replay() => new MatchReplay
        {
            match_id = "match-A", rules_version = WireContractPin.AutomaticsRules, state = "settled",
            initial_state = new AutomaticsState { tick = 0, robots = new[] {
                new RobotState { x = 0, y = 2, hp = 12, energy = 3 }, new RobotState { x = 6, y = 2, hp = 12, energy = 3 } } },
            ticks = new[] { new AutomaticsTick { tick = 1, robots = new[] { Robot(1), Robot(5) } },
                            new AutomaticsTick { tick = 2, robots = new[] { Robot(2), Robot(4) } } }
        };
        [Test] public void RemovingUsedModuleMarksCardAndRetainsDraftUntilExplicitRepair()
        {
            AutomaticsBlueprint draft = R1AutomaticsProgram.Default();
            draft.cards[0].action = "shield"; draft.modules = draft.modules.Where(module => module != "shield").ToArray();
            var modules = draft.modules.ToArray();
            AutomaticsDraftCheck check = R1AutomaticsProgram.Check(draft);
            Assert.That(check.Valid, Is.False); Assert.That(check.CardProblems[0].Single(), Does.Contain("снят"));
            Assert.That(check.CardProblems[1], Is.Empty); Assert.That(draft.cards[0].action, Is.EqualTo("shield"));
            Assert.That(draft.modules, Is.EqualTo(modules)); Assert.Throws<InvalidDataException>(() => R1AutomaticsProgram.Submit(draft));
            draft.cards[0].action = "impulse";
            Assert.That(R1AutomaticsProgram.Check(draft).Valid, Is.True);
            Assert.That(R1AutomaticsProgram.Submit(draft).rules_version, Is.EqualTo(WireContractPin.AutomaticsRules));
        }
        [Test] public void BudgetRequiredModulesAndTwoCardsMatchExistingSubmissionRules()
        {
            AutomaticsBlueprint draft = R1AutomaticsProgram.Default();
            Assert.That(R1AutomaticsProgram.Check(draft).Spent, Is.EqualTo(10));
            Assert.That(R1AutomaticsProgram.Check(draft).Valid, Is.True);
            foreach (string[] modules in new[] { new[] { "move" }, new[] { "move", "move", "impulse" }, new[] { "move", "shield" },
                new[] { "move", "impulse", "repair", "dash" }, new[] { "move", "impulse", "unknown" } })
            {
                draft.modules = modules; Assert.That(R1AutomaticsProgram.Check(draft).Valid, Is.False);
                Assert.Throws<InvalidDataException>(() => R1AutomaticsProgram.Submit(draft));
            }
            draft = R1AutomaticsProgram.Default(); draft.cards = new[] { draft.cards[0] };
            Assert.That(R1AutomaticsProgram.Check(draft).Valid, Is.False);
        }
        [Test] public void ThresholdFeedbackDoesNotNormalizeDraftOnReadOrChangeCanonicalSubmission()
        {
            var draft = R1AutomaticsProgram.Default(); draft.cards[0].condition = "hp_at_most"; draft.cards[0].threshold = 13;
            Assert.That(R1AutomaticsProgram.Check(draft).CardProblems[0], Does.Contain(R1AutomaticsProgram.ThresholdMessage));
            Assert.That(draft.cards[0].threshold, Is.EqualTo(13));
            Assert.Throws<ArgumentException>(() => R1AutomaticsProgram.Submit(draft));
            foreach ((string condition, long threshold) in new[] { ("hp_at_most", 1L), ("hp_at_most", 12L), ("energy_at_least", 1L), ("energy_at_least", 6L), ("always", 0L), ("enemy_within2", 0L) })
            { draft.cards[0].condition = condition; draft.cards[0].threshold = threshold; Assert.That(R1AutomaticsProgram.Check(draft).Valid, Is.True); Assert.That(R1AutomaticsProgram.Submit(draft).blueprint_sha256, Has.Length.EqualTo(64)); }
        }
        [Test] public void StagesAndPreparationRespectServerReadinessConnectionAndPendingIdentity()
        {
            MatchSnapshot state = Match();
            Assert.That(R1AutomaticsMatchView.Editable(state, true, true, false), Is.True);
            Assert.That(R1AutomaticsMatchView.Editable(state, false, true, false), Is.False);
            Assert.That(R1AutomaticsMatchView.Editable(state, true, false, false), Is.False);
            Assert.That(R1AutomaticsMatchView.Stage(state, true, true, true), Does.Contain("исходной команды"));
            Assert.That(R1AutomaticsMatchView.Editable(state, true, true, true), Is.False);
            state.seats[0].ready = true;
            Assert.That(R1AutomaticsMatchView.Stage(state, true, true, false), Does.Contain("Ты готов"));
            Assert.That(R1AutomaticsMatchView.Editable(state, true, true, false), Is.False);
            state.state = "running";
            Assert.That(R1AutomaticsMatchView.Stage(state, false, false, false), Does.Contain("Связь прервана"));
            state.state = "cancelled"; state.result = new MatchResult { outcome = "win" };
            Assert.That(R1AutomaticsMatchView.Result(state), Is.EqualTo("Бой отменён"));
            state.state = "settled"; state.result = null; state.automatics = new AutomaticsView { tick = 0 };
            Assert.That(R1AutomaticsMatchView.Result(state), Does.Contain("Ожидаем"));
            Assert.That(R1AutomaticsMatchView.ValidRobots(state.automatics.robots), Is.False);
        }
        [Test] public void ReplayCopiesOnlyActualServerFramesAndCannotMutateThroughPayload()
        {
            MatchReplay payload = Replay(); var replay = R1AutomaticsReplay.Read(payload, "match-A");
            Assert.That(replay.Frames.Select(frame => frame.Tick), Is.EqualTo(new long[] { 0, 1, 2 }));
            Assert.That(replay.Frames[0].Robots[0].Action, Is.Null);
            Assert.That(replay.Frames[1].Robots[0].X, Is.EqualTo(1));
            Assert.That(replay.Frames[1].Robots[0].Action, Is.EqualTo("impulse"));
            payload.ticks[0].robots[0].x = 6; payload.ticks[0].robots[0].action = "move";
            payload.initial_state!.robots[0].hp = 0;
            Assert.That(replay.Frames[1].Robots[0].X, Is.EqualTo(1)); Assert.That(replay.Frames[1].Robots[0].Action, Is.EqualTo("impulse"));
            Assert.That(replay.Frames[0].Robots[0].Hp, Is.EqualTo(12));
            Assert.That(((System.Collections.Generic.IList<AutomaticsReplayFrame>)replay.Frames).IsReadOnly, Is.True);
        }
        [Test] public void ReplayRejectsWrongMatchEarlyDisclosureMissingTicksAndOutOfBoundsSamples()
        {
            foreach (Action<MatchReplay> corrupt in new Action<MatchReplay>[] {
                value => value.match_id = "other", value => value.rules_version = "old", value => value.state = "running",
                value => value.ticks[1].tick = 1, value => value.ticks[0].tick = 2,
                value => value.ticks[0].robots = new[] { Robot(0) }, value => value.ticks[0].robots[0].x = 7,
                value => value.ticks[0].robots[0].hp_after = 13, value => value.ticks[0].robots[0].energy_after = -1,
                value => value.ticks[0].robots[0].selected_card = 2, value => value.ticks[0].robots[0].action = "invented",
                value => value.initial_state!.tick = 4 })
            { var payload = Replay(); corrupt(payload); Assert.Throws<InvalidDataException>(() => R1AutomaticsReplay.Read(payload, "match-A")); }
            var empty = Replay(); empty.initial_state = null; empty.ticks = Array.Empty<AutomaticsTick>();
            Assert.Throws<InvalidDataException>(() => R1AutomaticsReplay.Read(empty, "match-A"));
        }
        [Test] public void PlaybackPausesStepsBackAndForthEndsWithoutLoopAndClearsOnExit()
        {
            var cursor = new AutomaticsReplayCursor(); cursor.Load(R1AutomaticsReplay.Read(Replay(), "match-A"));
            Assert.That(cursor.Advance(1), Is.False); cursor.Play();
            Assert.That(cursor.Advance(.49), Is.False); Assert.That(cursor.Advance(.01), Is.True);
            Assert.That(cursor.Index, Is.EqualTo(1)); cursor.Pause(); Assert.That(cursor.Advance(10), Is.False);
            cursor.Seek(0); Assert.That(cursor.Current!.Robots[0].X, Is.EqualTo(0)); Assert.That(cursor.Playing, Is.False);
            cursor.Seek(1); cursor.Play(); cursor.Advance(.5);
            Assert.That(cursor.Index, Is.EqualTo(2)); Assert.That(cursor.Playing, Is.False);
            Assert.That(cursor.Advance(30), Is.False); Assert.Throws<ArgumentOutOfRangeException>(() => cursor.Seek(3));
            cursor.Clear(); Assert.That(cursor.Replay, Is.Null); Assert.That(cursor.Current, Is.Null); Assert.That(cursor.Advance(1), Is.False);
        }
        [Test] public void ReplayWithoutInitialStateDoesNotInventTickZeroOrAResult()
        {
            var payload = Replay(); payload.initial_state = null;
            var replay = R1AutomaticsReplay.Read(payload, "match-A");
            Assert.That(replay.Frames[0].Tick, Is.EqualTo(1)); Assert.That(replay.Frames.Count, Is.EqualTo(2));
            payload = Replay(); payload.ticks = Array.Empty<AutomaticsTick>(); payload.state = "cancelled";
            var cursor = new AutomaticsReplayCursor(); cursor.Load(R1AutomaticsReplay.Read(payload, "match-A")); cursor.Play();
            Assert.That(cursor.Playing, Is.False); Assert.That(cursor.Current!.Tick, Is.EqualTo(0));
            Assert.That(R1AutomaticsMatchView.Result(Match("cancelled")), Is.EqualTo("Бой отменён"));
        }
    }
}
