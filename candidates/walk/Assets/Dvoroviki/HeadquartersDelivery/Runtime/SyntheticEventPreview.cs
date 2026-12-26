#nullable enable
#if UNITY_EDITOR || DV_OFFLINE_MVP
using System;
using Dvoroviki.ExpeditionEvents.Client;
using Dvoroviki.Headquarters.Client;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    /// <summary>Composition-only view over the accepted reader. No reader store, receipt or reward binding.</summary>
    [DisallowMultipleComponent]
    public sealed class SyntheticEventPreview : MonoBehaviour
    {
        private HeadquartersB0View? headquarters;
        private ExpeditionEventTechnicalSession? reader;
        private GameObject? overlay;
        private RectTransform? safePanel;
        private Text? boundary, body;
        private ScrollRect? scroll;
        private Button? next, reply0, reply1, catalogue, close;
        private readonly Button[] nodes = new Button[4];
        private float appliedScale = -1;
        public bool IsOpen => overlay != null && overlay.activeSelf;
        public ExpeditionEventTechnicalSession Reader => reader ?? throw new InvalidOperationException("Event preview is not prepared.");

        public void Prepare()
        {
            if (reader != null) throw new InvalidOperationException("One memory-only reader per route.");
            reader = new ExpeditionEventTechnicalSession(ExpeditionEventCatalog.LoadPinned());
        }

        public void Bind(HeadquartersB0View target)
        {
            if (reader == null || headquarters != null || target == null || target.gameObject != gameObject)
                throw new InvalidOperationException("One prepared reader and shared HQ are required.");
            headquarters = target;
            Build();
        }

        public void Open(SyntheticProfileSlot slot)
        {
            if (headquarters == null || overlay == null || IsOpen || headquarters.CurrentProfileSlot != slot)
                throw new InvalidOperationException("Preview must use the current HQ profile.");
            Reader.SelectSlot(slot == SyntheticProfileSlot.A ? TechnicalEventSlot.A : TechnicalEventSlot.B);
            overlay.SetActive(true);
            Render();
            EventSystem.current?.SetSelectedGameObject(close!.gameObject);
        }

        public void Close()
        {
            if (overlay != null) overlay.SetActive(false);
            headquarters?.RefreshSyntheticWalkRoute();
            EventSystem.current?.SetSelectedGameObject(null);
        }

        public void Preview(int index)
        {
            if (!IsOpen || index < 0 || index >= Reader.Cards.Length)
                throw new InvalidOperationException("Explicit open technical preview required.");
            // Explicit fixture snapshot, never derived from pending_review or measured steps.
            Reader.SetSnapshot(Reader.Slot, Reader.Cards[index].Threshold, true);
            Reader.Open(index);
            Render();
        }

        private void Build()
        {
            var root = new GameObject("SyntheticEventPreviewCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            overlay = root;
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            root.GetComponent<Canvas>().sortingOrder = 40;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(412, 893);
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root.transform, false);
            panel.GetComponent<Image>().color = new Color(.02f, .08f, .13f, .98f);
            safePanel = panel.GetComponent<RectTransform>();
            boundary = Label("Boundary", panel.transform, .05f, .81f, .95f, .98f);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewport.transform.SetParent(panel.transform, false);
            Place(viewport.GetComponent<RectTransform>(), .05f, .38f, .95f, .80f);
            viewport.GetComponent<Image>().color = new Color(.03f, .10f, .16f, 1f);
            body = Label("Body", viewport.transform, 0, 0, 1, 1);
            body.alignment = TextAnchor.UpperLeft;
            body.rectTransform.anchorMin = new Vector2(0, 1); body.rectTransform.anchorMax = Vector2.one;
            body.rectTransform.pivot = new Vector2(.5f, 1);
            body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = viewport.GetComponent<ScrollRect>(); scroll.viewport = viewport.GetComponent<RectTransform>();
            scroll.content = body.rectTransform; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;
            for (int i = 0; i < nodes.Length; i++)
            {
                int index = i; float left = i % 2 == 0 ? .05f : .52f; float bottom = i < 2 ? .24f : .14f;
                nodes[i] = Button("TechnicalNode" + i, panel.transform, "ТЕХ " + Reader.Cards[i].Threshold,
                    left, bottom, left + .43f, bottom + .08f, () => Preview(index));
            }
            next = Button("Next", panel.transform, "Далее", .05f, .24f, .95f, .32f, () => { Reader.Next(); Render(); });
            reply0 = Button("Reply0", panel.transform, "Ответ 1", .05f, .14f, .48f, .22f, () => { Reader.Choose(0); Render(); });
            reply1 = Button("Reply1", panel.transform, "Ответ 2", .52f, .14f, .95f, .22f, () => { Reader.Choose(1); Render(); });
            catalogue = Button("Catalogue", panel.transform, "К событиям", .05f, .03f, .48f, .11f,
                () => { Reader.BackToCatalogue(); Render(); });
            close = Button("Close", panel.transform, "Назад в штаб", .52f, .03f, .95f, .11f, Close);
            root.SetActive(false);
        }

        private void Render()
        {
            if (boundary == null || body == null) return;
            boundary.text = "INTERNAL / SYNTHETIC · ТЕСТ " + Reader.Slot +
                "\nТехнический просмотр · не награда за шаги\nСнимок прогресса: " + Reader.WeightedProgress +
                " (фикстура). +0 XP · +0 Искр. Память до закрытия сцены.";
            var card = Reader.CurrentCard;
            if (card == null)
                body.text = "Явно выберите технический узел. Это не открытие по квитанции.\n\n" +
                    string.Join("\n\n", Array.ConvertAll(Reader.Cards, x => x.Threshold + " · " + x.Title));
            else if (Reader.Page == TechnicalEventPage.Choices)
                body.text = card.Title + "\n\n1. " + card.Replies[0] + "\n\n2. " + card.Replies[1];
            else if (Reader.Page == TechnicalEventPage.Result)
                body.text = card.Title + "\n\n" + card.Outcome + "\n\n" +
                    string.Join("\n", card.Categories) + "\n" + string.Join("\n", card.WorkingLabels) +
                    (card.HasFragment ? "\n\n" + card.Fragment : string.Empty);
            else body.text = card.Title + "\n\n" + card.Panels[(int)Reader.Page - (int)TechnicalEventPage.Panel1];
            bool catalog = Reader.Page == TechnicalEventPage.Catalogue;
            foreach (Button node in nodes) node.gameObject.SetActive(catalog);
            next!.gameObject.SetActive(!catalog); next.interactable = (int)Reader.Page >= (int)TechnicalEventPage.Panel1 && (int)Reader.Page <= (int)TechnicalEventPage.Panel3;
            reply0!.gameObject.SetActive(!catalog); reply1!.gameObject.SetActive(!catalog);
            reply0.interactable = reply1.interactable = Reader.Page == TechnicalEventPage.Choices;
            catalogue!.interactable = !catalog;
            scroll!.verticalNormalizedPosition = 1;
            headquarters?.RefreshSyntheticWalkRoute();
        }

        private void Update()
        {
            if (!IsOpen || safePanel == null || Screen.width <= 0 || Screen.height <= 0) return;
            Rect safe = Screen.safeArea;
            safePanel.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            safePanel.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            safePanel.offsetMin = safePanel.offsetMax = Vector2.zero;
            float scale = headquarters == null ? 1f : headquarters.TextScale;
            if (scale == appliedScale) return;
            appliedScale = scale;
            boundary!.fontSize = Mathf.RoundToInt(15 * scale); body!.fontSize = Mathf.RoundToInt(18 * scale);
            foreach (Button button in overlay!.GetComponentsInChildren<Button>(true))
                button.GetComponentInChildren<Text>(true).fontSize = Mathf.RoundToInt(18 * scale);
        }

        private static Text Label(string name, Transform parent, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 18; text.color = Color.white; text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false; Place(text.rectTransform, x0, y0, x1, y1); return text;
        }
        private static Button Button(string name, Transform parent, string text, float x0, float y0, float x1, float y1, Action click)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
            Place(go.GetComponent<RectTransform>(), x0, y0, x1, y1);
            go.GetComponent<Image>().color = new Color(.08f, .23f, .34f, 1);
            var button = go.GetComponent<Button>(); button.onClick.AddListener(() => click());
            Label("Label", go.transform, 0, 0, 1, 1).text = text;
            go.AddComponent<HeadquartersAccessibleName>().Name = text + " · техническая фикстура";
            return button;
        }
        private static void Place(RectTransform rect, float x0, float y0, float x1, float y1)
        { rect.anchorMin = new Vector2(x0, y0); rect.anchorMax = new Vector2(x1, y1); rect.offsetMin = rect.offsetMax = Vector2.zero; }
    }
}
#endif
