#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    public sealed class ChalkReplayControls : MonoBehaviour
    {
        private readonly ChalkReplayCursor cursor = new ChalkReplayCursor();
        private Button[] cells = Array.Empty<Button>();
        private Button? play, previous, next;
        private Text? status, detail, playCaption;
        private long self;
        public void Configure(R1ChalkReplay replay, long selfSeat, Button[] board, Button playButton, Button previousButton,
                              Button nextButton, Text frameLabel, Text moveLabel)
        { cursor.Load(replay); self = selfSeat; cells = board; play = playButton; previous = previousButton; next = nextButton; status = frameLabel; detail = moveLabel; playCaption = play.GetComponentInChildren<Text>(); Render(); }
        public void Toggle() { if (cursor.Playing) cursor.Pause(); else cursor.Play(); Render(); }
        public void Previous() { if (cursor.Replay != null) { cursor.Seek(Math.Max(0, cursor.Index - 1)); Render(); } }
        public void Next() { if (cursor.Replay != null) { cursor.Seek(Math.Min(cursor.Replay.Frames.Count - 1, cursor.Index + 1)); Render(); } }
        private void Update() { if (cursor.Advance(Time.unscaledDeltaTime)) Render(); }
        private void LateUpdate()
        {
            foreach (Button cell in cells) if (cell != null) cell.interactable = false;
            if (cursor.Replay == null) return;
            if (play != null) play.interactable = cursor.Replay.Frames.Count > 1;
            if (previous != null) previous.interactable = cursor.Index > 0;
            if (next != null) next.interactable = cursor.Index < cursor.Replay.Frames.Count - 1;
        }
        private void Render()
        {
            ChalkReplayFrame? frame = cursor.Current; if (frame == null) return;
            for (int i = 0; i < cells.Length; i++) if (cells[i] != null)
                ChalkBoardPresentation.Paint(cells[i], frame.Board[i], false, false,
                    frame.Move != null && frame.Move.Row * 5 + frame.Move.Column == i, false);
            if (status != null) status.text = "Ход " + frame.Number + " из " + (cursor.Replay!.Frames.Count - 1) + (cursor.Playing ? " · смотрим" : " · пауза");
            if (detail != null) detail.text = Describe(frame, self);
            if (playCaption != null) playCaption.text = cursor.Playing ? "ПАУЗА" : cursor.Index == cursor.Replay!.Frames.Count - 1 ? "СНАЧАЛА" : "ВОСПРОИЗВЕСТИ";
        }
        public static string Describe(ChalkReplayFrame frame, long self)
        {
            ChalkRecordedMove? move = frame.Move;
            return move == null ? "Начальное пустое поле." :
                (move.Seat == self ? "Ты" : "Соперник") + " · " + ChalkTurnView.CellCaption(move.Mark) + " · клетка " + (move.Row + 1) + ":" + (move.Column + 1);
        }
        private void OnDisable()
        { cursor.Clear(); cells = Array.Empty<Button>(); play = null; previous = null; next = null; status = null; detail = null; playCaption = null; }
        private void OnDestroy() { cursor.Clear(); }
    }
}
