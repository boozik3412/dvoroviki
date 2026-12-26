#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private sealed class CatalogueCard25
        {
            public string Title = string.Empty, Progress = string.Empty;
            public Text TitleText = null!, ProgressText = null!, ActionText = null!;
            public HorizontalOrVerticalLayoutGroup Layout = null!;
        }
        private readonly Dictionary<Button, CatalogueCard25> catalogueCards25 = new Dictionary<Button, CatalogueCard25>();
        private readonly List<Button> bookOrder28 = new List<Button>();
        private readonly List<RectTransform> bookShelves28 = new List<RectTransform>();
        private long bookGeneration28 = -1;
        private Text? outcomeSeen25, outcomeHeading25, bookHeading28, bookMode28;
        private string outcomeCopy25 = string.Empty;
        private static readonly Color32 BookPaper28 = new Color32(255, 249, 236, 255);
        private static readonly Color32 ContentInk25 = new Color32(36, 60, 75, 255);
        private static readonly Color32 ContentSecondary25 = new Color32(89, 101, 104, 255);
        private static readonly Color32 BookCoral28 = new Color32(201, 91, 63, 255), BookTeal28 = new Color32(28, 116, 120, 255), BookGold28 = new Color32(241, 191, 103, 255);
        private Font BookFont28(string name) => Resources.Load<Font>("UiPolish28/fonts/" + name) ?? font!;
        private Font BookFontForText28(string name, string copy)
        {
            // Supplied Cyrillic fonts do not contain route arrows/board marks; preserve actual commands with the existing glyph font.
            foreach (char value in copy) if (value >= '\u2190' && value <= '\u2BFF') return font!;
            return BookFont28(name);
        }
        private bool ContentPage25 => page == "stories" || page == "puzzles" || page == "story-page" ||
            page == "story-question" || page == "reflection" || page == "story-result" || page == "puzzle";

        private void ResetContentFinish25()
        {
            catalogueCards25.Clear(); bookOrder28.Clear(); bookShelves28.Clear(); bookGeneration28 = -1;
            outcomeSeen25 = outcomeHeading25 = null; outcomeCopy25 = string.Empty;
            if (bookHeading28 != null) { bookHeading28.gameObject.SetActive(false); Destroy(bookHeading28.gameObject); }
            if (bookMode28 != null) { bookMode28.gameObject.SetActive(false); Destroy(bookMode28.gameObject); }
            bookHeading28 = bookMode28 = null;
            if (heading != null) { heading.gameObject.SetActive(true); heading.font = font; heading.fontStyle = FontStyle.Normal; heading.lineSpacing = 1; heading.alignment = TextAnchor.MiddleLeft; }
            if (notice != null) { notice.font = font; notice.color = Color.white; }
            if (back != null)
            {
                Text label = back.transform.Find("Label").GetComponent<Text>(); label.text = "В штаб"; label.font = font; label.fontSize = 16; label.color = Color.white;
            }
            if (content != null && content.TryGetComponent<VerticalLayoutGroup>(out VerticalLayoutGroup stack))
            { stack.padding = new RectOffset(8, 8, 8, 8); stack.spacing = 8; }
            ResetReadingFinish25();
        }

        private bool ContentFinish25FeedbackChanged()
        {
            if (!ContentPage25) return false;
            string current = contentNotice == null ? string.Empty : contentNotice.text;
            bool changed = outcomeSeen25 != contentNotice || outcomeCopy25 != current;
            outcomeSeen25 = contentNotice; outcomeCopy25 = current; return changed;
        }

        private static bool FeaturedBookCard28(string name) => name == "ContinueStory20" || name == "ContinuePuzzle20";
        private static bool ShelfBookCard28(string name) => name.StartsWith("STORY-", StringComparison.Ordinal) ||
            name.StartsWith("PUZ-", StringComparison.Ordinal) || name.StartsWith("PuzzleType-", StringComparison.Ordinal) || name.StartsWith("PuzzleDifficulty-", StringComparison.Ordinal);

        private bool IsBridgeContinue28(string name, string title)
        {
            if (name != "ContinueStory20") return false;
            string? firstTitle = null; int matches = 0;
            foreach (var item in Catalogue.Stories) if (item.Id == "STORY-001") firstTitle = item.Title;
            if (firstTitle == null) return false;
            foreach (var item in Catalogue.Stories) if (item.Title == firstTitle) matches++;
            return matches == 1 && title == "Продолжить: " + firstTitle;
        }

        private void StyleCatalogueCard25(Button button, string title, string progress)
        {
            bool featured = FeaturedBookCard28(button.name), answer = button.name.StartsWith("Answer", StringComparison.Ordinal);
            Text label = button.transform.Find("Label").GetComponent<Text>();
            HorizontalOrVerticalLayoutGroup layout = (featured ? scale <= 1.25f : scale > 1.25f) && !answer
                ? (HorizontalOrVerticalLayoutGroup)button.gameObject.AddComponent<HorizontalLayoutGroup>() : button.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(featured ? 14 : 8, featured ? 14 : 8, featured ? 14 : 8, featured ? 14 : 10);
            layout.spacing = 8; layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = !(layout is HorizontalLayoutGroup); layout.childForceExpandHeight = false;
            if (!answer)
            {
                string art = IsBridgeContinue28(button.name, title) ? "book-bridge" : button.name == "ContinueStory20" || button.name.StartsWith("STORY-", StringComparison.Ordinal) ? "stories" : "tasks";
                Sprite sprite = Resources.Load<Sprite>("UiPolish28/book/" + art);
                if (sprite != null)
                {
                    Image icon = Image("BookIllustration28", button.transform, Color.white); icon.sprite = sprite; icon.preserveAspect = true; icon.raycastTarget = false;
                    icon.transform.SetAsFirstSibling(); LayoutElement box = icon.gameObject.AddComponent<LayoutElement>();
                    if (featured && scale <= 1.25f) { box.minWidth = box.preferredWidth = 104; box.flexibleWidth = 0; box.preferredHeight = 104; }
                    else if (featured) box.preferredHeight = 104;
                    else if (scale > 1.25f) { box.minWidth = box.preferredWidth = 62; box.flexibleWidth = 0; box.preferredHeight = 62; }
                    else box.preferredHeight = 62;
                }
            }
            RectTransform copy = Rect("BookCardCopy28", button.transform);
            var copyStack = copy.gameObject.AddComponent<VerticalLayoutGroup>(); copyStack.spacing = 6;
            copyStack.childControlWidth = copyStack.childControlHeight = true; copyStack.childForceExpandHeight = false;
            copy.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            label.transform.SetParent(copy, false); label.text = featured && title.StartsWith("Продолжить: ", StringComparison.Ordinal) ? title.Substring("Продолжить: ".Length) : title; label.supportRichText = false;
            Text status = Label("BookProgress28", copy, progress, 12); status.supportRichText = false;
            status.gameObject.SetActive(progress.Length > 0);
            string action = featured || progress.StartsWith("Продолжить ·", StringComparison.Ordinal) ? "Продолжить" : "Открыть";
            Transform actionParent = copy;
            if (featured)
            {
                Image actionSurface = Image("BookContinueAction28", copy, BookCoral28); actionSurface.raycastTarget = false;
                actionSurface.sprite = UIReference24Visuals.Sprite("ivory-button"); actionSurface.type = UnityEngine.UI.Image.Type.Sliced; actionSurface.pixelsPerUnitMultiplier = 1.6f;
                actionSurface.gameObject.AddComponent<LayoutElement>().preferredHeight = scale > 1.25f ? 68 : 52;
                actionParent = actionSurface.transform;
            }
            Text actionText = Label("BookCardAction28", actionParent, answer ? string.Empty : action, 15);
            if (featured) Stretch(actionText.rectTransform, 10);
            actionText.gameObject.SetActive(featured && !answer);
            var card = new CatalogueCard25 { Title = title, Progress = progress, TitleText = label, ProgressText = status, ActionText = actionText, Layout = layout };
            catalogueCards25[button] = card; bookOrder28.Add(button); RenderCatalogueCard25(button, card);
        }

        private void RenderCatalogueCard25(Button button, CatalogueCard25 card)
        {
            bool featured = FeaturedBookCard28(button.name), answer = button.name.StartsWith("Answer", StringComparison.Ordinal);
            Image surface = button.GetComponent<Image>(); surface.sprite = featured ? UIReference24Visuals.Sprite("ivory-panel") : null;
            surface.type = featured ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            surface.color = featured ? new Color32(247, 232, 197, 255) : BookPaper28;
            foreach (BaseMeshEffect decoration in surface.GetComponents<BaseMeshEffect>()) decoration.enabled = false;
            ColorBlock colors = button.colors; colors.normalColor = featured ? Color.white : new Color(1, 1, 1, .01f);
            colors.pressedColor = new Color(.85f, .9f, .88f, featured ? 1 : .3f);
            colors.selectedColor = new Color(.9f, .94f, .9f, featured ? 1 : .18f); colors.highlightedColor = new Color(1, .97f, .88f, featured ? 1 : .08f); button.colors = colors;
            card.TitleText.font = BookFontForText28(answer ? "Rubik-700" : "Lora-700", card.Title); card.TitleText.fontStyle = FontStyle.Normal;
            card.TitleText.fontSize = Mathf.RoundToInt((featured ? 22 : answer ? 18 : 16) * scale);
            card.TitleText.lineSpacing = 1.25f; card.TitleText.color = ContentInk25;
            card.TitleText.alignment = featured && scale > 1.25f ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
            card.ProgressText.font = BookFontForText28("Rubik-500", card.Progress); card.ProgressText.fontSize = Mathf.RoundToInt(12 * scale);
            // Only known presentation wording is shortened. Pending/error/version explanations remain intact.
            card.ProgressText.text = card.Progress.Replace(" · без сетевой награды", string.Empty)
                .Replace("Решено на устройстве ", "Решено ")
                .Replace("Прочитано на устройстве · можно перечитать", "Прочитано · можно перечитать")
                .Replace("Ещё не начато · выбери удобную подачу", "Начать чтение");
            card.ProgressText.color = ContentSecondary25; card.ProgressText.lineSpacing = 1.45f;
            card.ProgressText.alignment = featured && scale > 1.25f ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
            card.ActionText.font = BookFont28("Rubik-700"); card.ActionText.fontSize = Mathf.RoundToInt(15 * scale);
            card.ActionText.color = featured ? BookPaper28 : page == "puzzles" ? BookTeal28 : BookCoral28;
            card.ActionText.alignment = featured ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            AutomaticsPressFeedback26.Attach(button, false);
            button.GetComponent<LayoutElement>().minHeight = featured ? 140 : 56;
        }

        private static bool PrimaryContentAction25(string name) => name == "StoryNext" || name == "StoryPersonal" || name == "FinishStory" ||
            name == "UntilTomorrow" || name == "CheckPuzzle" || name == "PuzzleSaveRetry23" || name == "PuzzleReturnUnsaved23" || name.StartsWith("AdaptationAccept22-", StringComparison.Ordinal);

        private void StyleBookButton28(Button button)
        {
            bool primary = PrimaryContentAction25(button.name), selected = button.name == "ReadingSize" + readingTextPercent20;
            Image image = button.GetComponent<Image>(); image.sprite = null;
            image.color = primary ? (button.name == "CheckPuzzle" || button.name == "StoryNext" ? BookTeal28 : BookCoral28) : selected ? new Color32(245, 234, 210, 255) : BookPaper28;
            Text text = button.transform.Find("Label").GetComponent<Text>(); text.font = BookFontForText28("Rubik-700", text.text); text.fontStyle = FontStyle.Normal;
            text.fontSize = Mathf.RoundToInt(15 * scale); text.color = primary ? BookPaper28 : BookTeal28; text.lineSpacing = 1.25f;
            Stretch(text.rectTransform, 10);
            if (primary) { image.sprite = UIReference24Visuals.Sprite("ivory-button"); image.type = UnityEngine.UI.Image.Type.Sliced; image.pixelsPerUnitMultiplier = 1.6f; }
            if (button != back) foreach (BaseMeshEffect decoration in image.GetComponents<BaseMeshEffect>()) decoration.enabled = false;
            ColorBlock colors = button.colors; colors.normalColor = primary || selected || button == back ? Color.white : new Color(1, 1, 1, .01f); colors.pressedColor = new Color(.9f, .85f, .74f, 1);
            colors.selectedColor = new Color(.92f, .91f, .82f, 1); colors.highlightedColor = new Color(1, .97f, .9f, 1); button.colors = colors;
            if (button != back) AutomaticsPressFeedback26.Attach(button, false);
        }

        private void ArrangeBookShelf28()
        {
            if (content == null || bookGeneration28 == socialViewGeneration) return;
            bookGeneration28 = socialViewGeneration;
            var shelf = new List<Button>(); foreach (Button button in bookOrder28) if (ShelfBookCard28(button.name)) shelf.Add(button);
            int index = 0;
            Transform recovery = content.Find("PuzzleReturnUnsaved23");
            if (recovery != null)
            {
                int old = recovery.GetSiblingIndex();
                if (old > 0) content.GetChild(old - 1).SetSiblingIndex(index++);
                recovery.SetSiblingIndex(index++);
            }
            foreach (Button button in bookOrder28) if (FeaturedBookCard28(button.name)) button.transform.SetSiblingIndex(index++);
            if (page == "puzzles")
                foreach (string name in new[] { "BrowsePuzzleCatalog35", "PuzzleCatalogHeading35", "PuzzleTypes", "PuzzleDifficulties" })
                    foreach (Transform child in content)
                        if (child.gameObject.activeSelf && child.name == name) { child.SetSiblingIndex(index++); break; }
            if (localRecordsUnreadable20) index = shelf.Count == 0 ? index : shelf[0].transform.GetSiblingIndex();
            int columns = scale > 1.25f ? 1 : 2;
            for (int i = 0; i < shelf.Count; i += columns)
            {
                RectTransform row = Rect("BookShelfRow28-" + i / columns, content); row.SetSiblingIndex(index++);
                var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 16;
                layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = layout.childForceExpandHeight = true;
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 200; bookShelves28.Add(row);
                for (int j = i; j < Math.Min(i + columns, shelf.Count); j++)
                {
                    shelf[j].transform.SetParent(row, false); LayoutElement element = shelf[j].GetComponent<LayoutElement>();
                    element.minWidth = 0; element.preferredWidth = 1; element.flexibleWidth = 1;
                }
                if (columns == 2 && i + 1 == shelf.Count) Rect("BookShelfSpacer28", row).gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            }
        }

        private void ApplyContentFinish25Presentation()
        {
            if (!ContentPage25 || content == null) return;
            canvas!.transform.Find("Background").GetComponent<Image>().color = BookPaper28;
            var stack = content.GetComponent<VerticalLayoutGroup>(); stack.padding = page == "story-page" ? new RectOffset(18, 18, 12, 20) : new RectOffset(20, 20, 12, 20); stack.spacing = 12;
            foreach (Button button in content.GetComponentsInChildren<Button>(false))
                if (catalogueCards25.TryGetValue(button, out CatalogueCard25 card)) RenderCatalogueCard25(button, card); else StyleBookButton28(button);
            foreach (Transform child in content)
            {
                if (!child.gameObject.activeSelf || !child.TryGetComponent<Text>(out Text text) || child.name == "ReadingStoryBody20") continue;
                if ((page == "story-page" || page == "story-question") && text.text.StartsWith(ReadingModeCaption() + " · ", StringComparison.Ordinal))
                { child.gameObject.SetActive(false); continue; } // Page/mode appear once in the measured reader header.
                if (text.text == "Можно читать истории и решать задачи без сети. Место чтения и решения сохраняются на устройстве; XP и Искры за них не начисляются." ||
                    text.text == "В сетевом режиме результат и награду подтверждает сервер. Если связи нет, можно продолжить без сети, без начисления награды.")
                { child.gameObject.SetActive(false); continue; } // Actual mode and its original switch action remain available.
                if (text.text == "Выбери историю и удобную подачу. Закладка сохранит место, а прочитанное можно открыть снова. Материалы беты пока проходят редактуру.")
                    text.text = "Выбери историю — закладка сохранит место.";
                else if (text.text == "Выбирай по интересу. Подсказки не уменьшают награду; решённые задачи доступны для практики.")
                    text.text = "Выбери задачу. Подсказки всегда рядом.";
                else if (text.text == "Одна история — одна закладка. Другая подача заменит место чтения, но сохранит отметку о завершении.")
                    text.text = "Другая подача заменит закладку. Отметка о прочтении останется.";
                text.font = BookFontForText28(child.name == "ContentOutcome" ? "Lora-400" : "Rubik-500", text.text); text.fontStyle = FontStyle.Normal;
                text.color = ContentSecondary25; text.lineSpacing = child.name == "ContentOutcome" ? 1.65f : 1.45f;
                if (child.name == "ContentOutcome") { text.fontSize = Mathf.RoundToInt(18 * scale); text.color = ContentInk25; }
                else if (child.name == "PuzzleSaveStatus23") { text.color = PuzzleDraftUnsaved23() ? BookCoral28 : BookTeal28; text.font = BookFont28("Rubik-700"); }
            }
            if (page == "puzzle" && contentNotice != null && !string.IsNullOrEmpty(contentNotice.text) && outcomeHeading25 == null)
            {
                outcomeHeading25 = Label("ContentOutcomeHeading25", content, "Подсказки и проверка", Mathf.RoundToInt(18 * scale));
                outcomeHeading25.font = BookFont28("Lora-700"); outcomeHeading25.color = BookTeal28;
                outcomeHeading25.transform.SetSiblingIndex(contentNotice.transform.GetSiblingIndex());
            }
            if (outcomeHeading25 != null) outcomeHeading25.gameObject.SetActive(contentNotice != null && !string.IsNullOrEmpty(contentNotice.text));
            ArrangeBookShelf28(); PrepareReadingFinish25(); Layout();
        }

        private void LayoutBookHeader28()
        {
            if (!ContentPage25 || safeRoot == null || heading == null || scroll == null || back == null) return;
            if (page == "story-page" && (story == null || presentation == null)) return; // Open may lay out once before replacing a profile's previous page.
            if (bookHeading28 == null) bookHeading28 = Label("BookChapterHeading28", safeRoot, string.Empty, 25);
            if (bookMode28 == null) bookMode28 = Label("BookMode28", safeRoot, string.Empty, 12);
            bookHeading28.text = page == "puzzles" ? "Задачи" : page == "puzzle" ? "Решаем задачу" : page == "story-page" ? story!.Title : "Истории";
            bookHeading28.font = BookFont28("Lora-700"); bookHeading28.fontSize = Mathf.RoundToInt((page == "story-page" ? 18 : 24) * scale); bookHeading28.lineSpacing = 1.22f; bookHeading28.color = ContentInk25; bookHeading28.alignment = TextAnchor.MiddleCenter;
            heading.font = BookFont28("Rubik-500"); heading.fontSize = Mathf.RoundToInt(12 * scale); heading.color = ContentInk25; heading.alignment = TextAnchor.UpperCenter;
            bool cataloguePage = page == "stories" || page == "puzzles";
            bookHeading28.gameObject.SetActive(page != "story-page"); heading.gameObject.SetActive(!cataloguePage);
            if (page == "story-page")
            { heading.font = BookFont28("Lora-700"); heading.fontSize = Mathf.RoundToInt(18 * scale); heading.lineSpacing = 1.18f; heading.alignment = TextAnchor.MiddleLeft; }
            bool offline = PreferLocalContent || credentials == null ||
                (page == "puzzle" || page == "story-question" || page == "reflection" || page == "story-result") && (localResumePractice20 || ticket == null);
            bookMode28.text = page == "story-page" ? (storyPage + 1) + " / " + presentation!.Pages.Count + (readingToolbar31 == null && ticket == null ? " · Без сети" : string.Empty)
                : offline ? "Без сети" : "С проверкой результата";
            if (page == "stories") bookMode28.text += " · " + Catalogue.Stories.Count;
            bookMode28.font = BookFont28("Rubik-500"); bookMode28.fontSize = Mathf.RoundToInt(11 * scale); bookMode28.color = BookTeal28; bookMode28.alignment = TextAnchor.MiddleCenter;
            float readerBackWidth = 48, readerBackHeight = 56;
            if (page == "story-page" && readingToolbar31 != null)
            {
                Text backLabel = back.transform.Find("Label").GetComponent<Text>(); backLabel.text = "←";
                StyleBookButton28(back); backLabel.fontSize = Mathf.RoundToInt(20 * scale);
                Top((RectTransform)back.transform, 12, 12, readerBackWidth, readerBackHeight);
                if (scale > 1.25f)
                {
                    float padX = Mathf.Max(0, backLabel.rectTransform.offsetMin.x - backLabel.rectTransform.offsetMax.x);
                    float padY = Mathf.Max(0, backLabel.rectTransform.offsetMin.y - backLabel.rectTransform.offsetMax.y);
                    readerBackWidth = Mathf.Max(48, Mathf.Ceil(backLabel.preferredWidth + padX + 4));
                    Top((RectTransform)back.transform, 12, 12, readerBackWidth, readerBackHeight);
                    backLabel.rectTransform.ForceUpdateRectTransforms();
                    readerBackHeight = Mathf.Max(56, Mathf.Ceil(backLabel.preferredHeight + padY + 4));
                    Top((RectTransform)back.transform, 12, 12, readerBackWidth, readerBackHeight);
                }
            }
            float titleLeft = page == "story-page" && readingToolbar31 != null ? Mathf.Max(76, readerBackWidth + 28) : 116;
            Text titleLabel = page == "story-page" ? heading : bookHeading28;
            Top(titleLabel.rectTransform, titleLeft, 8, -(titleLeft + 8), 40);
            float titleHeight = Mathf.Ceil(titleLabel.preferredHeight) + 4;
            if (page == "story-page" && readingToolbar31 != null && scale > 1.25f) titleHeight = Mathf.Max(titleHeight, readerBackHeight + 4);
            Top(titleLabel.rectTransform, titleLeft, 8, -(titleLeft + 8), titleHeight);
            if (page != "story-page" && !cataloguePage) Top(heading.rectTransform, 116, 12 + titleHeight, -124, Mathf.Ceil(heading.preferredHeight) + 4);
            float detailBottom = 12 + titleHeight + (page == "story-page" || cataloguePage ? 0 : Mathf.Ceil(heading.preferredHeight));
            if (page == "story-page" && readingToolbar31 != null)
            {
                if (bookMode28.transform.parent != readingToolbar31) bookMode28.transform.SetParent(readingToolbar31, false);
                bookMode28.transform.SetAsFirstSibling();
                LayoutElement pageSize = bookMode28.GetComponent<LayoutElement>() ?? bookMode28.gameObject.AddComponent<LayoutElement>();
                pageSize.minWidth = pageSize.preferredWidth = Mathf.Max(36 * scale, Mathf.Ceil(bookMode28.preferredWidth + 4)); pageSize.flexibleWidth = 0;
                readingToolbar31.anchorMin = new Vector2(0, 1); readingToolbar31.anchorMax = Vector2.one; readingToolbar31.pivot = new Vector2(.5f, 1);
                float rowHeight = Mathf.Max(scale > 1.25f ? 68 : 52, readingToolbar31.GetComponent<LayoutElement>().preferredHeight);
                readingToolbar31.anchoredPosition = new Vector2(0, -(detailBottom + 8)); readingToolbar31.sizeDelta = new Vector2(-40, rowHeight);
                Vector2 readerMaximum = scroll.viewport.offsetMax; readerMaximum.y = -(detailBottom + rowHeight + 20); scroll.viewport.offsetMax = readerMaximum;
                notice!.font = BookFont28("Rubik-500"); notice.color = BookCoral28;
                return;
            }
            Top(bookMode28.rectTransform, 20, detailBottom + 8, -40, Mathf.Ceil(bookMode28.preferredHeight) + 4);
            Vector2 maximum = scroll.viewport.offsetMax; maximum.y = -Mathf.Max(72, detailBottom + 16 + Mathf.Ceil(bookMode28.preferredHeight)); scroll.viewport.offsetMax = maximum;
            Top((RectTransform)back.transform, 12, 12, 96, 56); StyleBookButton28(back);
            back.transform.Find("Label").GetComponent<Text>().fontSize = Mathf.RoundToInt(12 * scale);
            notice!.font = BookFont28("Rubik-500"); notice.color = BookCoral28;
        }

        private bool FitContentFinish25()
        {
            if (!ContentPage25 || content == null) return false;
            Canvas.ForceUpdateCanvases(); bool changed = false;
            foreach (KeyValuePair<Button, CatalogueCard25> pair in catalogueCards25)
            {
                if (pair.Key == null || !pair.Key.gameObject.activeInHierarchy) continue;
                LayoutElement element = pair.Key.GetComponent<LayoutElement>(); float height = Mathf.Max(element.minHeight, Mathf.Ceil(pair.Value.Layout.preferredHeight + 4));
                if (Mathf.Abs(element.preferredHeight - height) > .1f) { element.preferredHeight = height; changed = true; }
            }
            foreach (RectTransform row in bookShelves28)
            {
                float height = 0; foreach (Button button in row.GetComponentsInChildren<Button>(false)) height = Mathf.Max(height, button.GetComponent<LayoutElement>().preferredHeight);
                LayoutElement element = row.GetComponent<LayoutElement>(); if (Mathf.Abs(element.preferredHeight - height) > .1f) { element.preferredHeight = height; changed = true; }
            }
            foreach (Transform child in content)
            {
                if (!child.gameObject.activeSelf || !child.TryGetComponent<LayoutElement>(out LayoutElement element)) continue;
                if (child.TryGetComponent<Button>(out Button button) && !catalogueCards25.ContainsKey(button))
                { Text label = child.Find("Label").GetComponent<Text>(); changed |= FitContentElement25(element, label, scale > 1.25f ? 68 : 52, 20); }
                else if (child.TryGetComponent<Text>(out Text text)) changed |= FitContentElement25(element, text, Mathf.Max(32 * scale, element.minHeight), 12);
            }
            return changed;
        }

        private static bool FitContentElement25(LayoutElement element, Text label, float floor, float padding)
        {
            if (label.rectTransform.rect.width <= 0) return false;
            float height = Mathf.Max(floor, Mathf.Ceil(label.preferredHeight + padding + 4));
            if (Mathf.Abs(element.preferredHeight - height) <= .1f) return false;
            element.preferredHeight = height; return true;
        }
    }
}
