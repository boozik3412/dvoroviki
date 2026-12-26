using System;
using System.Collections.Generic;
using System.Globalization;
using Dvoroviki.ChalkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public sealed class ChalkDuelTechnicalView : MonoBehaviour
    {
        [SerializeField] private RectTransform safeAreaRoot;
        [SerializeField] private GameObject gamePanel;
        [SerializeField] private CanvasGroup gameInteractionGroup;
        [SerializeField] private Text titleText;
        [SerializeField] private RectTransform modeRow;
        [SerializeField] private Button tutorialModeButton;
        [SerializeField] private Button mainModeButton;
        [SerializeField] private Text trainingText;
        [SerializeField] private Text statusText;
        [SerializeField] private RectTransform reactionPanel;
        [SerializeField] private Text reactionText;
        [SerializeField] private RectTransform gridRoot;
        [SerializeField] private GridLayoutGroup gridLayout;
        [SerializeField] private ChalkDuelCellView cellTemplate;
        [SerializeField] private Text selectionText;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Text confirmButtonText;
        [SerializeField] private Text feedbackText;
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private Text resultText;
        [SerializeField] private RectTransform bottomControls;
        [SerializeField] private Button repeatExplanationButton;
        [SerializeField] private Button repeatButton;
        [SerializeField] private Button exitButton;
        [SerializeField] private GameObject exitConfirmPanel;
        [SerializeField] private Button confirmExitButton;
        [SerializeField] private Button cancelExitButton;
        [SerializeField] private GameObject blockedSavePanel;
        [SerializeField] private Text blockedSaveText;
        [SerializeField] private Button resetSaveButton;
        [SerializeField] private GameObject technicalStartPanel;
        [SerializeField] private Text technicalStartText;
        [SerializeField] private Button continueButton;

        private readonly List<ChalkDuelCellView> cells = new List<ChalkDuelCellView>();
        private ChalkDuelPresenter presenter;
        private int currentBoardSize;
        private float currentTextScale = 1f;
        private bool callbacksBound;
        private int minimumRenderedFontSize;
        private ChalkDuelTrainingSession currentSession;
        private bool exitConfirmationVisible;
        private bool blockedSaveVisible;

        public Text TitleText => titleText;
        public Text TrainingText => trainingText;
        public Text StatusText => statusText;
        public Text SelectionText => selectionText;
        public Text FeedbackText => feedbackText;
        public Text ReactionText => reactionText;
        public Text ResultText => resultText;
        public Text TechnicalStartText => technicalStartText;
        public Button TutorialModeButton => tutorialModeButton;
        public Button MainModeButton => mainModeButton;
        public Button ConfirmButton => confirmButton;
        public Button RepeatExplanationButton => repeatExplanationButton;
        public Button RepeatButton => repeatButton;
        public Button ExitButton => exitButton;
        public Button ConfirmExitButton => confirmExitButton;
        public Button CancelExitButton => cancelExitButton;
        public Button ResetSaveButton => resetSaveButton;
        public Button ContinueButton => continueButton;
        public GameObject GamePanel => gamePanel;
        public GameObject ResultPanel => resultPanel;
        public GameObject ExitConfirmPanel => exitConfirmPanel;
        public GameObject BlockedSavePanel => blockedSavePanel;
        public GameObject TechnicalStartPanel => technicalStartPanel;
        public Text BlockedSaveText => blockedSaveText;
        public IReadOnlyList<ChalkDuelCellView> Cells => cells.AsReadOnly();
        public ChalkDuelLayoutMetrics CurrentLayout { get; private set; }
        public int MinimumRenderedFontSize => minimumRenderedFontSize;
        public bool GameInteractionEnabled => gameInteractionGroup != null &&
            gameInteractionGroup.interactable && gameInteractionGroup.blocksRaycasts;

        public int WinningCellCount
        {
            get
            {
                int count = 0;
                foreach (ChalkDuelCellView cell in cells)
                    if (cell.IsWinning) count++;
                return count;
            }
        }

        public void Bind(ChalkDuelPresenter value)
        {
            presenter = value ?? throw new ArgumentNullException(nameof(value));
            if (callbacksBound) return;
            callbacksBound = true;
            BindButton(tutorialModeButton, () => presenter.StartMode(GameMode.Tutorial));
            BindButton(mainModeButton, () => presenter.StartMode(GameMode.Main));
            BindButton(confirmButton, presenter.ConfirmSelection);
            BindButton(repeatExplanationButton, presenter.RepeatExplanation);
            BindButton(repeatButton, presenter.RepeatRound);
            BindButton(exitButton, presenter.RequestExit);
            BindButton(confirmExitButton, presenter.ConfirmExit);
            BindButton(cancelExitButton, presenter.CancelExit);
            BindButton(resetSaveButton, presenter.ResolveSaveBlock);
            BindButton(continueButton, presenter.ContinueTechnical);
        }

        public void Render(ChalkDuelTrainingSession session, string feedback, bool botRetryRequired)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            currentSession = session;
            EnsureBoard(session.Game.Size);
            statusText.text = BuildStatus(session);
            selectionText.text = session.SelectedCell.HasValue
                ? "Выбрана клетка " + session.SelectedCell.Value.Row + "," + session.SelectedCell.Value.Column
                : "Клетка не выбрана";
            reactionText.text = "TECH HERO CUE: " + session.Reaction + "\n" + ReactionCopy(session.Reaction);
            feedbackText.text = string.IsNullOrWhiteSpace(feedback) ? ExplanationCopy : feedback;
            bool finished = session.Game.Outcome != GameOutcome.InProgress;
            resultPanel.SetActive(finished);
            repeatButton.gameObject.SetActive(finished);
            resultText.text = finished ? ResultTextFor(session.Game.Outcome, session.PlayerMark) : string.Empty;
            confirmButtonText.text = botRetryRequired ? "Повторить ход бота" : "Подтвердить";
            confirmButton.interactable = botRetryRequired ||
                (session.Phase == TrainingPhase.PlayerTurn && session.SelectedCell.HasValue);

            for (int row = 0; row < session.Game.Size; row++)
            {
                for (int column = 0; column < session.Game.Size; column++)
                {
                    Mark mark = session.Game.GetCell(row, column);
                    bool selected = session.SelectedCell.HasValue &&
                        session.SelectedCell.Value.Row == row && session.SelectedCell.Value.Column == column;
                    GetCell(row, column).Render(mark, selected, IsWinningCell(session.Game, row, column));
                }
            }
            Vector2 runtimeScreen = new Vector2(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
            Rect runtimeSafe = Screen.safeArea.width > 0f && Screen.safeArea.height > 0f
                ? Screen.safeArea
                : new Rect(0f, 0f, runtimeScreen.x, runtimeScreen.y);
            if (runtimeScreen.y < runtimeScreen.x)
            {
                runtimeScreen = new Vector2(390f, 844f);
                runtimeSafe = new Rect(0f, 0f, runtimeScreen.x, runtimeScreen.y);
            }
            ApplyLayoutForViewport(runtimeScreen, runtimeSafe, currentTextScale);
        }

        public void ShowStartupFailure(string message)
        {
            EnsureBoard(3);
            feedbackText.text = message;
            confirmButton.interactable = false;
            resultPanel.SetActive(false);
            repeatButton.gameObject.SetActive(false);
            blockedSaveText.text = message;
            SetButtonLabel(resetSaveButton, "Повторить запуск");
            resetSaveButton.gameObject.SetActive(true);
            resetSaveButton.interactable = true;
            blockedSaveVisible = true;
            blockedSavePanel.SetActive(true);
            UpdateGameInteraction();
        }

        public void ShowBlockedSave(TrainingHostStatus status, string failureMessage = null)
        {
            exitConfirmationVisible = false;
            exitConfirmPanel.SetActive(false);
            blockedSaveVisible = true;
            blockedSavePanel.SetActive(true);
            SetButtonLabel(resetSaveButton, "Начать заново");
            resetSaveButton.gameObject.SetActive(true);
            resetSaveButton.interactable = true;
            blockedSaveText.text = string.IsNullOrWhiteSpace(failureMessage)
                ? status == TrainingHostStatus.UnsupportedVersion
                    ? "Версия сохранения не поддерживается. Начните заново, чтобы открыть техническую тренировку."
                    : "Сохранение повреждено. Начните заново, чтобы открыть техническую тренировку."
                : failureMessage;
            UpdateGameInteraction();
        }

        public void HideBlockedSave()
        {
            blockedSaveVisible = false;
            blockedSavePanel.SetActive(false);
            resetSaveButton.gameObject.SetActive(true);
            UpdateGameInteraction();
        }

        public void ShowExitConfirmation(bool visible)
        {
            if (visible && blockedSaveVisible) return;
            exitConfirmationVisible = visible;
            exitConfirmPanel.SetActive(visible);
            UpdateGameInteraction();
            Canvas.ForceUpdateCanvases();
        }

        public void ShowTechnicalStart(bool visible)
        {
            technicalStartPanel.SetActive(visible);
            gamePanel.SetActive(!visible);
            exitConfirmationVisible = false;
            exitConfirmPanel.SetActive(false);
            UpdateGameInteraction();
        }

        public void SetFeedback(string message)
        {
            feedbackText.text = message;
            resultPanel.SetActive(false);
        }

        public ChalkDuelCellView GetCell(int row, int column)
        {
            foreach (ChalkDuelCellView cell in cells)
                if (cell.Row == row && cell.Column == column) return cell;
            throw new ArgumentOutOfRangeException(nameof(row), "Cell is not present in the current board.");
        }

        public ChalkDuelLayoutMetrics ApplyLayoutForViewport(Vector2 screenSize, Rect safeArea, float textScale)
        {
            currentTextScale = Mathf.Clamp(textScale, 1f, ChalkDuelLayout.LargeTextScale);
            int boardSize = currentBoardSize == 0 ? 3 : currentBoardSize;
            CurrentLayout = ChalkDuelLayout.Calculate(screenSize, safeArea, boardSize, currentTextScale);
            safeAreaRoot.anchorMin = new Vector2(safeArea.xMin / screenSize.x, safeArea.yMin / screenSize.y);
            safeAreaRoot.anchorMax = new Vector2(safeArea.xMax / screenSize.x, safeArea.yMax / screenSize.y);
            safeAreaRoot.offsetMin = Vector2.zero;
            safeAreaRoot.offsetMax = Vector2.zero;
            SetTopRect(titleText.rectTransform, CurrentLayout.TitleRect, CurrentLayout.SafeRect);
            SetTopRect(modeRow, CurrentLayout.ModeRect, CurrentLayout.SafeRect);
            SetTopRect(statusText.rectTransform, CurrentLayout.StatusRect, CurrentLayout.SafeRect);
            SetTopRect(reactionPanel, CurrentLayout.ReactionRect, CurrentLayout.SafeRect);
            SetTopRect(gridRoot, CurrentLayout.GridRect, CurrentLayout.SafeRect);
            SetTopRect(selectionText.rectTransform, CurrentLayout.SelectionRect, CurrentLayout.SafeRect);
            SetTopRect((RectTransform)confirmButton.transform, CurrentLayout.ConfirmRect, CurrentLayout.SafeRect);
            SetTopRect(feedbackText.rectTransform, CurrentLayout.ResultRect, CurrentLayout.SafeRect);
            SetTopRect((RectTransform)resultPanel.transform, CurrentLayout.ResultRect, CurrentLayout.SafeRect);
            SetTopRect(bottomControls, CurrentLayout.ControlsRect, CurrentLayout.SafeRect);
            gridLayout.cellSize = new Vector2(CurrentLayout.CellSize, CurrentLayout.CellSize);
            gridLayout.spacing = new Vector2(ChalkDuelLayout.CellSpacing, ChalkDuelLayout.CellSpacing);
            ApplyFontScale(CurrentLayout);
            Canvas.ForceUpdateCanvases();
            Debug.Log(
                "DV_CHALK layout screen=" + Mathf.RoundToInt(screenSize.x) + "x" + Mathf.RoundToInt(screenSize.y) +
                " board=" + boardSize + " cell=" + CurrentLayout.CellSize.ToString("0.##") +
                " textScale=" + CurrentLayout.TextScale.ToString("0.##") + " fits=" + CurrentLayout.Fits +
                " actual_screen=" + Screen.width + "x" + Screen.height +
                " safe_px=" + BoundsText(Screen.safeArea.xMin, Screen.height - Screen.safeArea.yMax,
                    Screen.safeArea.xMax, Screen.height - Screen.safeArea.yMin) +
                " units=px origin=top-left adb=identity");
            LogInputSnapshot();
            return CurrentLayout;
        }

        private void LogInputSnapshot()
        {
            Canvas.ForceUpdateCanvases();
            string context = blockedSaveVisible ? "blocked-save" : exitConfirmationVisible ? "exit-confirm"
                : technicalStartPanel.activeSelf ? "technical-start" : "game";
            Transform inputRoot = blockedSaveVisible ? blockedSavePanel.transform
                : exitConfirmationVisible ? exitConfirmPanel.transform
                : technicalStartPanel.activeSelf ? technicalStartPanel.transform : gamePanel.transform;
            Debug.Log("DV_CHALK input context=" + context);
            foreach (ChalkDuelCellView cell in cells) LogActualBounds(cell.Button, context, inputRoot);
            foreach (Button button in new[] { confirmButton, tutorialModeButton, mainModeButton,
                repeatExplanationButton, repeatButton, exitButton, confirmExitButton, cancelExitButton,
                resetSaveButton, continueButton })
                LogActualBounds(button, context, inputRoot);
        }

        private void LogActualBounds(Button button, string context, Transform inputRoot)
        {
            Canvas canvas = GetComponent<Canvas>();
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            ((RectTransform)button.transform).GetWorldCorners(corners);
            Vector2 minimum = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 maximum = minimum;
            for (int index = 1; index < corners.Length; index++)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corners[index]);
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }
            Debug.Log("DV_CHALK bounds name=" + button.name + " rect=" +
                BoundsText(minimum.x, Screen.height - maximum.y, maximum.x, Screen.height - minimum.y) +
                " units=px origin=top-left adb=identity active=" + button.gameObject.activeInHierarchy +
                " interactable=" + button.IsInteractable() + " context=" + context +
                " actionable=" + (button.gameObject.activeInHierarchy && button.IsInteractable() && button.transform.IsChildOf(inputRoot)));
        }

        private static string BoundsText(float left, float top, float right, float bottom)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.##},{1:0.##},{2:0.##},{3:0.##}",
                left, top, right, bottom);
        }

        public static string ResultTextFor(GameOutcome outcome, Mark playerMark)
        {
            if (outcome == GameOutcome.Draw) return "Ничья";
            Mark winner = outcome == GameOutcome.XWins ? Mark.X : outcome == GameOutcome.OWins ? Mark.O : Mark.Empty;
            if (winner == Mark.Empty) return string.Empty;
            return winner == playerMark ? "Победа" : "Поражение";
        }

        private const string ExplanationCopy = "Как играть: выберите клетку, затем нажмите «Подтвердить». После сохранения ходит бот.";

        private void EnsureBoard(int size)
        {
            if (currentBoardSize == size && cells.Count == size * size) return;
            for (int index = cells.Count - 1; index >= 0; index--)
            {
                if (Application.isPlaying) Destroy(cells[index].gameObject);
                else DestroyImmediate(cells[index].gameObject);
            }
            cells.Clear();
            currentBoardSize = size;
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.constraintCount = size;
            for (int row = 0; row < size; row++)
            {
                for (int column = 0; column < size; column++)
                {
                    ChalkDuelCellView cell = Instantiate(cellTemplate, gridRoot);
                    cell.name = "Cell_" + row + "_" + column;
                    cell.Bind(presenter, row, column);
                    cell.gameObject.SetActive(true);
                    cells.Add(cell);
                }
            }
        }

        private void ApplyFontScale(ChalkDuelLayoutMetrics metrics)
        {
            titleText.text = "INTERNAL / TECHNICAL —\nМеловая дуэль";
            SetButtonLabel(tutorialModeButton, "Обучение 3×3 —\nтри в ряд");
            SetButtonLabel(mainModeButton, "Основной 5×5 —\nчетыре в ряд");
            SetButtonLabel(repeatExplanationButton, "Повторить\nобъяснение");
            if (currentSession != null)
            {
                bool large = metrics.TextScale >= ChalkDuelLayout.LargeTextScale - 0.01f;
                statusText.text = large
                    ? "Знак: " + currentSession.PlayerMark + " · Ход: " + ShortTurn(currentSession.Phase)
                    : BuildStatus(currentSession);
                reactionText.text = large
                    ? "TECH HERO CUE: " + currentSession.Reaction
                    : "TECH HERO CUE: " + currentSession.Reaction + "\n" + ReactionCopy(currentSession.Reaction);
            }
            Text[] allTexts = GetComponentsInChildren<Text>(true);
            minimumRenderedFontSize = int.MaxValue;
            foreach (Text text in allTexts)
            {
                bool isTitle = text == titleText;
                bool isCell = text.GetComponentInParent<ChalkDuelCellView>() != null;
                text.fontSize = isTitle ? metrics.TitleFontSize : isCell
                    ? Mathf.RoundToInt(24f * metrics.TextScale)
                    : metrics.BodyFontSize;
                minimumRenderedFontSize = Mathf.Min(minimumRenderedFontSize, text.fontSize);
            }
            if (minimumRenderedFontSize == int.MaxValue) minimumRenderedFontSize = 0;
        }

        private static string BuildStatus(ChalkDuelTrainingSession session)
        {
            string mode = session.Mode == GameMode.Tutorial
                ? "Обучение 3×3 — три в ряд"
                : "Основной 5×5 — четыре в ряд";
            return mode + "\nЗнак игрока: " + session.PlayerMark + " · Ход: " + ShortTurn(session.Phase);
        }

        private static string ShortTurn(TrainingPhase phase)
        {
            return phase == TrainingPhase.BotTurnPending ? "бот" : phase == TrainingPhase.Finished ? "итог" : "игрок";
        }

        private static string ReactionCopy(HeroReactionCue cue)
        {
            return cue switch
            {
                HeroReactionCue.Welcome => "Выберите клетку и подтвердите ход.",
                HeroReactionCue.Thinking => "Бот обдумывает ответ.",
                HeroReactionCue.Celebrate => "Техническая реакция: победа игрока.",
                HeroReactionCue.Encourage => "Техническая реакция: попробуем ещё раз.",
                HeroReactionCue.Draw => "Техническая реакция: ничья.",
                _ => string.Empty
            };
        }

        private static bool IsWinningCell(Game game, int row, int column)
        {
            foreach (Cell cell in game.WinningLine)
                if (cell.Row == row && cell.Column == column) return true;
            return false;
        }

        private static void BindButton(Button button, UnityEngine.Events.UnityAction action)
        {
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(action);
        }

        private static void SetButtonLabel(Button button, string value)
        {
            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null) label.text = value;
        }

        private static void SetTopRect(RectTransform target, Rect desired, Rect safe)
        {
            target.anchorMin = new Vector2(0.5f, 1f);
            target.anchorMax = new Vector2(0.5f, 1f);
            target.pivot = new Vector2(0.5f, 1f);
            target.sizeDelta = desired.size;
            target.anchoredPosition = new Vector2(desired.center.x - safe.center.x, -(safe.yMax - desired.yMax));
        }

        private void UpdateGameInteraction()
        {
            if (gameInteractionGroup == null) return;
            bool enabled = gamePanel.activeSelf && !exitConfirmationVisible && !blockedSaveVisible;
            gameInteractionGroup.interactable = enabled;
            gameInteractionGroup.blocksRaycasts = enabled;
            LogInputSnapshot();
        }
    }
}
