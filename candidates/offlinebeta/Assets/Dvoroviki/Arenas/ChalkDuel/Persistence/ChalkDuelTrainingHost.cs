#nullable enable

using System;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public sealed class ChalkDuelTrainingHost
    {
        private readonly IChalkDuelSaveStore store;
        private ChalkDuelTrainingSession session;
        private ChalkDuelTrainingSession? pendingCandidate;
        private string? pendingBeforeJson;
        private string? pendingAfterJson;

        private ChalkDuelTrainingHost(IChalkDuelSaveStore store, ChalkDuelTrainingSession session, TrainingHostStatus status)
        {
            this.store = store;
            this.session = session;
            Status = status;
        }

        public ChalkDuelTrainingSession Session => session;
        public TrainingHostStatus Status { get; private set; }
        public bool CanPlay => Status == TrainingHostStatus.Ready;
        public bool ReconciliationRequired => pendingCandidate != null;

        public static ChalkDuelTrainingHost StartOrRestore(IChalkDuelSaveStore store)
        {
            if (store == null) throw new ArgumentNullException(nameof(store));
            if (!store.TryRead(out string? json))
            {
#if DV_OFFLINE_NARROW_BETA
                var created = new ChalkDuelTrainingHost(store, ChalkDuelTrainingSession.Create(GameMode.Main, 0), TrainingHostStatus.Ready);
#else
                var created = new ChalkDuelTrainingHost(store, ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0), TrainingHostStatus.Ready);
#endif
                created.PersistCurrent();
                return created;
            }
            ChalkDuelRestoreResult restored = ChalkDuelSaveCodec.Decode(json);
            if (restored.Status == SaveLoadStatus.Restored && restored.Session != null)
                return new ChalkDuelTrainingHost(store, restored.Session, TrainingHostStatus.Ready);
            TrainingHostStatus status = restored.Status == SaveLoadStatus.UnsupportedVersion
                ? TrainingHostStatus.UnsupportedVersion
                : TrainingHostStatus.CorruptSave;
            return new ChalkDuelTrainingHost(store, ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0), status);
        }

        public SessionActionResult SelectCell(int row, int column)
        {
            return CanPlay ? session.SelectCell(row, column) : SessionActionResult.Reject(SessionActionCode.HostNotReady, session.Reaction);
        }

        public SessionActionResult ConfirmSelection()
        {
            if (!CanPlay) return SessionActionResult.Reject(SessionActionCode.HostNotReady, session.Reaction);
            ChalkDuelTrainingSession candidate = CloneCurrentSession();
            SessionActionResult result = candidate.ConfirmSelection();
            if (result.Accepted) PersistAndPublish(candidate);
            return result;
        }

        public SessionActionResult ApplyBotTurn()
        {
            if (!CanPlay) return SessionActionResult.Reject(SessionActionCode.HostNotReady, session.Reaction);
            ChalkDuelTrainingSession candidate = CloneCurrentSession();
            SessionActionResult result = candidate.ApplyBotTurn();
            if (result.Accepted) PersistAndPublish(candidate);
            return result;
        }

        public void StartNextRound(GameMode mode)
        {
            if (!CanPlay) throw new InvalidOperationException("Cannot start a round until the save is reset.");
            ChalkDuelTrainingSession candidate = session.StartNextRound(mode);
            PersistAndPublish(candidate);
        }

        public void ResetCorruptSave()
        {
            if (CanPlay) throw new InvalidOperationException("ResetCorruptSave is only available for a blocked save.");
            if (ReconciliationRequired)
                throw new InvalidOperationException("An uncertain save must be reconciled, not reset.");
            ChalkDuelTrainingSession candidate = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            string json = ChalkDuelSaveCodec.Encode(candidate);
            store.Delete();
            store.Write(json);
            session = candidate;
            Status = TrainingHostStatus.Ready;
        }

        public void PersistCurrent()
        {
            if (CanPlay) PersistAndPublish(session);
        }

        public bool ReconcilePendingSave()
        {
            if (!ReconciliationRequired) return CanPlay;
            if (!store.TryRead(out string? json) || json == null) return false;
            ChalkDuelRestoreResult restored = ChalkDuelSaveCodec.Decode(json);
            if (restored.Status != SaveLoadStatus.Restored) return false;
            if (string.Equals(json, pendingAfterJson, StringComparison.Ordinal))
                session = pendingCandidate!;
            else if (!string.Equals(json, pendingBeforeJson, StringComparison.Ordinal))
                return false;
            pendingCandidate = null;
            pendingBeforeJson = null;
            pendingAfterJson = null;
            Status = TrainingHostStatus.Ready;
            return true;
        }

        private ChalkDuelTrainingSession CloneCurrentSession()
        {
            ChalkDuelTrainingSession candidate = ChalkDuelTrainingSession.FromRestored(
                session.Game,
                session.RoundIndex,
                session.PlayerMark);
            Cell? selected = session.SelectedCell;
            if (selected.HasValue)
            {
                Cell cell = selected.GetValueOrDefault();
                SessionActionResult selection = candidate.SelectCell(cell.Row, cell.Column);
                if (!selection.Accepted)
                    throw new InvalidOperationException("Unable to stage the selected Chalk Duel cell: " + selection.Code);
            }
            return candidate;
        }

        private void PersistAndPublish(ChalkDuelTrainingSession candidate)
        {
            string beforeJson = ChalkDuelSaveCodec.Encode(session);
            string afterJson = ChalkDuelSaveCodec.Encode(candidate);
            try { store.Write(afterJson); }
            catch
            {
                pendingCandidate = candidate;
                pendingBeforeJson = beforeJson;
                pendingAfterJson = afterJson;
                Status = TrainingHostStatus.CorruptSave;
                throw;
            }
            session = candidate;
        }
    }
}
