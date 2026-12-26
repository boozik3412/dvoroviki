#nullable enable
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.StoriesPuzzles.Client
{
    public enum StoriesPuzzlesScreen
    { Closed, StoryCatalog, StoryPages, StoryFactual, StoryPersonal, PuzzleCatalog, Puzzle }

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
        private string feedback = "Составь маршрут от S до G. Можно использовать от 1 до 12 команд.";

        public StoriesPuzzlesScreen Screen => screen;
        public bool IsOpen => screen != StoriesPuzzlesScreen.Closed;
        public bool LayoutFits => layout != null && layout.MeetsTouchTargets();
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
            if (Session.StoryCompleted) Session.RepeatStory();
            if (personalInput != null) personalInput.text = string.Empty;
            explanation = "Выбери ответ — появится объяснение из истории.";
            SetScreen(StoriesPuzzlesScreen.StoryPages);
        }

        public void OpenPuzzle(StoryPuzzleSlot slot, int width, int height, Rect safeArea, float scale)
        {
            Session.SwitchSlot(slot);
            feedback = "Составь маршрут от S до G. Можно использовать от 1 до 12 команд.";
            Open(StoriesPuzzlesScreen.PuzzleCatalog, width, height, safeArea, scale);
        }

        public void SelectPuzzle(string id)
        {
            if (screen != StoriesPuzzlesScreen.PuzzleCatalog)
                throw new InvalidOperationException("Open the puzzle catalog first.");
            Session.SelectPuzzle(id);
            feedback = "Составь маршрут от S до G. Можно использовать от 1 до 12 команд.";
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
                catalogGroup!, puzzleGroup! })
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
        { if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) Close(); }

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
                    () => { explanation = Session.ChooseFactualOption(optionId).explanation; Render(); });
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
            for (int i = 0; i < directions.Length; i++)
            {
                char direction = directions[i];
                commandButtons[i] = ButtonAt("Command" + direction, puzzleGroup.transform, font,
                    direction.ToString(), () =>
                    { feedback = Session.AddCommand(direction) ? "Команда добавлена." : "Не больше 12 команд."; Render(); });
            }
            actionButtons[0] = ButtonAt("UndoCommand", puzzleGroup.transform, font, "Шаг назад", () =>
            { Session.RemoveLastCommand(); feedback = "Последняя команда убрана."; Render(); });
            actionButtons[1] = ButtonAt("ClearCommands", puzzleGroup.transform, font, "Очистить", () =>
            { Session.Replay(); feedback = "Составь новый маршрут."; Render(); });
            actionButtons[2] = ButtonAt("RunPuzzle", puzzleGroup.transform, font, "Запустить", () =>
            { PuzzlePathResult result = Session.RunPuzzle(); feedback = result.Explanation; Render(); });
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
        }

        private void FinishStory()
        {
            Session.FinishStory();
            if (personalInput != null) personalInput.text = string.Empty;
            SetScreen(StoriesPuzzlesScreen.StoryCatalog);
        }

        private void Render()
        {
            if (session == null || layout == null) return;
            bool fits = layout.MeetsTouchTargets();
            warning!.gameObject.SetActive(!fits);
            storyCatalogGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryCatalog);
            pagesGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryPages);
            factualGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryFactual);
            personalGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.StoryPersonal);
            catalogGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.PuzzleCatalog);
            puzzleGroup!.SetActive(fits && screen == StoriesPuzzlesScreen.Puzzle);
            header!.text = screen == StoriesPuzzlesScreen.Puzzle ?
                session.PuzzleId + " · ТЕСТ " + session.Slot :
                screen == StoriesPuzzlesScreen.PuzzleCatalog ? "ЗАДАЧИ · ТЕСТ " + session.Slot :
                screen == StoriesPuzzlesScreen.StoryCatalog ? "ИСТОРИИ · ТЕСТ " + session.Slot :
                session.StoryId + " · ТЕСТ " + session.Slot;
            if (!fits) return;
            if (screen == StoriesPuzzlesScreen.StoryCatalog)
                for (int i = 0; i < storyButtons.Length; i++)
                {
                    StoryFixture item = session.Stories[i];
                    StoryProgress progress = session.ProgressForStory(item.story_id);
                    storyButtons[i].GetComponentInChildren<Text>(true).text = item.story_id + " · " +
                        item.title + "\n" + (progress.completed ? "Локально прочитано · перечитать" :
                        progress.page_index > 0 ? "Продолжить со страницы " + (progress.page_index + 1) :
                        "Начать чтение");
                }
            pageText!.text = session.StoryTitle + "\n\n" + session.CurrentPage.text +
                "\n\nСтраница " + (session.PageIndex + 1) + " / " + session.PageCount +
                (session.StoryCompleted ? " · локально прочитано" : " · внутренний черновик");
            if (screen == StoriesPuzzlesScreen.StoryPages) RefreshScroll(pageScroll!, pageText);
            pagePrev!.interactable = true;
            pagePrev.GetComponentInChildren<Text>(true).text =
                session.PageIndex == 0 ? "К историям" : "Назад";
            pageNext!.GetComponentInChildren<Text>(true).text =
                session.PageIndex == session.PageCount - 1 ? "К вопросам" : "Дальше";
            factualPrompt!.text = session.FactualPrompt;
            for (int i = 0; i < 3; i++)
                factualOptions[i].GetComponentInChildren<Text>(true).text =
                    session.FactualOptions[i].id + ". " + session.FactualOptions[i].text;
            explanationText!.text = explanation;
            if (screen == StoriesPuzzlesScreen.StoryFactual)
                RefreshScroll(explanationScroll!, explanationText);
            factualContinue!.interactable = session.CanFinishStory;
            personalPrompt!.text = session.PersonalPrompt;
            personalNotice!.text = "Необязательный личный ответ остаётся только на этом экране. " +
                "Он не записывается, не отправляется и не оценивается. Награды не начисляются.";
            if (screen == StoriesPuzzlesScreen.PuzzleCatalog)
                for (int i = 0; i < catalogButtons.Length; i++)
                {
                    PuzzleMap map = session.Puzzles[i];
                    PuzzleProgress progress = session.ProgressFor(map.Id);
                    catalogButtons[i].GetComponentInChildren<Text>(true).text =
                        map.Id + "\n" + map.DisplayName + "\n" +
                        (progress.solved ? "Локально решено" : "Не решено");
                }
            boardText!.text = session.Puzzle.Board();
            commandText!.text = "Маршрут: " + (session.Commands.Length == 0 ? "—" : session.Commands) +
                (session.PuzzleSolved ? " · локально решено" : string.Empty);
            puzzleFeedback!.text = feedback;
            if (screen == StoriesPuzzlesScreen.Puzzle)
                RefreshScroll(puzzleFeedbackScroll!, puzzleFeedback);
            helpButtons[0].interactable = session.HintCount < 2;
            helpButtons[1].interactable = session.WalkthroughAvailable;
        }

        private void ApplyTextScale(float scale)
        {
            foreach (Text label in GetComponentsInChildren<Text>(true))
            {
                int baseSize = label == boardText ? 24 : label == header || label == personalPrompt ? 20 : 18;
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

        private static void RefreshScroll(ScrollRect scroll, Text text)
        {
            Rect viewport = scroll.viewport.rect;
            Put(text, new Rect(8f, 8f, Mathf.Max(1f, viewport.width - 16f), 1f));
            Canvas.ForceUpdateCanvases();
            float height = Mathf.Max(viewport.height, text.preferredHeight + 16f);
            Put(scroll.content, new Rect(0f, 0f, viewport.width, height));
            Put(text, new Rect(8f, 8f, Mathf.Max(1f, viewport.width - 16f), height - 16f));
            scroll.verticalNormalizedPosition = 1f;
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
