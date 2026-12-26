#nullable enable
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.StoriesPuzzles.Client
{
    public enum StoriesPuzzlesScreen
        { Closed, StoryCatalog, StoryPages, StoryFactual, StoryPersonal, PuzzleCatalog, Puzzle, StoryResult }

    /// <summary>Internal synthetic reader/puzzle overlay; never awards server or domain progress.</summary>
    public sealed class StoriesPuzzlesPanel : MonoBehaviour
    {
        private StoryPuzzleSession? session;
        private Action? onClose;
        private Action? onArena;
        private Canvas? canvas;
        private CanvasScaler? scaler;
        private Image? backdrop;
        private Image? card;
        private Text? header;
        private Text? warning;
        private Button? closeButton;
        private GameObject? storyCatalogGroup, pagesGroup, factualGroup, personalGroup;
        private GameObject? catalogGroup, puzzleGroup;
        private ScrollRect? pageScroll, explanationScroll, puzzleFeedbackScroll;
        private Text? pageText, factualPrompt, explanationText, personalPrompt, personalNotice;
        private Text? boardText, commandText, puzzleFeedback;
        private InputField? personalInput;
        private Button? storyCatalogBack, pagePrev, pageNext, factualBack, factualContinue;
        private Button? skipPersonal, finishPersonal;
        private readonly Button[] storyButtons = new Button[3];
        private readonly Button[] factualOptions = new Button[3];
        private readonly Button[] catalogButtons = new Button[6];
        private readonly Button[] commandButtons = new Button[4];
        private readonly Button[] actionButtons = new Button[3];
        private readonly Button[] helpButtons = new Button[3];
        private Button? catalogBack, backToCatalog, toArena;
        private StoriesPuzzlesLayout? layout;
        private StoriesPuzzlesScreen screen;
        private string explanation = "Выбери ответ — появится объяснение из истории.";
        private string feedback = "Доведи Импульса от старта до цели: от 1 до 12 команд.";
        private readonly Dictionary<GameObject, ScrollRect> bodyScrolls = new Dictionary<GameObject, ScrollRect>();
        private readonly Text[] mapCells = new Text[16];
        private GameObject? resultGroup;
        private Text? storyResult;
        private Button? resultBack;
        private int renderedPage = -1;
        private string renderedStory = string.Empty;
        private bool factualCorrect;

        public StoriesPuzzlesScreen Screen => screen;
        public bool IsOpen => screen != StoriesPuzzlesScreen.Closed;
        public bool LayoutFits => layout != null && layout.Fits;
        public StoryPuzzleSession Session => session ?? throw new InvalidOperationException("Reader is not configured.");

        public void Configure(StoryPuzzleContent content, string ownedRoot, Action closed, Action arena)
        {
            if (session != null) throw new InvalidOperationException("The local reader is already configured.");
            onClose = closed ?? throw new ArgumentNullException(nameof(closed));
            onArena = arena ?? throw new ArgumentNullException(nameof(arena));
            session = new StoryPuzzleSession(content ?? throw new ArgumentNullException(nameof(content)),
                new StoryPuzzleLocalStore(ownedRoot), StoryPuzzleSlot.A);
            BuildVisuals();
            screen = StoriesPuzzlesScreen.Closed;
            gameObject.SetActive(false);
        }

        public void OpenStory(StoryPuzzleSlot slot, int width, int height, Rect safeArea, float scale)
        {
            Session.SwitchSlot(slot);
            explanation = "Выбери ответ — появится объяснение из истории.";
            Open(StoriesPuzzlesScreen.StoryCatalog, width, height, safeArea, scale);
        }

        public void SelectStory(string id)
        {
            if (screen != StoriesPuzzlesScreen.StoryCatalog)
                throw new InvalidOperationException("Open the story catalog first.");
            Session.SelectStory(id);
            factualCorrect = false;
            if (Session.StoryCompleted) Session.RepeatStory();
            if (personalInput != null) personalInput.text = string.Empty;
            explanation = "Выбери ответ — появится объяснение из истории.";
            SetScreen(StoriesPuzzlesScreen.StoryPages);
        }

        public void OpenPuzzle(StoryPuzzleSlot slot, int width, int height, Rect safeArea, float scale)
        {
            Session.SwitchSlot(slot);
            feedback = "Доведи Импульса от старта до цели: от 1 до 12 команд.";
            Open(StoriesPuzzlesScreen.PuzzleCatalog, width, height, safeArea, scale);
        }

        public void SelectPuzzle(string id)
        {
            if (screen != StoriesPuzzlesScreen.PuzzleCatalog)
                throw new InvalidOperationException("Open the puzzle catalog first.");
            Session.SelectPuzzle(id);
            feedback = "Доведи Импульса от старта до цели: от 1 до 12 команд.";
            SetScreen(StoriesPuzzlesScreen.Puzzle);
        }

        public void UpdateLayout(int width, int height, Rect safeArea, float scale)
        {
            if (!IsOpen || scaler == null) return;
            layout = new StoriesPuzzlesLayout(width, height, safeArea, scale);
            scaler.referenceResolution = new Vector2(width, height);
            Put(backdrop!, new Rect(0f, 0f, width, height));
            Put(card!, layout.Panel);
            Put(header!, layout.Header);
            Put(closeButton!, layout.Close);
            Put(warning!, new Rect(layout.Panel.x + 8f, layout.Panel.y + 70f,
                layout.Panel.width - 16f, 180f));
            foreach (GameObject group in new[] { storyCatalogGroup!, pagesGroup!, factualGroup!, personalGroup!,
                catalogGroup!, puzzleGroup!, resultGroup! })
                Put(group.GetComponent<RectTransform>(), new Rect(0f, 0f, width, height));
            ApplyTextScale(layout.TextScale);
            for (int i = 0; i < storyButtons.Length; i++)
                Put(storyButtons[i], layout.StoryCatalogButton(i));
            Put(storyCatalogBack!, layout.Footer);
            Put(pageScroll!, layout.StoryBody);
            Put(pagePrev!, layout.FooterHalf(0)); Put(pageNext!, layout.FooterHalf(1));
            Put(factualPrompt!, layout.Prompt);
            for (int i = 0; i < 3; i++) Put(factualOptions[i], layout.FactualOption(i));
            Put(explanationScroll!, layout.Explanation);
            Put(factualBack!, layout.FooterHalf(0)); Put(factualContinue!, layout.FooterHalf(1));
            Put(personalPrompt!, layout.PersonalPrompt);
            Put(personalInput!, layout.PersonalInput);
            Put(personalNotice!, layout.PersonalNotice);
            Put(skipPersonal!, layout.FooterHalf(0)); Put(finishPersonal!, layout.FooterHalf(1));
            for (int i = 0; i < catalogButtons.Length; i++)
                Put(catalogButtons[i], layout.CatalogButton(i));
            Put(catalogBack!, layout.Footer);
            Put(boardText!, layout.PuzzleBoard);
            Put(commandText!, layout.PuzzleCommands);
            for (int i = 0; i < 4; i++) Put(commandButtons[i], layout.CommandButton(i));
            for (int i = 0; i < 3; i++)
            { Put(actionButtons[i], layout.ActionButton(i)); Put(helpButtons[i], layout.HelpButton(i)); }
            Put(puzzleFeedbackScroll!, layout.PuzzleFeedback);
            Put(backToCatalog!, layout.FooterHalf(0)); Put(toArena!, layout.FooterHalf(1));
            Put(resultBack!, layout.Footer);
            Put(storyResult!, layout.StoryBody);
            Render();
        }

        public void Close()
        { CloseCore(true); }

        public void CloseForStateChange()
        { CloseCore(false); }

        private void CloseCore(bool notify)
        {
            if (!IsOpen) return;
            if (personalInput != null) personalInput.text = string.Empty;
            screen = StoriesPuzzlesScreen.Closed;
            gameObject.SetActive(false);
            if (notify) onClose?.Invoke();
        }

        private void OnApplicationPause(bool paused)
        { if (paused && personalInput != null) personalInput.text = string.Empty; }
        private void OnDestroy()
        { if (personalInput != null) personalInput.text = string.Empty; }
        private void Update()
        {
            if (!IsOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
            if (Input.GetKeyDown(KeyCode.Tab)) CycleFocus();
        }

        private void Open(StoriesPuzzlesScreen next, int width, int height, Rect safeArea, float scale)
        {
            if (session == null) throw new InvalidOperationException("Reader is not configured.");
            screen = next;
            gameObject.SetActive(true);
            UpdateLayout(width, height, safeArea, scale);
            if (EventSystem.current != null && closeButton != null)
                EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
        }

        private void SetScreen(StoriesPuzzlesScreen next)
        {
            if (personalInput != null && screen == StoriesPuzzlesScreen.StoryPersonal)
                personalInput.text = string.Empty;
            screen = next;
            Render();
            foreach (ScrollRect scroll in bodyScrolls.Values) scroll.verticalNormalizedPosition = 1;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(closeButton!.gameObject);
        }

        private void BuildVisuals()
        {
            if (canvas != null) return;
            canvas = GetComponent<Canvas>() ?? gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            scaler = GetComponent<CanvasScaler>() ?? gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            if (GetComponent<GraphicRaycaster>() == null) gameObject.AddComponent<GraphicRaycaster>();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) throw new InvalidOperationException("Unity UI font is missing.");
            backdrop = ImageAt("M3Backdrop", transform, new Color(.01f, .02f, .045f, .97f), true);
            card = ImageAt("M3Card", transform, new Color(.03f, .09f, .16f, .98f));
            header = Label("M3Header", transform, font, 20, TextAnchor.MiddleLeft);
            closeButton = ButtonAt("M3Close", transform, font, "←", Close);
            warning = Label("M3SafeAreaWarning", transform, font, 18, TextAnchor.MiddleCenter);
            warning.text = "Недостаточно безопасного места для чтения и задачи. Вернись в штаб.";
            storyCatalogGroup = GroupOwned("StoryCatalog");
            for (int i = 0; i < storyButtons.Length; i++)
            {
                string id = StoryPuzzleContent.StorySpecs[i].Id;
                storyButtons[i] = ButtonAt("Catalog" + id, storyCatalogGroup.transform, font,
                    id, () => SelectStory(id));
            }
            storyCatalogBack = ButtonAt("StoryCatalogBackToHQ", storyCatalogGroup.transform,
                font, "В штаб", Close);
            pagesGroup = GroupOwned("StoryPages");
            pageScroll = ScrollAt("StoryPageScroll", pagesGroup.transform, font, out pageText);
            pageScroll.GetComponent<Image>().color = UiMvpVisual.Paper;
            pageText.color = UiMvpVisual.Ink;
            pagePrev = ButtonAt("StoryPrevious", pagesGroup.transform, font, "Назад", () =>
            {
                if (Session.PageIndex == 0) SetScreen(StoriesPuzzlesScreen.StoryCatalog);
                else { Session.SetPage(Session.PageIndex - 1); Render(); }
            });
            pageNext = ButtonAt("StoryNext", pagesGroup.transform, font, "Дальше", () =>
            {
                if (Session.PageIndex < Session.PageCount - 1) Session.SetPage(Session.PageIndex + 1);
                else SetScreen(StoriesPuzzlesScreen.StoryFactual);
                Render();
            });
            factualGroup = GroupOwned("StoryFactual");
            factualPrompt = Label("FactualPrompt", factualGroup.transform, font, 18, TextAnchor.MiddleLeft);
            for (int i = 0; i < 3; i++)
            {
                string optionId = new[] { "A", "B", "C" }[i];
                factualOptions[i] = ButtonAt("Factual" + optionId, factualGroup.transform, font, optionId,
                    () => { StoryOption answer = Session.ChooseFactualOption(optionId);
                        factualCorrect = answer.is_correct; explanation = (factualCorrect ? "Верно! " : "Давай вспомним историю. ") + answer.explanation; Render(); });
            }
            explanationScroll = ScrollAt("FactualExplanationScroll", factualGroup.transform, font,
                out explanationText);
            factualBack = ButtonAt("FactualBackToCatalog", factualGroup.transform, font,
                "К историям", () => SetScreen(StoriesPuzzlesScreen.StoryCatalog));
            factualContinue = ButtonAt("FactualContinue", factualGroup.transform, font,
                "Продолжить", () => SetScreen(StoriesPuzzlesScreen.StoryPersonal));
            personalGroup = GroupOwned("StoryPersonal");
            personalPrompt = Label("PersonalPrompt", personalGroup.transform, font, 20, TextAnchor.MiddleLeft);
            personalInput = InputAt("PersonalAnswer", personalGroup.transform, font);
            personalNotice = Label("PersonalNotice", personalGroup.transform, font, 18, TextAnchor.UpperLeft);
            skipPersonal = ButtonAt("SkipPersonal", personalGroup.transform, font, "Пропустить", FinishStory);
            finishPersonal = ButtonAt("FinishStory", personalGroup.transform, font, "Закончить", FinishStory);
            catalogGroup = GroupOwned("PuzzleCatalog");
            for (int i = 0; i < catalogButtons.Length; i++)
            {
                string id = PuzzleCatalog.All[i].Id;
                catalogButtons[i] = ButtonAt("Catalog" + id, catalogGroup.transform, font, id,
                    () => SelectPuzzle(id));
            }
            catalogBack = ButtonAt("CatalogBackToHQ", catalogGroup.transform, font, "В штаб", Close);
            puzzleGroup = GroupOwned("PuzzleScreen");
            boardText = Label("PuzzleBoard", puzzleGroup.transform, font, 24, TextAnchor.MiddleCenter);
            commandText = Label("PuzzleCommands", puzzleGroup.transform, font, 18, TextAnchor.MiddleLeft);
            char[] directions = { 'U', 'R', 'D', 'L' };
            string[] directionWords = { "↑ Вверх", "→ Вправо", "↓ Вниз", "← Влево" };
            for (int i = 0; i < directions.Length; i++)
            {
                char direction = directions[i];
                commandButtons[i] = ButtonAt("Command" + direction, puzzleGroup.transform, font,
                    directionWords[i], () =>
                    { feedback = Session.AddCommand(direction) ? "Команда добавлена." : "Не больше 12 команд."; Render(); });
            }
            actionButtons[0] = ButtonAt("UndoCommand", puzzleGroup.transform, font, "Шаг назад", () =>
            { Session.RemoveLastCommand(); feedback = "Последняя команда убрана."; Render(); });
            actionButtons[1] = ButtonAt("ClearCommands", puzzleGroup.transform, font, "Очистить", () =>
            { Session.Replay(); feedback = "Составь новый маршрут."; Render(); });
            actionButtons[2] = ButtonAt("RunPuzzle", puzzleGroup.transform, font, "Проверить маршрут", () =>
            { PuzzlePathResult result = Session.RunPuzzle(); feedback = (result.Solved ? "Получилось!\n" : "Путь можно поправить.\n") + result.Explanation; Render(); });
            helpButtons[0] = ButtonAt("PuzzleHint", puzzleGroup.transform, font, "Подсказка", () =>
            { feedback = Session.UseNextHint(); Render(); });
            helpButtons[1] = ButtonAt("PuzzleWalkthrough", puzzleGroup.transform, font, "Разбор", () =>
            { if (Session.WalkthroughAvailable) { feedback = Session.GetWalkthrough(); Render(); } });
            helpButtons[2] = ButtonAt("PuzzleReplay", puzzleGroup.transform, font, "Заново", () =>
            { Session.Replay(); feedback = "Новая попытка. Локальное решение сохранено."; Render(); });
            puzzleFeedbackScroll = ScrollAt("PuzzleFeedbackScroll", puzzleGroup.transform, font,
                out puzzleFeedback);
            backToCatalog = ButtonAt("PuzzleBackToCatalog", puzzleGroup.transform, font,
                "К задачам", () => SetScreen(StoriesPuzzlesScreen.PuzzleCatalog));
            toArena = ButtonAt("PuzzleToArena", puzzleGroup.transform, font, "На арену", () =>
            { Close(); onArena?.Invoke(); });
            for (int i = 0; i < mapCells.Length; i++)
            {
                Image tile = ImageAt("MapCell" + i, boardText.transform, new Color32(16, 49, 93, 255));
                mapCells[i] = Label("CellLabel", tile.transform, font, 12, TextAnchor.MiddleCenter);
            }
            resultGroup = GroupOwned("StoryResult");
            storyResult = Label("StoryResultText", resultGroup.transform, font, 20, TextAnchor.MiddleCenter);
            resultBack = ButtonAt("StoryResultBack", resultGroup.transform, font, "К историям", () => SetScreen(StoriesPuzzlesScreen.StoryCatalog));
            MakeBodyScroll(storyCatalogGroup, storyCatalogBack);
            MakeBodyScroll(factualGroup, factualBack, factualContinue);
            MakeBodyScroll(personalGroup, skipPersonal, finishPersonal);
            MakeBodyScroll(catalogGroup, catalogBack);
            MakeBodyScroll(puzzleGroup, backToCatalog, toArena);
        }

        private void FinishStory()
        {
            Session.FinishStory();
            if (personalInput != null) personalInput.text = string.Empty;
            SetScreen(StoriesPuzzlesScreen.StoryResult);
        }

        private void Render()
        {
            if (session == null || layout == null) return;
            bool fits = layout.Fits;
            warning!.gameObject.SetActive(!fits);
            storyCatalogGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryCatalog);
            pagesGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryPages);
            factualGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryFactual);
            personalGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryPersonal);
            catalogGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.PuzzleCatalog);
            puzzleGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.Puzzle);
            resultGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryResult);
            header!.text = screen == StoriesPuzzlesScreen.Puzzle ?
                session.Puzzle.DisplayName :
                screen == StoriesPuzzlesScreen.PuzzleCatalog ? "Задачи Глифа" :
                screen == StoriesPuzzlesScreen.StoryCatalog ? "Истории" :
                screen == StoriesPuzzlesScreen.StoryResult ? "История прочитана" : "Читаем вместе";
            if (!fits) return;
            if (screen == StoriesPuzzlesScreen.StoryCatalog)
                for (int i = 0; i < storyButtons.Length; i++)
                {
                    StoryFixture item = session.Stories[i];
                    StoryProgress progress = session.ProgressForStory(item.story_id);
                    storyButtons[i].GetComponentInChildren<Text>(true).text =
                        item.title + "\n" + (progress.completed ? "Прочитано · перечитать" :
                        progress.page_index > 0 ? "Продолжить со страницы " + (progress.page_index + 1) :
                        "Начать чтение");
                }
            pageText!.text = session.StoryTitle + "\n\n" + session.CurrentPage.text +
                "\n\nСтраница " + (session.PageIndex + 1) + " / " + session.PageCount +
                (session.StoryCompleted ? " · локально прочитано" : " · внутренний черновик");
            if (screen == StoriesPuzzlesScreen.StoryPages)
            {
                bool changed = renderedStory != session.StoryId || renderedPage != session.PageIndex;
                RefreshScroll(pageScroll!, pageText, changed);
                renderedStory = session.StoryId; renderedPage = session.PageIndex;
            }
            pagePrev!.interactable = true;
            pagePrev.GetComponentInChildren<Text>(true).text =
                session.PageIndex == 0 ? "К историям" : "Назад";
            pageNext!.GetComponentInChildren<Text>(true).text =
                session.PageIndex == session.PageCount - 1 ? "К вопросам" : "Дальше";
            factualPrompt!.text = session.FactualPrompt;
            for (int i = 0; i < 3; i++)
                factualOptions[i].GetComponentInChildren<Text>(true).text =
                    session.FactualOptions[i].text;
            explanationText!.text = explanation;
            if (screen == StoriesPuzzlesScreen.StoryFactual)
                RefreshScroll(explanationScroll!, explanationText);
            factualContinue!.interactable = session.CanFinishStory && factualCorrect;
            personalPrompt!.text = session.PersonalPrompt;
            personalNotice!.text = "Необязательный личный ответ остаётся только на этом экране. " +
                "Он не записывается, не отправляется и не оценивается. Награды не начисляются.";
            if (screen == StoriesPuzzlesScreen.PuzzleCatalog)
                for (int i = 0; i < catalogButtons.Length; i++)
                {
                    PuzzleMap map = session.Puzzles[i];
                    PuzzleProgress progress = session.ProgressFor(map.Id);
                    catalogButtons[i].GetComponentInChildren<Text>(true).text =
                        map.DisplayName + "\n" +
                        (progress.solved ? "Локально решено" : "Не решено");
                }
            boardText!.text = string.Empty;
            RenderBoard();
            commandText!.text = "Маршрут: " + (session.Commands.Length == 0 ? "выбери направления ниже" : DirectionCopy(session.Commands)) +
                (session.PuzzleSolved ? " · локально решено" : string.Empty);
            puzzleFeedback!.text = DirectionCopy(feedback);
            if (screen == StoriesPuzzlesScreen.Puzzle)
                RefreshScroll(puzzleFeedbackScroll!, puzzleFeedback);
            helpButtons[0].interactable = session.HintCount < 2;
            helpButtons[1].interactable = session.WalkthroughAvailable;
            storyResult!.text = "Прочитано: «" + session.StoryTitle + "»\n\nОтметка сохранена в твоём профиле.\nЛичный ответ не записан и никому не отправлен.";
            LayoutScrollableBodies();
        }

        private void ApplyTextScale(float scale)
        {
            foreach (Text label in GetComponentsInChildren<Text>(true))
            {
                int baseSize = label == boardText ? 24 : label == header || label == personalPrompt ? 20 :
                    label.GetComponentInParent<Button>() != null ? 16 : 18;
                label.fontSize = Mathf.RoundToInt(baseSize * scale);
            }
        }

        private GameObject GroupOwned(string name)
        {
            var group = new GameObject(name, typeof(RectTransform));
            group.transform.SetParent(transform, false);
            return group;
        }

        private static Image ImageAt(string name, Transform parent, Color color, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>(); image.color = color; image.raycastTarget = raycast;
            return image;
        }

        private static Text Label(string name, Transform parent, Font font, int size, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>(); text.font = font; text.fontSize = size;
            text.color = Color.white; text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static Button ButtonAt(string name, Transform parent, Font font, string caption, Action action)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(.08f, .24f, .37f, 1f);
            UiMvpVisual.Surface(go.GetComponent<Image>());
            Button button = go.GetComponent<Button>();
            Text text = Label("Label", go.transform, font, 18, TextAnchor.MiddleCenter);
            text.text = caption;
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(6f, 2f);
            text.rectTransform.offsetMax = new Vector2(-6f, -2f);
            button.onClick.AddListener(() => action());
            return button;
        }

        private static InputField InputAt(string name, Transform parent, Font font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(.04f, .12f, .2f, 1f);
            InputField input = go.GetComponent<InputField>();
            Text value = Label("Value", go.transform, font, 18, TextAnchor.MiddleLeft);
            Text placeholder = Label("Placeholder", go.transform, font, 18, TextAnchor.MiddleLeft);
            placeholder.text = "Можно написать или пропустить";
            placeholder.color = new Color(.7f, .75f, .8f, 1f);
            foreach (Text text in new[] { value, placeholder })
            {
                text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = new Vector2(10f, 2f);
                text.rectTransform.offsetMax = new Vector2(-10f, -2f);
            }
            input.textComponent = value; input.placeholder = placeholder;
            input.characterLimit = 160; input.lineType = InputField.LineType.SingleLine;
            return input;
        }

        private static ScrollRect ScrollAt(string name, Transform parent, Font font, out Text contentText)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(.035f, .09f, .15f, 1f);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(go.transform, false);
            Image viewportImage = viewport.GetComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, .01f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            RectTransform viewportRect = viewport.GetComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero; viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = new Vector2(6f, 6f); viewportRect.offsetMax = new Vector2(-6f, -6f);
            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            contentText = Label("ContentText", content.transform, font, 18, TextAnchor.UpperLeft);
            ScrollRect scroll = go.GetComponent<ScrollRect>();
            scroll.viewport = viewportRect; scroll.content = content.GetComponent<RectTransform>();
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 25f;
            return scroll;
        }

        private static void RefreshScroll(ScrollRect scroll, Text text, bool reset = false)
        {
            float position = scroll.verticalNormalizedPosition;
            Rect viewport = scroll.viewport.rect;
            Put(text, new Rect(8f, 8f, Mathf.Max(1f, viewport.width - 16f), 1f));
            Canvas.ForceUpdateCanvases();
            float height = Mathf.Max(viewport.height, text.preferredHeight + 16f);
            Put(scroll.content, new Rect(0f, 0f, viewport.width, height));
            Put(text, new Rect(8f, 8f, Mathf.Max(1f, viewport.width - 16f), height - 16f));
            scroll.verticalNormalizedPosition = reset ? 1f : position;
        }

        public static string DirectionCopy(string value)
        {
            return Regex.Replace(value, "[URDL]+", match =>
            {
                var words = new System.Collections.Generic.List<string>();
                foreach (char direction in match.Value) words.Add(direction == 'U' ? "↑ вверх" : direction == 'R' ? "→ вправо" : direction == 'D' ? "↓ вниз" : "← влево");
                return string.Join(" · ", words);
            });
        }

        private void RenderBoard()
        {
            float width = layout!.Panel.width - 32;
            float cell = Mathf.Min(64, (width - 18) / 4);
            for (int i = 0; i < 16; i++)
            {
                int x = i % 4, y = i / 4;
                bool start = Session.Puzzle.Start == new Vector2Int(x, y), goal = Session.Puzzle.Goal == new Vector2Int(x, y);
                bool blocked = Session.Puzzle.IsBlocked(x, y);
                Text label = mapCells[i];
                label.text = start ? "Старт" : goal ? "Цель" : blocked ? "Стена" : "·";
                label.fontSize = Mathf.RoundToInt(12 * layout.TextScale);
                label.transform.parent.GetComponent<Image>().color = blocked ? new Color32(58, 66, 85, 255) :
                    goal ? new Color32(40, 99, 83, 255) : new Color32(16, 49, 93, 255);
                Put(label.transform.parent.GetComponent<RectTransform>(), new Rect((width - cell * 4 - 18) / 2 + x * (cell + 6), y * (cell + 6), cell, cell));
                Put(label, new Rect(2, 2, cell - 4, cell - 4));
            }
        }

        private void MakeBodyScroll(GameObject group, params Button?[] fixedFooter)
        {
            Transform[] children = new Transform[group.transform.childCount];
            for (int i = 0; i < children.Length; i++) children[i] = group.transform.GetChild(i);
            var viewport = new GameObject("BodyViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewport.transform.SetParent(group.transform, false);
            viewport.GetComponent<Image>().color = new Color(0, 0, 0, .01f);
            var content = new GameObject("BodyContent", typeof(RectTransform)); content.transform.SetParent(viewport.transform, false);
            foreach (Transform child in children)
                if (Array.FindIndex(fixedFooter, button => button != null && button.transform == child) < 0) child.SetParent(content.transform, false);
            var scroll = viewport.GetComponent<ScrollRect>();
            scroll.viewport = viewport.GetComponent<RectTransform>(); scroll.content = content.GetComponent<RectTransform>();
            scroll.horizontal = false; scroll.vertical = true; scroll.scrollSensitivity = 30;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            bodyScrolls.Add(group, scroll);
        }

        private void LayoutScrollableBodies()
        {
            if (layout == null) return;
            foreach (var entry in bodyScrolls)
            {
                ScrollRect scroll = entry.Value;
                float saved = scroll.content.anchoredPosition.y;
                Rect body = layout.StoryBody;
                Put(scroll, body);
                float width = body.width - 16, y = 8;
                if (entry.Key == storyCatalogGroup) foreach (Button button in storyButtons) PlaceAuto(button, width, ref y, 100);
                else if (entry.Key == catalogGroup) foreach (Button button in catalogButtons) PlaceAuto(button, width, ref y, 88);
                else if (entry.Key == factualGroup)
                {
                    PlaceAuto(factualPrompt!, width, ref y, 64);
                    foreach (Button button in factualOptions) PlaceAuto(button, width, ref y, 64);
                    PlaceAuto(explanationScroll!, width, ref y, 160);
                    RefreshScroll(explanationScroll!, explanationText!);
                }
                else if (entry.Key == personalGroup)
                {
                    PlaceAuto(personalPrompt!, width, ref y, 80); PlaceAuto(personalInput!, width, ref y, 80);
                    PlaceAuto(personalNotice!, width, ref y, 180);
                }
                else if (entry.Key == puzzleGroup)
                {
                    PlaceAuto(boardText!, width, ref y, Mathf.Min(64, (width - 18) / 4) * 4 + 18);
                    PlaceAuto(commandText!, width, ref y, 64);
                    for (int i = 0; i < 4; i += 2)
                    {
                        float h = 64 * layout.TextScale;
                        Put(commandButtons[i], new Rect(8, y, (width - 6) / 2, h));
                        Put(commandButtons[i + 1], new Rect(14 + (width - 6) / 2, y, (width - 6) / 2, h)); y += h + 8;
                    }
                    foreach (Button button in actionButtons) PlaceAuto(button, width, ref y, 56);
                    foreach (Button button in helpButtons) PlaceAuto(button, width, ref y, 56);
                    PlaceAuto(puzzleFeedbackScroll!, width, ref y, 180);
                    RefreshScroll(puzzleFeedbackScroll!, puzzleFeedback!);
                }
                Put(scroll.content, new Rect(0, 0, body.width, Mathf.Max(body.height, y + 8)));
                scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(saved, 0, Mathf.Max(0, y + 8 - body.height)));
            }
        }

        private static void PlaceAuto(Component item, float width, ref float y, float minimum)
        {
            Text? text = item as Text ?? (item is Button ? item.GetComponentInChildren<Text>(true) : null);
            Put(item, new Rect(8, y, width, minimum));
            Canvas.ForceUpdateCanvases();
            float height = text == null ? minimum : Mathf.Max(minimum, text.preferredHeight + 24);
            Put(item, new Rect(8, y, width, height)); y += height + 8;
        }

        private void CycleFocus()
        {
            if (EventSystem.current == null) return;
            var choices = new List<Selectable>();
            foreach (Selectable item in GetComponentsInChildren<Selectable>(false)) if (item.IsInteractable()) choices.Add(item);
            if (choices.Count == 0) return;
            int index = choices.FindIndex(x => x.gameObject == EventSystem.current.currentSelectedGameObject);
            index = (index + (Input.GetKey(KeyCode.LeftShift) ? -1 : 1) + choices.Count) % choices.Count;
            Selectable selected = choices[index]; EventSystem.current.SetSelectedGameObject(selected.gameObject);
            foreach (ScrollRect scroll in bodyScrolls.Values)
                if (selected.transform.IsChildOf(scroll.content))
                {
                    float top = -((RectTransform)selected.transform).anchoredPosition.y;
                    scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(top, 0, Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
                }
        }

        private static void Put(Component target, Rect rect)
        {
            RectTransform t = (RectTransform)target.transform;
            t.anchorMin = new Vector2(0f, 1f); t.anchorMax = new Vector2(0f, 1f);
            t.pivot = new Vector2(0f, 1f);
            t.anchoredPosition = new Vector2(rect.x, -rect.y);
            t.sizeDelta = new Vector2(rect.width, rect.height);
        }
    }
}
