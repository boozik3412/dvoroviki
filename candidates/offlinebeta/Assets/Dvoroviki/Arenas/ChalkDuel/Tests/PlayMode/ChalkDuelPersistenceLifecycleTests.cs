using System;
using System.Collections;
using System.IO;
using Dvoroviki.ChalkDuel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.Arenas.ChalkDuel.Tests.PlayMode
{
    public sealed class ChalkDuelPersistenceLifecycleTests
    {
        [UnityTest]
        public IEnumerator LifecycleCallbacksWriteOnlyAtDurableBoundaries()
        {
            var store = new RecordingSaveStore();
            GameObject owner = new GameObject("ChalkDuelLifecycleTest");
            try
            {
                ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
                host.SelectCell(0, 0);
                Assert.That(host.ConfirmSelection().Accepted, Is.True);
                Assert.That(store.WriteCount, Is.EqualTo(2));
                string checkpoint = store.Json;
                var lifecycle = owner.AddComponent<ChalkDuelPersistenceBehaviour>();
                lifecycle.Configure(host);

                lifecycle.NotifyApplicationPause(false);
                lifecycle.NotifyApplicationFocus(true);
                Assert.That(store.WriteCount, Is.EqualTo(2));

                lifecycle.NotifyApplicationPause(true);
                Assert.That(store.WriteCount, Is.EqualTo(3));
                Assert.That(store.Json, Is.EqualTo(checkpoint));
                lifecycle.NotifyApplicationFocus(false);
                Assert.That(store.WriteCount, Is.EqualTo(4));
                Assert.That(store.Json, Is.EqualTo(checkpoint));
                lifecycle.NotifyApplicationQuit();
                Assert.That(store.WriteCount, Is.EqualTo(5));
                Assert.That(store.Json, Is.EqualTo(checkpoint));
                yield return null;

                ChalkDuelTrainingHost restored = ChalkDuelTrainingHost.StartOrRestore(store);
                Assert.That(restored.Session.Game.History.Count, Is.EqualTo(1));
                Assert.That(restored.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
                Assert.That(restored.ApplyBotTurn().Accepted, Is.True);
                Assert.That(restored.Session.Game.History.Count, Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.Destroy(owner);
            }
        }

        [UnityTest]
        public IEnumerator NewRoundCheckpointSurvivesBeforeTheFirstMove()
        {
            string key = "dvoroviki.chalk_duel.tests.newround." + Guid.NewGuid().ToString("N");
            var store = new PlayerPrefsChalkDuelSaveStore(key);
            store.Delete();
            try
            {
                ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
                host.StartNextRound(GameMode.Main);
                yield return null;
                ChalkDuelTrainingHost restored = ChalkDuelTrainingHost.StartOrRestore(store);
                Assert.That(restored.Session.Mode, Is.EqualTo(GameMode.Main));
                Assert.That(restored.Session.RoundIndex, Is.EqualTo(1));
                Assert.That(restored.Session.PlayerMark, Is.EqualTo(Mark.O));
                Assert.That(restored.Session.Game.History.Count, Is.Zero);
                Assert.That(restored.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            }
            finally
            {
                store.Delete();
            }
        }

        [UnityTest]
        public IEnumerator EmptyOwnedPlayerPrefsValueIsCorruptInsteadOfMissing()
        {
            string key = "dvoroviki.chalk_duel.tests.empty." + Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(key, string.Empty);
            PlayerPrefs.Save();
            var store = new PlayerPrefsChalkDuelSaveStore(key);
            try
            {
                Assert.That(store.TryRead(out string json), Is.True);
                Assert.That(json, Is.Empty);
                ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
                Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.CorruptSave));
                Assert.That(host.CanPlay, Is.False);
                host.ResetCorruptSave();
                Assert.That(host.Status, Is.EqualTo(TrainingHostStatus.Ready));
                Assert.That(host.Session.RoundIndex, Is.Zero);
                yield return null;
            }
            finally
            {
                store.Delete();
            }
        }

        [UnityTest]
        public IEnumerator LifecycleWriteFailurePropagatesAndRetryKeepsCommittedState()
        {
            var store = new RecordingSaveStore();
            ChalkDuelTrainingHost host = ChalkDuelTrainingHost.StartOrRestore(store);
            host.SelectCell(0, 0);
            Assert.That(host.ConfirmSelection().Accepted, Is.True);
            string checkpoint = store.Json;
            GameObject owner = new GameObject("ChalkDuelLifecycleFailureTest");
            try
            {
                var lifecycle = owner.AddComponent<ChalkDuelPersistenceBehaviour>();
                lifecycle.Configure(host);
                store.ThrowOnWrite = true;
                Assert.Throws<IOException>(() => lifecycle.NotifyApplicationPause(true));
                Assert.That(host.Session.Game.History.Count, Is.EqualTo(1));
                Assert.That(host.CanPlay, Is.True);
                Assert.That(store.Json, Is.EqualTo(checkpoint));
                Assert.That(store.WriteAttempts, Is.EqualTo(3));
                Assert.That(store.SuccessfulWrites, Is.EqualTo(2));

                store.ThrowOnWrite = false;
                lifecycle.NotifyApplicationPause(true);
                Assert.That(store.Json, Is.EqualTo(checkpoint));
                Assert.That(store.WriteAttempts, Is.EqualTo(4));
                Assert.That(store.SuccessfulWrites, Is.EqualTo(3));
                yield return null;
            }
            finally
            {
                UnityEngine.Object.Destroy(owner);
            }
        }

        private sealed class RecordingSaveStore : IChalkDuelSaveStore
        {
            public string Json { get; private set; }
            public int WriteCount { get; private set; }
            public int WriteAttempts { get; private set; }
            public int SuccessfulWrites { get; private set; }
            public bool ThrowOnWrite { get; set; }

            public bool TryRead(out string json)
            {
                json = Json;
                return json != null;
            }

            public void Write(string json)
            {
                WriteAttempts++;
                if (ThrowOnWrite) throw new IOException("simulated lifecycle save failure");
                Json = json;
                WriteCount++;
                SuccessfulWrites++;
            }

            public void Delete()
            {
                Json = null;
            }
        }
    }
}
