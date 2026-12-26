#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
namespace Dvoroviki.R1.Tests
{
    public sealed class ChalkBetaTests
    {
        private static MatchSnapshot State() => new MatchSnapshot
        {
            match_id = "chalk-A", mode = "chalk", state = "running", revision = 7, self_seat = 0,
            seats = new[] { new Seat { seat = 0 }, new Seat { seat = 1 } },
            chalk = new ChalkView { size = 5, line_length = 4, current_seat = 0, board = Enumerable.Repeat("empty",25).ToArray(), clocks_ms = new long[] { 30000,29000 } }
        };
        private static ChalkTurnContext Context(MatchSnapshot state, object connection, object profile, long generation = 1,
                                                bool connected = true, bool fresh = true, bool pending = false, bool matches = true, string key = "profile-A")
            => new ChalkTurnContext(state, connection, profile, key, generation, connected, fresh, pending, matches);
        private static MatchReplay Replay() => new MatchReplay
        { match_id = "chalk-A", rules_version = WireContractPin.ChalkRules, state = "settled", moves = new[] {
            new MatchReplayMovesItem { seat = 1, row = 0, column = 0 },
            new MatchReplayMovesItem { seat = 0, row = 2, column = 3 },
            new MatchReplayMovesItem { seat = 1, row = 4, column = 4 } } };
        [Test] public void FreshOwnTurnRequiresSelectionAndConsumesCanonicalCellOnlyOnceWithoutPredictingBoard()
        {
            var state = State(); object connection = new object(), profile = new object(); var context = Context(state,connection,profile);var selection = new ChalkSelection();
            Assert.That(selection.Consume(context,out _),Is.False);
            Assert.That(selection.Select(context,13),Is.True); Assert.That(state.chalk!.board[13],Is.EqualTo("empty"));
            Assert.That(selection.Consume(context,out ChalkMove? move),Is.True);
            Assert.That(move!.row,Is.EqualTo(2)); Assert.That(move.column,Is.EqualTo(3));Assert.That(selection.Selected,Is.EqualTo(-1));
            Assert.That(selection.Consume(context,out _),Is.False);Assert.That(state.chalk.board.All(cell=>cell=="empty"),Is.True);
            state.chalk.board[0]="x";Assert.That(selection.Select(context,0),Is.False);
            Assert.That(selection.Select(context,-1),Is.False);Assert.That(selection.Select(context,25),Is.False);
            selection.Select(context,14);selection.Reset();Assert.That(selection.Consume(context,out _),Is.False);
        }
        [Test] public void MatchProfileGenerationRevisionOrBoardChangeInvalidatesAChosenCell()
        {
            foreach (int change in Enumerable.Range(0,8))
            {
                var state=State();object connection=new object(),profile=new object();var selection=new ChalkSelection();
                Assert.That(selection.Select(Context(state,connection,profile),8),Is.True);
                ChalkTurnContext next;
                switch(change)
                {
                    case 0:state.revision++;next=Context(state,connection,profile);break;
                    case 1:state.match_id="chalk-B";next=Context(state,connection,profile);break;
                    case 2:next=Context(state,new object(),profile);break;
                    case 3:next=Context(state,connection,new object());break;
                    case 4:next=Context(state,connection,profile,generation:2);break;
                    case 5:next=Context(state,connection,profile,key:"profile-B");break;
                    case 6:state.chalk!.board[0]="x";next=Context(state,connection,profile);break;
                    default:state.self_seat=1;next=Context(state,connection,profile);break;
                }
                Assert.That(selection.Consume(next,out ChalkMove? move),Is.False,"change"+change);
                Assert.That(selection.Selected,Is.EqualTo(-1));Assert.That(move,Is.Null);
            }
        }
        [Test] public void PendingDisconnectStaleAndOpponentTurnPreventNewMovesAndPreserveExplicitStage()
        {
            var state=State();object connection=new object(),profile=new object();
            foreach(var flags in new[] { (false,true,false,true),(true,false,false,true),(true,true,true,true),(true,true,false,false) })
            {
                var selection=new ChalkSelection();selection.Select(Context(state,connection,profile),2);
                var context=Context(state,connection,profile,connected:flags.Item1,fresh:flags.Item2,pending:flags.Item3,matches:flags.Item4);
                Assert.That(ChalkTurnView.CanMove(context),Is.False);Assert.That(selection.Consume(context,out _),Is.False);
                Assert.That(selection.Select(context,4),Is.False);
            }
            Assert.That(ChalkTurnView.Status(Context(state,connection,profile,pending:true)),Does.Contain("исходного хода"));
            state.chalk!.current_seat=1;Assert.That(ChalkTurnView.Status(Context(state,connection,profile)),Does.Contain("Ход соперника"));
            Assert.That(ChalkTurnView.CanMove(Context(state,connection,profile)),Is.False);
            state.state="ready";state.seats[0].ready=false;
            Assert.That(ChalkTurnView.CanReady(Context(state,connection,profile)),Is.True);
            Assert.That(ChalkTurnView.CanReady(Context(state,connection,profile,pending:true)),Is.False);
            state.seats[0].ready=true;Assert.That(ChalkTurnView.CanReady(Context(state,connection,profile)),Is.False);
        }
        [Test] public void ClockRefreshAtSameRevisionKeepsChoiceButConfirmationStillNeedsCurrentTurn()
        {
            var state=State();object connection=new object(),profile=new object();var selection=new ChalkSelection();var context=Context(state,connection,profile);
            selection.Select(context,6);state.chalk!.clocks_ms[0]=28000;state.server_time="later";selection.Observe(context);
            Assert.That(selection.Selected,Is.EqualTo(6));Assert.That(selection.Consume(context,out _),Is.True);
            selection.Select(context,7);state.chalk.current_seat=1;
            Assert.That(selection.Consume(context,out _),Is.False);Assert.That(state.chalk.board[7],Is.EqualTo("empty"));
        }
        [Test] public void ReplayUsesRecordedFirstSeatCoordinatesAndImmutableEmptyStartFrames()
        {
            var payload=Replay();var replay=R1ChalkReplay.Read(payload,"chalk-A");
            Assert.That(replay.Frames.Count,Is.EqualTo(4));Assert.That(replay.Frames[0].Board.All(cell=>cell=="empty"),Is.True);
            Assert.That(replay.Frames[1].Board[0],Is.EqualTo("x"));Assert.That(replay.Frames[1].Move!.Seat,Is.EqualTo(1));
            Assert.That(replay.Frames[2].Board[13],Is.EqualTo("o"));Assert.That(replay.Frames[3].Board[24],Is.EqualTo("x"));
            payload.moves[0].column=4;payload.moves[1].seat=1;
            Assert.That(replay.Frames[1].Board[0],Is.EqualTo("x"));Assert.That(replay.Frames[2].Move!.Seat,Is.EqualTo(0));
            Assert.That(((System.Collections.Generic.IList<string>)replay.Frames[1].Board).IsReadOnly,Is.True);
            Assert.That(replay.Frames[0].Board[0],Is.EqualTo("empty"));
        }
        [Test] public void ReplayRejectsWrongContextRepeatedSeatsDuplicateCellsAndOutOfBoundsData()
        {
            foreach(Action<MatchReplay> corrupt in new Action<MatchReplay>[] {
                r=>r.match_id="other",r=>r.rules_version="old",r=>r.state="running",r=>r.moves[0].seat=2,
                r=>r.moves[1].seat=1,r=>{r.moves[1].row=0;r.moves[1].column=0;},r=>r.moves[0].row=-1,r=>r.moves[0].column=5,
                r=>r.moves=Enumerable.Repeat(new MatchReplayMovesItem(),26).ToArray(),
                r=>r.ticks=new[]{new AutomaticsTick()},r=>r.initial_state=new AutomaticsState() })
            {
                var payload=Replay();corrupt(payload);
                Assert.Throws<InvalidDataException>(()=>R1ChalkReplay.Read(payload,"chalk-A"));
            }
        }
        [Test] public void ReplayPlaybackPausesSeeksEndsAndClearsWithoutMutatingRecordedFrames()
        {
            var replay=R1ChalkReplay.Read(Replay(),"chalk-A");var cursor=new ChalkReplayCursor();cursor.Load(replay);
            Assert.That(cursor.Advance(10),Is.False);cursor.Play();Assert.That(cursor.Advance(.5),Is.False);Assert.That(cursor.Advance(.5),Is.True);
            Assert.That(cursor.Index,Is.EqualTo(1));cursor.Pause();Assert.That(cursor.Advance(30),Is.False);
            cursor.Seek(0);Assert.That(cursor.Current!.Board[0],Is.EqualTo("empty"));cursor.Seek(2);Assert.That(cursor.Current!.Board[13],Is.EqualTo("o"));
            cursor.Play();cursor.Advance(1);Assert.That(cursor.Index,Is.EqualTo(3));Assert.That(cursor.Playing,Is.False);Assert.That(cursor.Advance(30),Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(()=>cursor.Seek(4));Assert.Throws<ArgumentOutOfRangeException>(()=>cursor.Advance(double.NaN));
            cursor.Clear();Assert.That(cursor.Current,Is.Null);Assert.That(cursor.Replay,Is.Null);Assert.That(cursor.Advance(1),Is.False);
        }
        [Test] public void EmptyReplayOrCancelledStateNeverCalculatesWinDrawRewardOrForeignProfileResult()
        {
            var payload=Replay();payload.state="cancelled";payload.moves=Array.Empty<MatchReplayMovesItem>();payload.winner_seat=0;
            var replay=R1ChalkReplay.Read(payload,"chalk-A");var cursor=new ChalkReplayCursor();cursor.Load(replay);cursor.Play();
            Assert.That(cursor.Playing,Is.False);Assert.That(cursor.Current!.Number,Is.EqualTo(0));Assert.That(cursor.Current.Move,Is.Null);
            var state=State();state.state="cancelled";state.result=new MatchResult{outcome="win"};
            Assert.That(ChalkTurnView.Result(state),Is.EqualTo("Матч отменён"));
            state.state="interrupted";Assert.That(ChalkTurnView.Result(state),Is.EqualTo("Матч прерван"));
            state.state="settled";state.result=null;Assert.That(ChalkTurnView.Result(state),Does.Contain("Ожидаем"));
            Assert.That(ChalkTurnView.Status(Context(state,new object(),new object(),matches:false)),Does.Contain("твоего профиля"));
            state.state="running";state.result=new MatchResult{outcome="win"};
            Assert.That(ChalkTurnView.CanMove(Context(state,new object(),new object())),Is.False);
            Assert.That(ChalkTurnView.Status(Context(state,new object(),new object())),Does.Contain("согласованное"));
        }
    }
}
