#nullable enable
#if UNITY_EDITOR
using System;
using System.IO;
using System.Security;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.ExpeditionEvents.Client
{
    /// <summary>Editor-only local reader; no Android progress, server receipt or find award.</summary>
    [DisallowMultipleComponent]
    public sealed class ExpeditionEventDemoRoot : MonoBehaviour
    {
        private Guid fixtureNonce;
        private bool reopen;
        private long progressA, progressB;
        private bool confirmedA, confirmedB;
        private string ownedRoot = string.Empty;
        private string failure = string.Empty;
        private float textScale = 1f;
        private ExpeditionEventTechnicalSession? reader;
        private ExpeditionEventReaderStore? store;
        private Action<string>? storeFaultHook;
        private readonly string[] readErrors = { string.Empty, string.Empty };
        private readonly string[] saveErrors = { string.Empty, string.Empty };
        private Canvas? canvas;
        private RectTransform? panel;
        private Text? title;
        private Text? boundary;
        private Text? status;
        private Text? body;
        private ScrollRect? scroll;
        private Button? slotA, slotB, next, back, up, down, replyA, replyB;
        private readonly Button[] nodes = new Button[4];

        public bool IsReady => reader != null && canvas != null && failure.Length == 0;
        public string OwnedRoot => ownedRoot;
        public ExpeditionEventTechnicalSession Reader => reader ??
            throw new InvalidOperationException("Pinned technical reader is not composed.");
        public string VisibleBody => body == null ? string.Empty : body.text;
        public string VisibleStatus => status == null ? string.Empty : status.text;
        public float ScrollPosition => scroll == null ? 1f : scroll.verticalNormalizedPosition;

        public void SetOwnedFixture(Guid nonce, long weightedA, bool aConfirmed,
            long weightedB, bool bConfirmed, bool reopenExisting = false)
        {
            if (!Application.isPlaying || gameObject.activeInHierarchy || fixtureNonce != Guid.Empty ||
                nonce == Guid.Empty || weightedA < 0 || weightedB < 0)
                throw new InvalidOperationException("A fresh inactive synthetic event fixture is required.");
            fixtureNonce = nonce; progressA = weightedA; confirmedA = aConfirmed;
            progressB = weightedB; confirmedB = bConfirmed; reopen = reopenExisting;
        }

        private void Start()
        {
            try
            {
                if (fixtureNonce == Guid.Empty) throw new InvalidOperationException("No owned fixture nonce.");
                ownedRoot = OwnedRootFor(fixtureNonce, reopen);
                reader = new ExpeditionEventTechnicalSession(ExpeditionEventCatalog.LoadPinned());
                reader.SetSnapshot(TechnicalEventSlot.A, progressA, confirmedA);
                reader.SetSnapshot(TechnicalEventSlot.B, progressB, confirmedB);
                BuildVisuals();
                store = new ExpeditionEventReaderStore(ownedRoot,
                    point => storeFaultHook?.Invoke(point));
                LoadSavedBookmarks();
                Render();
            }
            catch (Exception error)
            {
                failure = "Техническое событие недоступно: " + error.GetType().Name;
                Debug.LogError("EVENT_CONSUMER_INTERNAL_COMPOSITION_FAIL " + error);
            }
        }

        private static string OwnedRootFor(Guid nonce, bool reopenExisting)
        {
            string temporary = Path.GetFullPath(Application.temporaryCachePath);
            string name = "DV-EVENT-CONSUMER001-" + nonce.ToString("N");
            string candidate = Path.GetFullPath(Path.Combine(temporary, name));
            if (!candidate.StartsWith(temporary + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFileName(candidate), name, StringComparison.Ordinal))
                throw new SecurityException("Event fixture path escaped temporary cache.");
            DirectoryInfo? cursor = new DirectoryInfo(candidate);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new SecurityException("Event fixture crosses a reparse point.");
                if (string.Equals(cursor.FullName, temporary,
                        StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null || reopenExisting != Directory.Exists(candidate))
                throw new IOException("The requested event fixture root is not fresh/reopenable.");
            Directory.CreateDirectory(candidate); // No profile, progress or award file is written.
            return candidate;
        }

        public void SetSyntheticSnapshotForFixture(TechnicalEventSlot slot,
            long accumulatedWeightedProgress, bool confirmed)
        {
            Reader.SetSnapshot(slot, accumulatedWeightedProgress, confirmed);
            Render();
        }

        public string BookmarkPathForFixture(TechnicalEventSlot slot) =>
            store?.JournalPath(slot) ?? throw new InvalidOperationException("Reader store is unavailable.");

        public void SetStoreFaultForFixture(Action<string>? fault) => storeFaultHook = fault;

        public void SelectSlotForFixture(TechnicalEventSlot slot)
        { SwitchSlot(slot); }

        private void LoadSavedBookmarks()
        {
            if (reader == null || store == null) return;
            foreach (TechnicalEventSlot selected in new[] { TechnicalEventSlot.A, TechnicalEventSlot.B })
            {
                try
                {
                    ExpeditionEventReaderLoad loaded = store.Load(selected);
                    if (loaded.Found) reader.RestoreBookmark(loaded.State);
                }
                catch (Exception)
                {
                    readErrors[(int)selected] = "Сохранение нельзя прочитать";
                }
            }
        }

        public void SetTextScaleForFixture(float scale)
        {
            if (scale < 1f || scale > 1.5f) throw new ArgumentOutOfRangeException(nameof(scale));
            textScale = scale;
            if (title != null) title.fontSize = Mathf.RoundToInt(21 * scale);
            if (boundary != null) boundary.fontSize = Mathf.RoundToInt(14 * scale);
            if (status != null) status.fontSize = Mathf.RoundToInt(15 * scale);
            if (body != null) body.fontSize = Mathf.RoundToInt(18 * scale);
            foreach (Button button in nodes)
                if (button != null) button.GetComponentInChildren<Text>(true).fontSize = Mathf.RoundToInt(15 * scale);
            foreach (Button? button in new[] { slotA, slotB, next, back, up, down, replyA, replyB })
                if (button != null) button.GetComponentInChildren<Text>(true).fontSize = Mathf.RoundToInt(15 * scale);
            Render();
        }

        private void CommitReaderAction(Action action)
        {
            if (reader == null || readErrors[(int)reader.Slot].Length != 0) return;
            try
            {
                CaptureScrollPosition();
                action();
                Render();
                PersistCurrent();
            }
            catch (Exception)
            {
                saveErrors[(int)reader.Slot] = "Действие не выполнено";
                Render();
            }
        }

        private void SwitchSlot(TechnicalEventSlot selected)
        {
            if (reader == null || reader.Slot == selected) return;
            if (!CaptureAndPersistCurrent()) return;
            reader.SelectSlot(selected);
            Render();
        }

        private void CaptureScrollPosition()
        {
            if (reader == null || scroll == null || reader.Page == TechnicalEventPage.Catalogue ||
                readErrors[(int)reader.Slot].Length != 0) return;
            reader.SetScrollPosition(Mathf.Clamp01(scroll.verticalNormalizedPosition));
        }

        private bool CaptureAndPersistCurrent()
        {
            if (reader == null) return false;
            try
            {
                CaptureScrollPosition();
                return PersistCurrent();
            }
            catch (Exception)
            {
                saveErrors[(int)reader.Slot] = "Позиция не сохранена";
                Render();
                return false;
            }
        }

        private bool PersistCurrent()
        {
            if (reader == null || store == null) return false;
            int index = (int)reader.Slot;
            if (readErrors[index].Length != 0 || !reader.Confirmed) return true;
            if (saveErrors[index].Length != 0) return false;
            ExpeditionEventReaderState proposed = reader.ExportBookmark(reader.Slot);
            if (reader.Page == TechnicalEventPage.Catalogue && proposed.EventIndex >= 0)
                return true; // Temporarily locked: retain the last valid bookmark untouched.
            try
            {
                ExpeditionEventReaderState persisted = store.Save(proposed);
                reader.AcceptPersistedRevision(persisted);
                return true;
            }
            catch (Exception)
            {
                saveErrors[index] = "Позиция не сохранена";
                Render();
                return false;
            }
        }

        private void BuildVisuals()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) throw new InvalidOperationException("Technical font unavailable.");
            var root = new GameObject("ExpeditionEventCanvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(412f, 893f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            var sheet = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            sheet.transform.SetParent(root.transform, false);
            panel = sheet.GetComponent<RectTransform>();
            Image background = sheet.GetComponent<Image>();
            background.color = new Color(.025f, .085f, .14f, 1f);
            title = Label("Title", sheet.transform, font, 21, TextAnchor.MiddleCenter,
                new Vector2(.06f, .87f), new Vector2(.94f, .97f));
            boundary = Label("Boundary", sheet.transform, font, 14, TextAnchor.MiddleCenter,
                new Vector2(.06f, .80f), new Vector2(.94f, .86f));
            status = Label("Status", sheet.transform, font, 15, TextAnchor.MiddleCenter,
                new Vector2(.06f, .72f), new Vector2(.94f, .79f));

            var scrollObject = new GameObject("BodyScroll", typeof(RectTransform), typeof(ScrollRect));
            scrollObject.transform.SetParent(sheet.transform, false);
            Put(scrollObject.GetComponent<RectTransform>(), new Vector2(.06f, .32f), new Vector2(.94f, .71f));
            scroll = scrollObject.GetComponent<ScrollRect>();
            var trigger = scrollObject.AddComponent<EventTrigger>();
            var completedDrag = new EventTrigger.Entry { eventID = EventTriggerType.EndDrag };
            completedDrag.callback.AddListener(_ => CaptureAndPersistCurrent());
            trigger.triggers.Add(completedDrag);
            var completedWheel = new EventTrigger.Entry { eventID = EventTriggerType.Scroll };
            completedWheel.callback.AddListener(_ => CaptureAndPersistCurrent());
            trigger.triggers.Add(completedWheel);
            scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollObject.transform, false);
            Put(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            Image maskImage = viewport.GetComponent<Image>();
            maskImage.color = new Color(1f, 1f, 1f, .01f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            body = Label("BodyText", content.transform, font, 18, TextAnchor.UpperLeft,
                Vector2.zero, Vector2.one);
            body.verticalOverflow = VerticalWrapMode.Overflow;
            scroll.viewport = viewport.GetComponent<RectTransform>(); scroll.content = contentRect;

            slotA = Action("SlotA", sheet.transform, font, "ТЕСТ A", new Vector2(.07f, .04f), new Vector2(.46f, .11f));
            slotB = Action("SlotB", sheet.transform, font, "ТЕСТ B", new Vector2(.54f, .04f), new Vector2(.93f, .11f));
            slotA.onClick.AddListener(() => SwitchSlot(TechnicalEventSlot.A));
            slotB.onClick.AddListener(() => SwitchSlot(TechnicalEventSlot.B));
            for (int i = 0; i < nodes.Length; i++)
            {
                int index = i;
                float bottom = .62f - i * .09f;
                nodes[i] = Action("Node" + i, sheet.transform, font, string.Empty,
                    new Vector2(.07f, bottom), new Vector2(.93f, bottom + .075f));
                nodes[i].onClick.AddListener(() => CommitReaderAction(() => Reader.Open(index)));
            }
            replyA = Action("Reply0", sheet.transform, font, string.Empty,
                new Vector2(.07f, .23f), new Vector2(.93f, .30f));
            replyB = Action("Reply1", sheet.transform, font, string.Empty,
                new Vector2(.07f, .14f), new Vector2(.93f, .21f));
            replyA.onClick.AddListener(() => CommitReaderAction(() => Reader.Choose(0)));
            replyB.onClick.AddListener(() => CommitReaderAction(() => Reader.Choose(1)));
            next = Action("Next", sheet.transform, font, "Далее", new Vector2(.50f, .14f), new Vector2(.93f, .21f));
            next.onClick.AddListener(() => CommitReaderAction(Reader.Next));
            back = Action("Back", sheet.transform, font, "В каталог", new Vector2(.07f, .04f), new Vector2(.93f, .11f));
            back.onClick.AddListener(() => CommitReaderAction(Reader.BackToCatalogue));
            up = Action("ScrollUp", sheet.transform, font, "Выше", new Vector2(.07f, .23f), new Vector2(.48f, .30f));
            down = Action("ScrollDown", sheet.transform, font, "Ниже", new Vector2(.52f, .23f), new Vector2(.93f, .30f));
            up.onClick.AddListener(() => ScrollBy(.4f));
            down.onClick.AddListener(() => ScrollBy(-.4f));
            ApplySafeArea();
        }

        private void ScrollBy(float delta)
        {
            if (scroll == null || reader == null || readErrors[(int)reader.Slot].Length != 0) return;
            float visibleBeforeLayout = scroll.verticalNormalizedPosition;
            if (delta < 0f && Mathf.Approximately(visibleBeforeLayout, 0f) ||
                delta > 0f && Mathf.Approximately(visibleBeforeLayout, 1f))
                return; // Already at the visible boundary; layout may report a different later value.
            Canvas.ForceUpdateCanvases();
            float before = scroll.verticalNormalizedPosition;
            float nextPosition = Mathf.Clamp01(before + delta);
            scroll.verticalNormalizedPosition = nextPosition;
            if (Mathf.Approximately(scroll.verticalNormalizedPosition, before))
                return; // The viewport did not move even after the requested position was applied.
            CaptureAndPersistCurrent();
            Render();
        }

        private void Render()
        {
            if (reader == null || title == null || status == null || boundary == null ||
                body == null || scroll == null || next == null || back == null ||
                replyA == null || replyB == null || up == null || down == null ||
                slotA == null || slotB == null) return;
            boundary.text = "ТЕХНИЧЕСКИЙ ПРОСМОТР · ПРОГРЕСС ТЕСТОВЫЙ";
            slotA.interactable = reader.Slot != TechnicalEventSlot.A;
            slotB.interactable = reader.Slot != TechnicalEventSlot.B;
            int selected = (int)reader.Slot;
            bool refused = readErrors[selected].Length != 0;
            bool catalogue = refused || reader.Page == TechnicalEventPage.Catalogue;
            slotA.gameObject.SetActive(catalogue); slotB.gameObject.SetActive(catalogue);
            for (int i = 0; i < nodes.Length; i++)
            {
                ExpeditionEventCard card = reader.Cards[i];
                Text label = nodes[i].GetComponentInChildren<Text>(true);
                label.text = card.Threshold + " · " + card.Title +
                    (refused ? " · НЕДОСТУПНО" : reader.CanOpen(i) ? " · ОТКРЫТЬ" : " · ЗАКРЫТО");
                nodes[i].interactable = !refused && reader.CanOpen(i);
                nodes[i].gameObject.SetActive(catalogue);
            }
            scroll.gameObject.SetActive(!catalogue);
            next.gameObject.SetActive(!catalogue && reader.Page != TechnicalEventPage.Choices &&
                reader.Page != TechnicalEventPage.Result);
            back.gameObject.SetActive(!catalogue);
            bool choices = reader.Page == TechnicalEventPage.Choices;
            replyA.gameObject.SetActive(choices); replyB.gameObject.SetActive(choices);
            up.gameObject.SetActive(!catalogue && !choices);
            down.gameObject.SetActive(!catalogue && !choices);
            if (catalogue)
            {
                title.text = "МЕЛОВЫЕ КВАРТАЛЫ";
                status.text = refused ? "ТЕСТ " + reader.Slot + " · " + readErrors[selected] :
                    "ТЕСТ " + reader.Slot + " · " + reader.WeightedProgress +
                    " накопленного взвешенного прогресса" +
                    (reader.Confirmed ? "" : " · НЕ ПОДТВЕРЖДЕНО");
                body.text = string.Empty;
            }
            else
            {
                ExpeditionEventCard card = reader.CurrentCard ??
                    throw new InvalidOperationException("No pinned event selected.");
                title.text = card.Title;
                if (reader.Page >= TechnicalEventPage.Panel1 && reader.Page <= TechnicalEventPage.Panel3)
                {
                    int panelIndex = (int)reader.Page - 1;
                    status.text = "ТЕСТ " + reader.Slot + " · Панель " + (panelIndex + 1) + "/3";
                    body.text = card.Panels[panelIndex];
                }
                else if (choices)
                {
                    status.text = "ТЕСТ " + reader.Slot + " · две равнозначные реплики";
                    body.text = card.Panels[2];
                    replyA.GetComponentInChildren<Text>(true).text = card.Replies[0];
                    replyB.GetComponentInChildren<Text>(true).text = card.Replies[1];
                }
                else
                {
                    status.text = "ТЕСТ " + reader.Slot + " · итог · +0 XP · +0 Искр · НЕТ ВЫДАЧИ";
                    string finds = string.Empty;
                    for (int i = 0; i < card.Categories.Length; i++)
                        finds += "\n• " + card.Categories[i] +
                            (card.WorkingLabels[i].Length == 0 ? string.Empty :
                                " — «" + card.WorkingLabels[i] + "»");
                    body.text = card.Outcome + "\n\nКатегории находок (предпросмотр, не выдано):" +
                        finds + (card.HasFragment ? "\n\nПолный фрагмент истории:\n" + card.Fragment : string.Empty);
                }
            }
            if (saveErrors[selected].Length != 0)
                status.text = "ТЕСТ " + reader.Slot + " · " + saveErrors[selected];
            if (!catalogue)
                RefreshScroll();
        }

        private void RefreshScroll()
        {
            if (scroll == null || body == null) return;
            Canvas.ForceUpdateCanvases();
            Rect viewport = scroll.viewport.rect;
            float width = Mathf.Max(1f, viewport.width);
            PutTop(body.rectTransform, 8f, 8f, Mathf.Max(1f, width - 16f), 1f);
            Canvas.ForceUpdateCanvases();
            float height = Mathf.Max(viewport.height, body.preferredHeight + 16f);
            PutTop(scroll.content, 0f, 0f, width, height);
            PutTop(body.rectTransform, 8f, 8f, Mathf.Max(1f, width - 16f), height - 16f);
            scroll.verticalNormalizedPosition = reader?.ScrollPosition ?? 1f;
        }

        private void Update()
        {
            if (panel != null) ApplySafeArea();
        }

        private void ApplySafeArea()
        {
            if (panel == null || Screen.width <= 0 || Screen.height <= 0) return;
            Rect safe = Screen.safeArea;
            panel.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            panel.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            panel.offsetMin = Vector2.zero; panel.offsetMax = Vector2.zero;
        }

        private static Text Label(string name, Transform parent, Font font, int size,
            TextAnchor alignment, Vector2 minimum, Vector2 maximum)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Text));
            child.transform.SetParent(parent, false);
            Put(child.GetComponent<RectTransform>(), minimum, maximum);
            Text text = child.GetComponent<Text>(); text.font = font; text.fontSize = size;
            text.color = Color.white; text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private static Button Action(string name, Transform parent, Font font,
            string label, Vector2 minimum, Vector2 maximum)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            child.transform.SetParent(parent, false);
            Put(child.GetComponent<RectTransform>(), minimum, maximum);
            child.GetComponent<Image>().color = new Color(.075f, .21f, .32f, 1f);
            Label("Label", child.transform, font, 15, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one).text = label;
            return child.GetComponent<Button>();
        }

        private static void Put(RectTransform rect, Vector2 minimum, Vector2 maximum)
        {
            rect.anchorMin = minimum; rect.anchorMax = maximum;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        }

        private static void PutTop(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }

}
#endif
