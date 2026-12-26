using System;
using System.IO;
using Dvoroviki.ChalkDuel;
using NUnit.Framework;

namespace Dvoroviki.Arenas.ChalkDuel.Tests.Editor
{
    public sealed class ChalkDuelSaveReplayTests
    {
        [Test]
        public void MissingSavePersistsAnEmptyTutorialBeforeInput()
        {
            var store = new MemorySaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.Ready));
            Assert.That(host.Session.Mode, Is.EqualTo(GameMode.Tutorial));
            Assert.That(host.Session.RoundIndex, Is.Zero);
            Assert.That(host.Session.PlayerMark, Is.EqualTo(Mark.X));
            Assert.That(host.Session.Game.History.Count, Is.Zero);
            Assert.That(store.WriteCount, Is.EqualTo(1));
            Assert.That(ChalkDuelSaveCodec.Decode(store.Json).Status, Is.EqualTo(SaveLoadStatus.Restored));
        }

        [Test]
        public void ModeSwitchPersistsTheNewEmptyBotPendingRound()
        {
            var store = new MemorySaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            host.StartNextRound(GameMode.Main);
            Assert.That(host.Session.RoundIndex, Is.EqualTo(1));
            Assert.That(host.Session.Mode, Is.EqualTo(GameMode.Main));
            Assert.That(host.Session.PlayerMark, Is.EqualTo(Mark.O));
            Assert.That(host.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            Assert.That(host.Session.Game.History.Count, Is.Zero);

            ChalkDuelTrainingHost restored = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(restored.Session.RoundIndex, Is.EqualTo(1));
            Assert.That(restored.Session.Game.History.Count, Is.Zero);
            Assert.That(restored.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            Assert.That(restored.ApplyBotTurn().Accepted, Is.True);

            ChalkDuelTrainingHost afterBot = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(afterBot.Session.Game.History.Count, Is.EqualTo(1));
            Assert.That(afterBot.Session.Phase, Is.EqualTo(TrainingPhase.PlayerTurn));
            Assert.That(afterBot.ApplyBotTurn().Code, Is.EqualTo(SessionActionCode.BotMoveUnavailable));
            Assert.That(afterBot.Session.Game.History.Count, Is.EqualTo(1));
        }

        [Test]
        public void PlayerMoveCheckpointRestoresBeforeTheBotMove()
        {
            var store = new MemorySaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            host.SelectCell(0, 0);
            Assert.That(host.ConfirmSelection().Accepted, Is.True);

            ChalkDuelTrainingHost restored = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(restored.Session.Game.History.Count, Is.EqualTo(1));
            Assert.That(restored.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            Assert.That(restored.ApplyBotTurn().Accepted, Is.True);
            ChalkDuelTrainingHost complete = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(complete.Session.Game.History.Count, Is.EqualTo(2));
        }

        [Test]
        public void PostPromotionFaultBlocksDifferentMoveUntilExactReconciliation()
        {
            var store=new PostPromotionFaultStore();
            ChalkDuelTrainingHost host=ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(host.SelectCell(0,0).Accepted,Is.True);
            store.FailAfterWriteOnce=true;
            Assert.Throws<IOException>(()=>host.ConfirmSelection());
            Assert.That(host.CanPlay,Is.False);
            Assert.That(host.ReconciliationRequired,Is.True);
            Assert.That(host.Session.Game.History.Count,Is.Zero);
            Assert.That(host.SelectCell(0,1).Code,Is.EqualTo(SessionActionCode.HostNotReady));
            Assert.That(host.ConfirmSelection().Code,Is.EqualTo(SessionActionCode.HostNotReady));
            Assert.Throws<InvalidOperationException>(()=>host.ResetCorruptSave());
            store.FailReadOnce=true;
            Assert.Throws<IOException>(()=>host.ReconcilePendingSave());
            Assert.That(host.CanPlay,Is.False);
            Assert.That(host.ReconcilePendingSave(),Is.True);
            Assert.That(host.CanPlay,Is.True);
            Assert.That(host.Session.Game.History.Count,Is.EqualTo(1));
            Assert.That(ChalkDuelTrainingHost.StartOrRestore(store).Session.Game.History.Count,Is.EqualTo(1));
            Assert.That(host.SelectCell(0,1).Code,Is.EqualTo(SessionActionCode.NotPlayerTurn));
        }

        [Test]
        public void StartNextRoundWriteFailureKeepsPriorStateAndRetryCommitsOnce()
        {
            var store = new ThrowingSaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            ChalkDuelTrainingSession original = host.Session;
            string checkpoint = store.Json;

            store.ThrowOnWrite = true;
            Assert.Throws<IOException>(() => host.StartNextRound(GameMode.Main));
            Assert.That(host.Session, Is.SameAs(original));
            Assert.That(host.Session.Mode, Is.EqualTo(GameMode.Tutorial));
            Assert.That(host.Session.RoundIndex, Is.Zero);
            Assert.That(host.Session.Phase, Is.EqualTo(TrainingPhase.PlayerTurn));
            Assert.That(host.CanPlay, Is.False);
            Assert.That(host.ReconciliationRequired, Is.True);
            Assert.That(store.Json, Is.EqualTo(checkpoint));
            Assert.That(host.ApplyBotTurn().Code, Is.EqualTo(SessionActionCode.HostNotReady));

            store.ThrowOnWrite = false;
            Assert.That(host.ReconcilePendingSave(), Is.True);
            host.StartNextRound(GameMode.Main);
            Assert.That(host.Session.Mode, Is.EqualTo(GameMode.Main));
            Assert.That(host.Session.RoundIndex, Is.EqualTo(1));
            Assert.That(host.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            ChalkDuelRestoreResult restored = ChalkDuelSaveCodec.Decode(store.Json);
            Assert.That(restored.Status, Is.EqualTo(SaveLoadStatus.Restored));
            Assert.That(restored.Session.RoundIndex, Is.EqualTo(1));
        }

        [Test]
        public void PlayerMoveWriteFailureKeepsSelectionAndRetryCommitsOneMove()
        {
            var store = new ThrowingSaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(host.SelectCell(0, 0).Accepted, Is.True);
            string checkpoint = store.Json;

            store.ThrowOnWrite = true;
            Assert.Throws<IOException>(() => host.ConfirmSelection());
            Assert.That(host.Session.Game.History.Count, Is.Zero);
            Assert.That(host.Session.Phase, Is.EqualTo(TrainingPhase.PlayerTurn));
            Assert.That(host.Session.SelectedCell.HasValue, Is.True);
            Assert.That(host.Session.SelectedCell.Value.Row, Is.Zero);
            Assert.That(host.Session.SelectedCell.Value.Column, Is.Zero);
            Assert.That(host.CanPlay, Is.False);
            Assert.That(store.Json, Is.EqualTo(checkpoint));

            store.ThrowOnWrite = false;
            Assert.That(host.ReconcilePendingSave(), Is.True);
            Assert.That(host.ConfirmSelection().Accepted, Is.True);
            Assert.That(host.Session.Game.History.Count, Is.EqualTo(1));
            Assert.That(host.ConfirmSelection().Code, Is.EqualTo(SessionActionCode.NoSelection));
            ChalkDuelRestoreResult restored = ChalkDuelSaveCodec.Decode(store.Json);
            Assert.That(restored.Status, Is.EqualTo(SaveLoadStatus.Restored));
            Assert.That(restored.Session.Game.History.Count, Is.EqualTo(1));
        }

        [Test]
        public void BotMoveWriteFailureKeepsPendingStateAndRetryCommitsOneMove()
        {
            var store = new ThrowingSaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            host.StartNextRound(GameMode.Main);
            string checkpoint = store.Json;

            store.ThrowOnWrite = true;
            Assert.Throws<IOException>(() => host.ApplyBotTurn());
            Assert.That(host.Session.Game.History.Count, Is.Zero);
            Assert.That(host.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            Assert.That(host.CanPlay, Is.False);
            Assert.That(store.Json, Is.EqualTo(checkpoint));
            Assert.That(host.SelectCell(0, 0).Code, Is.EqualTo(SessionActionCode.HostNotReady));

            store.ThrowOnWrite = false;
            Assert.That(host.ReconcilePendingSave(), Is.True);
            Assert.That(host.ApplyBotTurn().Accepted, Is.True);
            Assert.That(host.Session.Game.History.Count, Is.EqualTo(1));
            Assert.That(host.ApplyBotTurn().Code, Is.EqualTo(SessionActionCode.BotMoveUnavailable));
            ChalkDuelRestoreResult restored = ChalkDuelSaveCodec.Decode(store.Json);
            Assert.That(restored.Status, Is.EqualTo(SaveLoadStatus.Restored));
            Assert.That(restored.Session.Game.History.Count, Is.EqualTo(1));
        }

        [Test]
        public void ResetWriteFailureKeepsHostBlockedUntilRetry()
        {
            var store = new ThrowingSaveStore { Json = "not-json" };
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.CorruptSave));

            store.ThrowOnWrite = true;
            Assert.Throws<IOException>(() => host.ResetCorruptSave());
            Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.CorruptSave));
            Assert.That(host.CanPlay, Is.False);
            Assert.That(store.Json, Is.Null);
            Assert.That(host.SelectCell(0, 0).Code, Is.EqualTo(SessionActionCode.HostNotReady));

            store.ThrowOnWrite = false;
            host.ResetCorruptSave();
            Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.Ready));
            Assert.That(host.CanPlay, Is.True);
            Assert.That(host.Session.Mode, Is.EqualTo(GameMode.Tutorial));
            Assert.That(host.Session.RoundIndex, Is.Zero);
            Assert.That(ChalkDuelSaveCodec.Decode(store.Json).Status, Is.EqualTo(SaveLoadStatus.Restored));
        }

        [Test]
        public void ReadyHostRejectsCorruptResetWithoutDeletingItsCheckpoint()
        {
            var store = new ThrowingSaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            ChalkDuelTrainingSession original = host.Session;
            string checkpoint = store.Json;

            Assert.Throws<InvalidOperationException>(() => host.ResetCorruptSave());
            Assert.That(host.Session, Is.SameAs(original));
            Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.Ready));
            Assert.That(host.CanPlay, Is.True);
            Assert.That(store.Json, Is.EqualTo(checkpoint));
        }

        [Test]
        public void CheckpointWriteFailurePropagatesAndRetryKeepsTheSameState()
        {
            var store = new ThrowingSaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            ChalkDuelTrainingSession original = host.Session;
            string checkpoint = store.Json;

            store.ThrowOnWrite = true;
            Assert.Throws<IOException>(() => host.PersistCurrent());
            Assert.That(host.Session, Is.SameAs(original));
            Assert.That(host.CanPlay, Is.False);
            Assert.That(store.Json, Is.EqualTo(checkpoint));

            store.ThrowOnWrite = false;
            Assert.That(host.ReconcilePendingSave(), Is.True);
            host.PersistCurrent();
            Assert.That(host.Session, Is.SameAs(original));
            Assert.That(store.Json, Is.EqualTo(checkpoint));
        }

        [Test]
        public void CodecRejectsMalformedUnsupportedAndSnapshotMismatchWithoutPartialSession()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            string valid = ChalkDuelSaveCodec.Encode(session);

            ChalkDuelRestoreResult malformed = ChalkDuelSaveCodec.Decode("{");
            Assert.That(malformed.Status, Is.EqualTo(SaveLoadStatus.Corrupt));
            Assert.That(malformed.Session, Is.Null);

            ChalkDuelRestoreResult unsupported = ChalkDuelSaveCodec.Decode(
                valid.Replace("chalk-duel-0.1.0", "chalk-duel-9.9.9"));
            Assert.That(unsupported.Status, Is.EqualTo(SaveLoadStatus.UnsupportedVersion));
            Assert.That(unsupported.Session, Is.Null);

            ChalkDuelRestoreResult mismatch = ChalkDuelSaveCodec.Decode(
                valid.Replace(".........", "X........"));
            Assert.That(mismatch.Status, Is.EqualTo(SaveLoadStatus.Corrupt));
            Assert.That(mismatch.Session, Is.Null);
        }

        [Test]
        public void CodecRejectsMissingRoundIndex()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            AssertMissingFieldIsCorrupt(session, ",\"round_index\":0");
        }

        [Test]
        public void CodecRejectsMissingMoveRow()
        {
            AssertMissingFieldIsCorrupt(CreateSessionAfterPlayerMove(), "\"row\":0,");
        }

        [Test]
        public void CodecRejectsMissingMoveColumn()
        {
            AssertMissingFieldIsCorrupt(CreateSessionAfterPlayerMove(), ",\"column\":0");
        }

        [Test]
        public void CodecRejectsMissingSnapshotMoveCount()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            AssertMissingFieldIsCorrupt(session, ",\"move_count\":0");
        }

        [TestCase("round_index_fraction")]
        [TestCase("round_index_overflow")]
        [TestCase("move_row_fraction")]
        [TestCase("move_column_overflow")]
        [TestCase("snapshot_count_exponent")]
        public void CodecRejectsNonInt32NumberTokens(string mutation)
        {
            string valid;
            string expected;
            string replacement;
            switch (mutation)
            {
                case "round_index_fraction":
                    valid = ChalkDuelSaveCodec.Encode(ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0));
                    expected = "\"round_index\":0";
                    replacement = "\"round_index\":0.5";
                    break;
                case "round_index_overflow":
                    valid = ChalkDuelSaveCodec.Encode(ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0));
                    expected = "\"round_index\":0";
                    replacement = "\"round_index\":4294967296";
                    break;
                case "move_row_fraction":
                    valid = ChalkDuelSaveCodec.Encode(CreateSessionAfterPlayerMove());
                    expected = "\"row\":0";
                    replacement = "\"row\":0.5";
                    break;
                case "move_column_overflow":
                    valid = ChalkDuelSaveCodec.Encode(CreateSessionAfterPlayerMove());
                    expected = "\"column\":0";
                    replacement = "\"column\":2147483648";
                    break;
                case "snapshot_count_exponent":
                    valid = ChalkDuelSaveCodec.Encode(ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0));
                    expected = "\"move_count\":0";
                    replacement = "\"move_count\":0e0";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(mutation));
            }

            AssertMutationIsCorrupt(valid, expected, replacement);
        }

        [Test]
        public void CorruptResetStartsAndPersistsTutorialRoundZero()
        {
            var store = new MemorySaveStore { Json = "not-json" };
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.CorruptSave));
            Assert.That(host.CanPlay, Is.False);
            host.ResetCorruptSave();
            Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.Ready));
            Assert.That(host.CanPlay, Is.True);
            Assert.That(host.Session.Mode, Is.EqualTo(GameMode.Tutorial));
            Assert.That(host.Session.RoundIndex, Is.Zero);
            Assert.That(host.Session.PlayerMark, Is.EqualTo(Mark.X));
            Assert.That(ChalkDuelSaveCodec.Decode(store.Json).Status, Is.EqualTo(SaveLoadStatus.Restored));
        }

        [Test]
        public void TerminalStateRestoresUntilAnExplicitRepeat()
        {
            var store = new MemorySaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            int guard = 0;
            while (host.Session.Phase != TrainingPhase.Finished && guard++ < 30)
            {
                if (host.Session.Phase == TrainingPhase.BotTurnPending)
                {
                    host.ApplyBotTurn();
                    continue;
                }
                bool moved = false;
                for (int row = 0; row < host.Session.Game.Size && !moved; row++)
                    for (int column = 0; column < host.Session.Game.Size && !moved; column++)
                        if (host.Session.Game.GetCell(row, column) == Mark.Empty && host.SelectCell(row, column).Accepted)
                            moved = host.ConfirmSelection().Accepted;
                Assert.That(moved, Is.True);
            }
            Assert.That(host.Session.Phase, Is.EqualTo(TrainingPhase.Finished));
            int terminalMoves = host.Session.Game.History.Count;
            ChalkDuelTrainingHost restored = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(restored.Session.Phase, Is.EqualTo(TrainingPhase.Finished));
            Assert.That(restored.Session.Game.History.Count, Is.EqualTo(terminalMoves));
            restored.StartNextRound(GameMode.Tutorial);
            ChalkDuelTrainingHost repeated = ChalkDuelTrainingHost.StartOrRestore(store);
            Assert.That(repeated.Session.RoundIndex, Is.EqualTo(1));
            Assert.That(repeated.Session.Game.History.Count, Is.Zero);
        }

        private static ChalkDuelTrainingSession CreateSessionAfterPlayerMove()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            Assert.That(session.SelectCell(0, 0).Accepted, Is.True);
            Assert.That(session.ConfirmSelection().Accepted, Is.True);
            return session;
        }

        private static void AssertMissingFieldIsCorrupt(ChalkDuelTrainingSession session, string fragment)
        {
            string valid = ChalkDuelSaveCodec.Encode(session);
            Assert.That(valid, Does.Contain(fragment));
            string missing = valid.Replace(fragment, string.Empty);
            Assert.That(missing, Is.Not.EqualTo(valid));
            ChalkDuelRestoreResult restored = ChalkDuelSaveCodec.Decode(missing);
            Assert.That(restored.Status, Is.EqualTo(SaveLoadStatus.Corrupt));
            Assert.That(restored.Session, Is.Null);
        }

        private static void AssertMutationIsCorrupt(string valid, string expected, string replacement)
        {
            Assert.That(valid, Does.Contain(expected));
            string mutated = valid.Replace(expected, replacement);
            Assert.That(mutated, Is.Not.EqualTo(valid));
            ChalkDuelRestoreResult restored = ChalkDuelSaveCodec.Decode(mutated);
            Assert.That(restored.Status, Is.EqualTo(SaveLoadStatus.Corrupt));
            Assert.That(restored.Session, Is.Null);
        }

        private sealed class MemorySaveStore : IChalkDuelSaveStore
        {
            public string Json { get; set; }
            public int WriteCount { get; private set; }
            public bool TryRead(out string json)
            {
                json = Json;
                return !string.IsNullOrEmpty(json);
            }
            public void Write(string json)
            {
                Json = json;
                WriteCount++;
            }
            public void Delete() { Json = null; }
        }

        private sealed class ThrowingSaveStore : IChalkDuelSaveStore
        {
            public string Json { get; set; }
            public bool ThrowOnWrite { get; set; }
            public int WriteAttempts { get; private set; }
            public int SuccessfulWrites { get; private set; }

            public bool TryRead(out string json)
            {
                json = Json;
                return json != null;
            }

            public void Write(string json)
            {
                WriteAttempts++;
                if (ThrowOnWrite) throw new IOException("simulated save failure");
                Json = json;
                SuccessfulWrites++;
            }

            public void Delete()
            {
                Json = null;
            }
        }

        private sealed class PostPromotionFaultStore : IChalkDuelSaveStore
        {
            public string Json {get;private set;}
            public bool FailAfterWriteOnce {get;set;}
            public bool FailReadOnce {get;set;}
            public bool TryRead(out string json)
            {
                if(FailReadOnce)
                {FailReadOnce=false;throw new IOException("Injected readback failure.");}
                json=Json;
                return json!=null;
            }
            public void Write(string json)
            {
                Json=json;
                if(FailAfterWriteOnce)
                {FailAfterWriteOnce=false;throw new IOException("Injected post-promotion failure.");}
            }
            public void Delete() => Json=null;
        }
    }
}
