using System;
using System.Collections;
using System.IO;
using Dvoroviki.ChalkDuel;
using UnityEngine;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public sealed class ChalkDuelPresenter : MonoBehaviour
    {
        [SerializeField] private ChalkDuelTechnicalView view;
        [SerializeField] private int botDelayFrames = 1;
        private IChalkDuelSaveStore configuredStore;
        private Coroutine botCoroutine;
        private bool botScheduled;
        private bool botRetryRequired;
        private Action returnToHeadquarters;
        public void BindHeadquartersReturn(Action action) => returnToHeadquarters = action ?? throw new ArgumentNullException(nameof(action));

        public ChalkDuelTrainingHost Host { get; private set; }
        public ChalkDuelTechnicalView View => view;
        public bool BotScheduled => botScheduled;
        public bool IsInitialized { get; private set; }

        public void ConfigureStore(IChalkDuelSaveStore store)
        {
            if (store == null) throw new ArgumentNullException(nameof(store));
            if (IsInitialized) throw new InvalidOperationException("The Chalk Duel presenter is already initialized.");
            configuredStore = store;
        }

        public void InitializeNow()
        {
            if (IsInitialized) return;
            if (view == null) view = GetComponent<ChalkDuelTechnicalView>();
            view.Bind(this);
            try
            {
                Host = ChalkDuelTrainingHost.StartOrRestore(
                    configuredStore ?? new PlayerPrefsChalkDuelSaveStore());
            }
            catch (Exception exception)
            {
                view.ShowStartupFailure(exception is InvalidDataException
                    ? "Сохранение дуэли несовместимо или повреждено. Файл сохранён; технический экран заблокирован."
                    : "Ошибка сохранения при запуске. Технический экран заблокирован.");
                Debug.LogError("DV_CHALK save stage=start error=" + exception.GetType().Name);
                return;
            }
            IsInitialized = true;
            botRetryRequired = false;
            view.ShowTechnicalStart(false);
            Render("Выберите клетку и подтвердите ход.");
            Debug.Log(
                "DV_CHALK restore status=" + Host.Status + " mode=" + Host.Session.Mode +
                " round=" + Host.Session.RoundIndex + " history=" + Host.Session.Game.History.Count +
                " rules=" + Game.RuntimeRulesVersion + " bot_policy=" + TeachingBot.RuntimePolicyVersion);
            if (!Host.CanPlay)
            {
                view.ShowBlockedSave(Host.Status);
                Debug.Log("DV_CHALK blocked-save status=" + Host.Status);
                return;
            }
            view.HideBlockedSave();
            Debug.Log("DV_CHALK ready mode=" + Host.Session.Mode + " player=" + Host.Session.PlayerMark +
                " rules=" + Game.RuntimeRulesVersion + " bot_policy=" + TeachingBot.RuntimePolicyVersion);
            LogResultIfNeeded();
            ScheduleBotIfNeeded();
        }

        public void SelectCell(int row, int column)
        {
            if (!EnsurePlayable()) return;
            SessionActionResult result = Host.SelectCell(row, column);
            string feedback = result.Accepted
                ? "Выбрана клетка " + row + "," + column + ". Нажмите «Подтвердить»."
                : MessageFor(result.Code);
            Render(feedback);
            Debug.Log(
                "DV_CHALK select row=" + row + " column=" + column + " code=" + result.Code +
                " history=" + Host.Session.Game.History.Count);
        }

        public void ConfirmSelection()
        {
            if (!EnsurePlayable()) return;
            if (botRetryRequired)
            {
                RunPendingBotNow();
                return;
            }
            SessionActionResult result;
            try
            {
                result = Host.ConfirmSelection();
            }
            catch (Exception exception)
            {
                HandleSaveFailure("confirm", exception);
                return;
            }
            if (!result.Accepted)
            {
                Render(MessageFor(result.Code));
                Debug.Log("DV_CHALK confirm code=" + result.Code + " history=" + Host.Session.Game.History.Count);
                return;
            }
            Debug.Log("DV_CHALK save stage=player history=" + Host.Session.Game.History.Count);
            Debug.Log("DV_CHALK confirm code=Accepted history=" + Host.Session.Game.History.Count);
            Render("Ход сохранён.");
            LogResultIfNeeded();
            ScheduleBotIfNeeded();
        }

        public void RunPendingBotNow()
        {
            if (!EnsurePlayable()) return;
            if (botCoroutine != null)
            {
                StopCoroutine(botCoroutine);
                botCoroutine = null;
            }
            botScheduled = false;
            SessionActionResult result;
            try
            {
                result = Host.ApplyBotTurn();
            }
            catch (Exception exception)
            {
                botRetryRequired = true;
                HandleSaveFailure("bot", exception);
                return;
            }
            botRetryRequired = false;
            Render(result.Accepted ? "Ход бота сохранён." : MessageFor(result.Code));
            Debug.Log("DV_CHALK bot code=" + result.Code + " history=" + Host.Session.Game.History.Count);
            if (result.Accepted) Debug.Log("DV_CHALK save stage=bot history=" + Host.Session.Game.History.Count);
            LogResultIfNeeded();
        }

        public void StartMode(GameMode mode)
        {
            if (!EnsurePlayable()) return;
            try
            {
                Host.StartNextRound(mode);
            }
            catch (Exception exception)
            {
                HandleSaveFailure("new-round", exception);
                return;
            }
            botRetryRequired = false;
            Render("Новый режим сохранён.");
            Debug.Log(
                "DV_CHALK save stage=new-round mode=" + mode + " round=" + Host.Session.RoundIndex);
            ScheduleBotIfNeeded();
        }

        public void RepeatRound()
        {
            if (!EnsurePlayable()) return;
            StartMode(Host.Session.Mode);
        }

        public void RepeatExplanation()
        {
            if (!EnsurePlayable()) return;
            view.SetFeedback("Клетка → подтвердить.\nЗатем ход бота.");
        }

        public void RequestExit()
        {
            if (!EnsurePlayable()) return;
            bool unfinished = Host.Session.Game.Outcome == GameOutcome.InProgress &&
                Host.Session.Game.History.Count > 0;
            if (unfinished) view.ShowExitConfirmation(true);
            else if (returnToHeadquarters != null) returnToHeadquarters();
            else view.ShowTechnicalStart(true);
        }

        public void ConfirmExit()
        {
            if (!EnsurePlayable()) return;
            if (returnToHeadquarters != null) returnToHeadquarters();
            else view.ShowTechnicalStart(true);
        }

        public void CancelExit()
        {
            view.ShowExitConfirmation(false);
        }

        public void ContinueTechnical()
        {
            if (!EnsurePlayable()) return;
            view.ShowTechnicalStart(false);
            Render("Техническая тренировка восстановлена.");
        }

        public void ResetBlockedSave()
        {
            if (!IsInitialized || Host == null || Host.CanPlay) return;
            try
            {
                Host.ResetCorruptSave();
            }
            catch (Exception exception)
            {
                view.ShowBlockedSave(Host.Status, "Не удалось начать заново: ошибка сохранения. Повторите действие.");
                Debug.LogError("DV_CHALK save stage=reset error=" + exception.GetType().Name);
                return;
            }
            botRetryRequired = false;
            view.HideBlockedSave();
            Render("Новое сохранение создано. Выберите клетку и подтвердите ход.");
            Debug.Log("DV_CHALK save stage=reset history=" + Host.Session.Game.History.Count);
            Debug.Log("DV_CHALK ready mode=" + Host.Session.Mode + " player=" + Host.Session.PlayerMark +
                " rules=" + Game.RuntimeRulesVersion + " bot_policy=" + TeachingBot.RuntimePolicyVersion);
            ScheduleBotIfNeeded();
        }

        public void ResolveSaveBlock()
        {
            if (!IsInitialized)
            {
                InitializeNow();
                return;
            }
            if (!Host.ReconciliationRequired)
            {
                ResetBlockedSave();
                return;
            }
            try
            {
                if (!Host.ReconcilePendingSave())
                {
                    ShowPendingSaveBlock("Сохранение пока не удалось сверить. Повторите проверку.");
                    return;
                }
            }
            catch (Exception exception)
            {
                ShowPendingSaveBlock("Сохранение пока недоступно. Повторите проверку.");
                Debug.LogError("DV_CHALK save stage=reconcile error=" + exception.GetType().Name);
                return;
            }
            botRetryRequired = false;
            view.HideBlockedSave();
            Render("Сохранение проверено. Продолжайте тренировку.");
            ScheduleBotIfNeeded();
        }

        private void Awake()
        {
            Screen.orientation = ScreenOrientation.Portrait;
            if (view == null) view = GetComponent<ChalkDuelTechnicalView>();
            if (view != null) view.Bind(this);
        }

        private void Start()
        {
            InitializeNow();
        }

        private void OnDisable()
        {
            if (botCoroutine != null) StopCoroutine(botCoroutine);
            botCoroutine = null;
            botScheduled = false;
        }

        private void ScheduleBotIfNeeded()
        {
            if (!IsInitialized || botRetryRequired || botScheduled ||
                Host.Session.Phase != TrainingPhase.BotTurnPending) return;
            botScheduled = true;
            if (Application.isPlaying) botCoroutine = StartCoroutine(BotTurnAfterDelay());
        }

        private IEnumerator BotTurnAfterDelay()
        {
            int frames = Mathf.Max(1, botDelayFrames);
            for (int index = 0; index < frames; index++) yield return null;
            botCoroutine = null;
            RunPendingBotNow();
        }

        private void Render(string feedback)
        {
            view.Render(Host.Session, feedback, botRetryRequired);
        }

        private void HandleSaveFailure(string stage, Exception exception)
        {
            string message = Host != null && Host.ReconciliationRequired
                ? "Итог хода неизвестен.\nПроверьте запись."
                : "Ошибка сохранения.\nХод не применён.";
            Render(message);
            view.SetFeedback(message);
            if (Host != null && Host.ReconciliationRequired) ShowPendingSaveBlock(message);
            Debug.LogError("DV_CHALK save stage=" + stage + " error=" + exception.GetType().Name);
        }

        private void ShowPendingSaveBlock(string message)
        {
            view.ShowBlockedSave(Host.Status, message);
            UnityEngine.UI.Text label = view.ResetSaveButton.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (label != null) label.text = "Проверить сохранение";
        }

        private bool EnsurePlayable()
        {
            if (!IsInitialized || Host == null) return false;
            if (Host.CanPlay) return true;
            if (Host.ReconciliationRequired)
                ShowPendingSaveBlock("Итог хода неизвестен.\nПроверьте запись.");
            else view.ShowBlockedSave(Host.Status);
            return false;
        }

        private void LogResultIfNeeded()
        {
            if (Host.Session.Game.Outcome == GameOutcome.InProgress) return;
            Debug.Log(
                "DV_CHALK result outcome=" + Host.Session.Game.Outcome +
                " reaction=" + Host.Session.Reaction +
                " winning=" + Host.Session.Game.WinningLine.Count);
        }

        private static string MessageFor(SessionActionCode code)
        {
            return code switch
            {
                SessionActionCode.NoSelection => "Сначала выберите клетку.",
                SessionActionCode.NotPlayerTurn => "Сейчас ход бота. Дождитесь ответа.",
                SessionActionCode.OutOfBounds => "Клетка находится вне поля.",
                SessionActionCode.Occupied => "Эта клетка уже занята.",
                SessionActionCode.GameFinished => "Раунд завершён. Нажмите «Ещё раз».",
                SessionActionCode.BotMoveUnavailable => "Ход бота сейчас недоступен.",
                SessionActionCode.HostNotReady => "Сохранение недоступно. Начните заново после исправления.",
                _ => string.Empty
            };
        }
    }
}
