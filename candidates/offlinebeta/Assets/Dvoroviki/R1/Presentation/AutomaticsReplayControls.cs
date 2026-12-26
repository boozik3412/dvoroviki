#nullable enable
using System;
using Dvoroviki.R1.Client;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    /// <summary>Lifetime is the actual replay UI object; disabled/destroyed views release playback state.</summary>
    public sealed class AutomaticsReplayControls : MonoBehaviour
    {
        private readonly AutomaticsReplayCursor cursor = new AutomaticsReplayCursor();
        private AutomaticsWorkshopView? workshop;
        private Text? clock, details, playLabel;
        private Button? previous, next, play, first, last;
        private Slider? position;
        private long self;
        private Action<AutomaticsReplayFrame>? framePresented;
        public void Configure(R1AutomaticsReplay replay, long selfSeat, AutomaticsWorkshopView? scene,
                              Text timeLabel, Text detailLabel, Button playButton, Button previousButton, Button nextButton,
                              Action<AutomaticsReplayFrame>? onFramePresented = null,
                              Button? firstButton = null, Button? lastButton = null, Slider? positionSlider = null)
        {
            cursor.Load(replay); self = selfSeat; framePresented = onFramePresented; workshop = scene; clock = timeLabel; details = detailLabel;
            play = playButton; previous = previousButton; next = nextButton; playLabel = playButton.GetComponentInChildren<Text>();
            first = firstButton; last = lastButton; position = positionSlider;
            if (position != null) { position.minValue = 0; position.maxValue = replay.Frames.Count - 1; position.wholeNumbers = true; }
            Render();
        }
        public void Toggle()
        { if (cursor.Playing) cursor.Pause(); else cursor.Play(); Render(); }
        public void Previous() { if (cursor.Replay != null) { cursor.Seek(Math.Max(0, cursor.Index - 1)); Render(); } }
        public void Next() { if (cursor.Replay != null) { cursor.Seek(Math.Min(cursor.Replay.Frames.Count - 1, cursor.Index + 1)); Render(); } }
        public void Seek(int index)
        {
            if (cursor.Replay == null || index < 0 || index >= cursor.Replay.Frames.Count) return;
            cursor.Seek(index); Render();
        }
        public void First() { Seek(0); }
        public void Last() { if (cursor.Replay != null) Seek(cursor.Replay.Frames.Count - 1); }
        private void Update() { if (cursor.Advance(Time.unscaledDeltaTime)) Render(); }
        private void LateUpdate()
        {
            if (play == null || previous == null || next == null || cursor.Replay == null) return;
            play.interactable = cursor.Replay.Frames.Count > 1;
            previous.interactable = cursor.Index > 0;
            next.interactable = cursor.Index < cursor.Replay.Frames.Count - 1;
            if (first != null) first.interactable = cursor.Index > 0;
            if (last != null) last.interactable = cursor.Index < cursor.Replay.Frames.Count - 1;
            if (position != null) position.interactable = cursor.Replay.Frames.Count > 1;
        }
        private void Render()
        {
            AutomaticsReplayFrame? frame = cursor.Current;
            if (frame == null) return;
            if (position != null) position.SetValueWithoutNotify(cursor.Index);
            if (workshop != null) workshop.ShowReplayFrame(frame, self);
            framePresented?.Invoke(frame);
            if (clock != null) clock.text = "Серверный тик " + frame.Tick + " · кадр " + (cursor.Index + 1) + "/" + cursor.Replay!.Frames.Count + (cursor.Playing ? " · воспроизведение" : " · пауза");
            if (playLabel != null) playLabel.text = cursor.Playing ? "ПАУЗА" : cursor.Index == cursor.Replay!.Frames.Count - 1 ? "СНАЧАЛА" : "ВОСПРОИЗВЕСТИ";
            if (details != null) details.text = Describe(frame, self);
        }
        public static string Describe(AutomaticsReplayFrame frame, long self)
        {
            var lines = new string[2];
            for (int i = 0; i < 2; i++)
            {
                AutomaticsReplayRobot robot = frame.Robots[i];
                string action = robot.Action == null ? "Начальный снимок" : ActionName(robot.Action) +
                    (robot.SelectedCard >= 0 ? " · выбрана карточка " + (robot.SelectedCard + 1) : " · подходящей карточки нет");
                lines[i] = (i == self ? "ТВОЙ РОБОТ" : "СОПЕРНИК") + " · HP " + robot.Hp + "/12 · E " + robot.Energy + "/6\n" +
                    "Клетка " + (robot.X + 1) + ":" + (robot.Y + 1) + " · " + action +
                    (robot.Action == null ? "" : "\n" + ReasonName(robot.Reason) + "\nВходящий урон " + robot.Damage + " · блок " + robot.Blocked + " · ремонт " + robot.Repair);
            }
            return string.Join("\n\n", lines);
        }
        private static string ActionName(string value) => value switch
        { "move" => "Движение", "impulse" => "Импульс", "shield" => "Щит", "repair" => "Ремонт", "dash" => "Рывок", "wait" => "Ожидание", _ => "Действие сервера" };
        private static string ReasonName(string value) => value switch
        { "selected" => "Выбрана первая подходящая карточка", "no_condition" => "Нет подходящего условия", "out_of_range" => "Соперник вне радиуса", "no_useful_step" => "Нет полезного шага", "insufficient_energy" => "Не хватило энергии", _ => "Дополнительное объяснение этого действия пока не получено" };
        private void OnDisable()
        {
            cursor.Clear(); framePresented = null;
            foreach (Button? button in new[] { play, previous, next, first, last }) if (button != null) button.interactable = false;
            if (position != null) position.interactable = false;
            if (workshop != null) workshop.SetVisible(false);
            workshop = null; clock = null; details = null; playLabel = null;
            play = null; previous = null; next = null; first = null; last = null; position = null;
        }
        private void OnDestroy() { cursor.Clear(); }
    }
}
