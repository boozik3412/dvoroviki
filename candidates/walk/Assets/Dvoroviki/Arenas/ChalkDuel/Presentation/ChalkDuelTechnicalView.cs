using System;
using System.Collections.Generic;
using System.Globalization;
using Dvoroviki.ChalkDuel;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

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
        private Button homeButton;
        private ScrollRect gameScroll;
        private RectTransform gameViewport;
        public void ConfigureTextScale(float scale) => currentTextScale = Mathf.Clamp(scale, 1, 1.5f);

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
            BuildPrototypePresentation();
        }

        public void Render(ChalkDuelTrainingSession session, string feedback, bool botRetryRequired)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            currentSession = session;
            EnsureBoard(session.Game.Size);
            statusText.text = BuildStatus(session);
            selectionText.text = session.SelectedCell.HasValue
                ? "Выбрана клетка " + (session.SelectedCell.Value.Row + 1) + "," + (session.SelectedCell.Value.Column + 1)
                : "Клетка не выбрана";
            reactionText.text = ReactionCopy(session.Reaction);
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
            // Fixed 48-point cells and actual 150% text are retained; short screens scroll.
            float logicalHeight = safeArea.height * ChalkDuelLayout.ReferenceWidth / screenSize.x;
            float needed = currentTextScale > 1.25f ? 1200 : 980;
            float contentHeight = Mathf.Max(logicalHeight, needed);
            Rect contentSafe = new Rect(safeArea.x, 0, safeArea.width, contentHeight * screenSize.x / ChalkDuelLayout.ReferenceWidth);
            CurrentLayout = ChalkDuelLayout.Calculate(new Vector2(screenSize.x, contentSafe.height), contentSafe, boardSize, currentTextScale);
            safeAreaRoot.anchorMin = new Vector2(safeArea.xMin / screenSize.x, safeArea.yMin / screenSize.y);
            safeAreaRoot.anchorMax = new Vector2(safeArea.xMax / screenSize.x, safeArea.yMax / screenSize.y);
            safeAreaRoot.offsetMin = Vector2.zero;
            safeAreaRoot.offsetMax = Vector2.zero;
            if (gameViewport != null)
            {
                gameViewport.anchorMin = Vector2.zero; gameViewport.anchorMax = Vector2.one;
                gameViewport.offsetMin = Vector2.zero; gameViewport.offsetMax = Vector2.zero;
                RectTransform content = (RectTransform)gamePanel.transform;
                float previous = content.anchoredPosition.y;
                content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(.5f, 1);
                content.sizeDelta = new Vector2(0, contentHeight); content.anchoredPosition = new Vector2(0, Mathf.Clamp(previous, 0, contentHeight - logicalHeight));
            }
            Rect title = CurrentLayout.TitleRect;
            SetTopRect(titleText.rectTransform, new Rect(title.x + 58, title.y, title.width - 58, title.height), CurrentLayout.SafeRect);
            if (homeButton != null) SetTopRect((RectTransform)homeButton.transform, new Rect(title.x, title.yMax - 52, 52, 52), CurrentLayout.SafeRect);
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
            titleText.text = "Меловая дуэль";
            trainingText.text = "Тренировка с ботом";
            technicalStartText.text = "Тренировка сохранена. Можно продолжить.";
            foreach (Text label in exitConfirmPanel.GetComponentsInChildren<Text>(true))
                if (label.name == "ExitPrompt") label.text = "Закончить тренировку? Прогресс сохранён.";
            SetButtonLabel(confirmExitButton, "В штаб"); SetButtonLabel(cancelExitButton, "Продолжить");
            SetButtonLabel(tutorialModeButton, "Обучение 3×3 —\nтри в ряд");
            SetButtonLabel(mainModeButton, "Основной 5×5 —\nчетыре в ряд");
            SetButtonLabel(repeatExplanationButton, "Повторить\nобъяснение");
            if (currentSession != null)
            {
                bool large = metrics.TextScale >= ChalkDuelLayout.LargeTextScale - 0.01f;
                statusText.text = large
                    ? "Знак: " + currentSession.PlayerMark + " · Ход: " + ShortTurn(currentSession.Phase)
                    : BuildStatus(currentSession);
                reactionText.text = ReactionCopy(currentSession.Reaction);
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
                HeroReactionCue.Celebrate => "Победа! Отличный ход.",
                HeroReactionCue.Encourage => "Хорошая попытка! Попробуем ещё раз.",
                HeroReactionCue.Draw => "Ничья — отличный матч.",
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

        private void BuildPrototypePresentation()
        {
            var viewport = new GameObject("DuelViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewport.transform.SetParent(safeAreaRoot, false); viewport.transform.SetAsFirstSibling();
            gameViewport = viewport.GetComponent<RectTransform>();
            viewport.GetComponent<Image>().color = new Color32(12, 33, 63, 255);
            gamePanel.transform.SetParent(viewport.transform, false);
            gameScroll = viewport.GetComponent<ScrollRect>(); gameScroll.viewport = gameViewport;
            gameScroll.content = (RectTransform)gamePanel.transform; gameScroll.horizontal = false;
            gameScroll.movementType = ScrollRect.MovementType.Clamped; gameScroll.scrollSensitivity = 35;
            homeButton = Instantiate(exitButton, gamePanel.transform); homeButton.name = "ReturnToHQ";
            SetButtonLabel(homeButton, "←"); BindButton(homeButton, () => presenter.RequestExit());
            Texture2D texture = Resources.Load<Texture2D>("UiMvpPrototype/skin-blue");
            if (texture != null)
            {
                Sprite skin = Sprite.Create(texture, new Rect(texture.width * .273f, 0, texture.width * .454f, texture.height), new Vector2(.5f, .5f));
                foreach (Button button in GetComponentsInChildren<Button>(true))
                { Image image = button.GetComponent<Image>(); if (image != null) { image.sprite = skin; image.color = Color.white; } }
            }
        }

        private void Update()
        {
            if (presenter == null) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            { if (exitConfirmationVisible) presenter.CancelExit(); else presenter.RequestExit(); }
            if (!Input.GetKeyDown(KeyCode.Tab) || EventSystem.current == null) return;
            Transform scope = blockedSaveVisible ? blockedSavePanel.transform : exitConfirmationVisible ? exitConfirmPanel.transform : gamePanel.transform;
            var options = new List<Button>();
            foreach (Button button in scope.GetComponentsInChildren<Button>(false)) if (button.IsInteractable()) options.Add(button);
            if (options.Count == 0) return;
            int index = options.FindIndex(x => x.gameObject == EventSystem.current.currentSelectedGameObject);
            index = (index + (Input.GetKey(KeyCode.LeftShift) ? -1 : 1) + options.Count) % options.Count;
            EventSystem.current.SetSelectedGameObject(options[index].gameObject);
            if (scope == gamePanel.transform && gameScroll != null)
            {
                Vector3[] corners = new Vector3[4]; ((RectTransform)options[index].transform).GetWorldCorners(corners);
                float top = -gameScroll.content.InverseTransformPoint(corners[1]).y;
                gameScroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(top - 8, 0, Mathf.Max(0, gameScroll.content.rect.height - gameViewport.rect.height)));
            }
        }
    }
}
