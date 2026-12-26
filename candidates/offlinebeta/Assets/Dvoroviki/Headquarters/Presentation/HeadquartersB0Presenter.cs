#nullable enable
using System;

namespace Dvoroviki.Headquarters.Client
{
    public interface IHeadquartersB0Screen
    {
        void Render(HeadquartersB0RenderModel model);
    }

    public sealed class HeadquartersB0RenderModel
    {
        internal HeadquartersB0RenderModel(HeadquartersB0State state, string status, string reaction)
        {
            State = state; Status = status; Reaction = reaction;
        }
        public HeadquartersB0State State { get; }
        public string Status { get; }
        public string Reaction { get; }
        public string Boundary => "INTERNAL / SYNTHETIC";
        public bool CanCare => State.CanCare;
    }

    /// <summary>Maps confirmed controller state to copy; never mutates domain progress.</summary>
    public sealed class HeadquartersB0Presenter : IDisposable
    {
        private readonly HeadquartersB0Controller controller;
        private readonly IHeadquartersB0Screen screen;
        private bool disposed;

        public HeadquartersB0Presenter(HeadquartersB0Controller controller, IHeadquartersB0Screen screen)
        {
            this.controller = controller ?? throw new ArgumentNullException(nameof(controller));
            this.screen = screen ?? throw new ArgumentNullException(nameof(screen));
            controller.Changed += OnChanged;
            OnChanged(controller.State);
        }

        public void Select(SyntheticProfileSlot slot) => controller.SelectProfile(slot);
        public void Care(CareKind kind) => controller.ApplyCare(kind);
        public void CompleteReveal() => controller.CompleteReveal();
        public void Retry()
        {
            if (controller.State.HasPending) controller.RetryPending();
            else controller.Reload();
        }
        public void Pause() => controller.Pause();
        public void Resume() => controller.Resume();
        public void Refresh()
        {
            // Returning from a route reads the selected local state; never retries pending care.
            if (controller.State.Phase == HeadquartersB0Phase.Ready && !controller.State.HasPending)
                controller.Reload();
        }
        public void SetOffline(bool offline) => controller.SetOffline(offline);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true; controller.Changed -= OnChanged;
        }

        private void OnChanged(HeadquartersB0State state)
        {
            if (disposed) return;
            string status;
            switch (state.Phase)
            {
                case HeadquartersB0Phase.Loading: status = "Проверяем локальное сохранение…"; break;
                case HeadquartersB0Phase.Empty: status = "Нет подтверждённого героя. Повторите загрузку."; break;
                case HeadquartersB0Phase.Revealing: status = "Импульс, уровень 1. Знакомство!"; break;
                case HeadquartersB0Phase.Ready:
                    status = state.Failure == HeadquartersFailure.None ? "Сохранено на этом устройстве" :
                        "Предыдущее действие не применено. Можно выбрать новое."; break;
                case HeadquartersB0Phase.Paused: status = "Игра приостановлена"; break;
                default: status = ErrorText(state); break;
            }
            if (state.Offline && state.Phase == HeadquartersB0Phase.Ready)
                status += " · офлайн";
            screen.Render(new HeadquartersB0RenderModel(state, status, ReactionText(state.Cue)));
        }

        private static string ErrorText(HeadquartersB0State state)
        {
            if (state.HasPending) return "Итог действия неизвестен. Сначала перечитать сохранение и повторить то же действие.";
            switch (state.Failure)
            {
                case HeadquartersFailure.CorruptSnapshot:
                case HeadquartersFailure.UnsupportedSchema:
                    return "Сохранение нельзя прочитать. Герой не будет создан повторно.";
                case HeadquartersFailure.AssignmentConflict:
                case HeadquartersFailure.ForeignProfile:
                case HeadquartersFailure.ForeignHero:
                    return "Назначение героя не совпало. Действия заблокированы.";
                case HeadquartersFailure.PastUtcDay:
                case HeadquartersFailure.FutureEvent:
                case HeadquartersFailure.InvalidUtc:
                    return "Проверьте время устройства. Действие не подтверждено.";
                default: return "Не удалось подтвердить локальное сохранение. Повторите загрузку.";
            }
        }

        private static string ReactionText(CareReactionCue? cue)
        {
            if (!cue.HasValue) return string.Empty;
            switch (cue.Value)
            {
                case CareReactionCue.Fed: return "Импульс сыт и доволен";
                case CareReactionCue.Played: return "Импульс радуется игре";
                case CareReactionCue.Cleaned: return "Импульс снова чистый";
                case CareReactionCue.Rested: return "Импульс отдохнул";
                case CareReactionCue.RepeatAcknowledged: return "Действие уже сохранено";
                default: return string.Empty;
            }
        }
    }
}
