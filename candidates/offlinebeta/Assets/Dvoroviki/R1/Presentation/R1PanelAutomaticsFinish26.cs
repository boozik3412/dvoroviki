#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private long auto26Generation = -1;
        private RectTransform? auto26Stage;
        private bool auto26StageBuilder;
        private RectTransform? auto28Budget;
        private Image? auto28Header;
        private Text? auto28Title;
        private RectTransform? auto28Footer;
        private Text? auto31SaveState;
        private Image? auto31OfflineChip;
        private RawImage? auto29Environment;
        private Image? auto29Sign;
        private Image? auto29ProgramPlate;
        private RectTransform? auto29ProgramFirst, auto29ProgramLast;
        private bool ArenaProgram29 => page == "auto-replay" || page == "match" && !auto26StageBuilder;
        private readonly Dictionary<Text, string> auto26ModuleCopy = new Dictionary<Text, string>();
        private object? auto32Owner;
        private int auto32Reveal;
        private RectTransform? auto32Sections, auto32CommandGroup, auto32DrawerContent;
        private Image? auto32Drawer, auto32Scrim;
        private ScrollRect? auto32DrawerScroll;
        private Button? auto32Close, auto32ReturnFocus, auto34Games;
        private Func<bool>? auto32ViewCurrent;
        private Text? auto32BudgetValue, auto32ModuleValue;
        private readonly List<Transform> auto32ModuleRows = new List<Transform>();
        private readonly List<Transform> auto32ProgramTools = new List<Transform>();
        private readonly Dictionary<string, Button> auto32Points = new Dictionary<string, Button>();
        private readonly List<Button> auto32GroupNavigation = new List<Button>();
        private bool RobotFocus32 => page == "auto-local-draft20" && auto26StageBuilder && draft20Blueprint != null && draft20Record?.CanWrite == true;
        private string Auto31DraftSaveCaption => draft21ExplicitSaveResult == Draft21ExplicitSaveResult.Saved ? "СОХРАНЕНО" :
            draft21ExplicitSaveResult == Draft21ExplicitSaveResult.Failed ? "ПОВТОРИТЬ" : "СОХРАНИТЬ ЧЕРНОВИК";

        private void ResetAutomaticsFinish26()
        {
            if (auto28Budget != null && auto28Budget.parent == safeRoot)
            { auto28Budget.gameObject.SetActive(false); Destroy(auto28Budget.gameObject); }
            auto26Stage = null; auto28Budget = null;
            if (auto32Drawer != null) { auto32Drawer.gameObject.SetActive(false); Destroy(auto32Drawer.gameObject); }
            if (auto32Scrim != null) { auto32Scrim.gameObject.SetActive(false); Destroy(auto32Scrim.gameObject); }
            auto32Drawer = auto32Scrim = null; auto32DrawerContent = auto32CommandGroup = null;
            auto32DrawerScroll = null; auto32Close = auto34Games = null; auto32ViewCurrent = null;
            auto32BudgetValue = auto32ModuleValue = null;
            auto32Sections = null; auto32ModuleRows.Clear(); auto32ProgramTools.Clear(); auto32Points.Clear(); auto32GroupNavigation.Clear();
            if (page != "auto-local-draft20" && page != "auto-local-card20")
            { auto32Owner = null; auto32Reveal = 0; }
            auto29ProgramPlate = null; auto29ProgramFirst = auto29ProgramLast = null;
            if (auto29Environment != null) { auto29Environment.gameObject.SetActive(false); Destroy(auto29Environment.gameObject); }
            auto29Environment = null;
            if (auto28Footer != null) { auto28Footer.gameObject.SetActive(false); Destroy(auto28Footer.gameObject); }
            auto28Footer = null; auto31SaveState = null;
            if (auto31OfflineChip != null) { auto31OfflineChip.gameObject.SetActive(false); Destroy(auto31OfflineChip.gameObject); }
            auto31OfflineChip = null;
            if (auto28Header != null) { auto28Header.gameObject.SetActive(false); Destroy(auto28Header.gameObject); }
            auto28Header = null; auto28Title = null; auto29Sign = null;
            if (back != null)
            {
                AutomaticsPressFeedback26.RestoreMaterialPlate(back.GetComponent<Image>());
                AutomaticsPressFeedback26 persistent = back.GetComponent<AutomaticsPressFeedback26>();
                if (persistent != null) persistent.PresentationEnabled = false;
            }
            if (auto26Generation < 0) return;
            auto26Generation = -1; auto26ModuleCopy.Clear();
            if (content != null && content.TryGetComponent<VerticalLayoutGroup>(out VerticalLayoutGroup stack))
            { stack.padding = new RectOffset(8, 8, 8, 8); stack.spacing = 8; stack.childForceExpandWidth = true; stack.childAlignment = TextAnchor.UpperLeft; }
            if (heading != null) heading.fontStyle = FontStyle.Normal;
        }

        private static void Auto26Surface(Image image, string skin)
        {
            AutomaticsPressFeedback26.RestoreMaterialPlate(image);
            if (image.transform.Find("ArenaProgramRow29") != null)
            {
                // Plain live rows inside one outer plaque. Replay continues to author this same Image's active tint.
                image.sprite = null; image.type = UnityEngine.UI.Image.Type.Simple;
                return;
            }
            Sprite sprite = Resources.Load<Sprite>("UiAutomaticsFinish26/skins/" + skin);
            if (sprite == null) UIReference24Visuals.Surface(image, skin);
            else
            {
                image.sprite = sprite; image.type = UnityEngine.UI.Image.Type.Sliced; image.color = Color.white;
                image.preserveAspect = false; image.fillCenter = true; image.pixelsPerUnitMultiplier = 1;
            }
            // Only owned transient controls lose the legacy outline/shadow beneath their single face.
            if (image.name.StartsWith("Auto32", StringComparison.Ordinal) || image.name == "Draft20Save" ||
                image.name.StartsWith("Draft20Module-", StringComparison.Ordinal) || image.name.StartsWith("AutoModule-", StringComparison.Ordinal))
                foreach (BaseMeshEffect decoration in image.GetComponents<BaseMeshEffect>()) decoration.enabled = false;
            // The controls keep their exact roots/hit areas; quieter native skins remove stacked material gutters.
            if (image.name.StartsWith("Auto32", StringComparison.Ordinal) ||
                image.name.StartsWith("Draft20Module-", StringComparison.Ordinal) || image.name.StartsWith("AutoModule-", StringComparison.Ordinal) ||
                image.name == "Draft20Card-0" || image.name == "Draft20Card-1" || image.name == "Draft20Save" || image.name == "AutoHeadingPlate28") return;
            string? material = skin.StartsWith("ivory-", StringComparison.Ordinal) ? "ivory" :
                skin.StartsWith("navy-", StringComparison.Ordinal) ? "navy" : skin.StartsWith("cobalt-", StringComparison.Ordinal) ? "cobalt" : null;
            Sprite? plate = material == null ? null : Resources.Load<Sprite>("UiAutomaticsFinish26/materials/" + material);
            Color tint = skin == "ivory-selected" ? new Color(.86f, .93f, 1, 1) :
                skin == "ivory-error" ? new Color(1, .9f, .86f, 1) : skin == "ivory-success" ? new Color(.92f, 1, .92f, 1) : Color.white;
            AutomaticsPressFeedback26.BindMaterialPlate(image, plate, tint);
        }

        private void PrepareAutoBackdrop29()
        {
            if (canvas == null || auto29Environment != null) return;
            Texture2D texture = Resources.Load<Texture2D>("UiPolish28/auto/courtyard-environment");
            if (texture == null) return; // Original procedural preview and solid UI remain the fallback together.
            RectTransform rect = Rect("AutomaticsScreenEnvironment29", canvas.transform);
            auto29Environment = rect.gameObject.AddComponent<RawImage>();
            auto29Environment.texture = texture; auto29Environment.raycastTarget = false;
            Transform background = canvas.transform.Find("Background");
            rect.SetSiblingIndex(background != null ? background.GetSiblingIndex() + 1 : 0);
            Stretch(rect); FitAutoBackdrop29();
        }

        private void FitAutoBackdrop29()
        {
            if (auto29Environment == null || auto29Environment.texture == null) return;
            // A single screen-space cover: scrolling content, stage and footer never crop their own courtyard.
            Rect rect = auto29Environment.rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            float aspect = rect.width / rect.height;
            float imageAspect = (float)auto29Environment.texture.width / auto29Environment.texture.height;
            Vector2 size = aspect > imageAspect ? new Vector2(1, imageAspect / aspect) : new Vector2(aspect / imageAspect, 1);
            auto29Environment.uvRect = new Rect((1 - size.x) * .5f, (1 - size.y) * .5f, size.x, size.y);
        }

        private static void Auto26ButtonSurface(Button button, string skin)
        {
            AutomaticsPressFeedback26.RestoreMaterialPlate(button.GetComponent<Image>());
            UIReference24Visuals.ButtonSurface(button, skin);
            Auto26Surface(button.GetComponent<Image>(), skin);
            ColorBlock colors = button.colors;
            colors.pressedColor = new Color(.93f, .93f, .93f, 1);
            colors.highlightedColor = new Color(.97f, .99f, 1, 1); button.colors = colors;
        }

        private void PrepareArenaProgram29()
        {
            if (!ArenaProgram29 || content == null || auto29ProgramPlate != null) return;
            Sprite sprite = Resources.Load<Sprite>("UiRevision29/auto/arena-program-transparent");
            if (sprite == null) return;
            foreach (Transform child in content)
                if (child.gameObject.activeSelf && ProgramCard07Identity(child.name, out _, out bool localCard) && !localCard)
                { if (auto29ProgramFirst == null) auto29ProgramFirst = (RectTransform)child; auto29ProgramLast = (RectTransform)child; }
            if (auto29ProgramFirst == null || auto29ProgramLast == null) return;
            auto29ProgramPlate = Image("ArenaProgramPlate29", content, Color.white);
            auto29ProgramPlate.sprite = sprite; auto29ProgramPlate.type = UnityEngine.UI.Image.Type.Sliced;
            auto29ProgramPlate.raycastTarget = false;
            auto29ProgramPlate.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            auto29ProgramPlate.transform.SetSiblingIndex(auto29ProgramFirst.GetSiblingIndex());
            RectTransform before = Rect("ArenaProgramTopSpace29", content), after = Rect("ArenaProgramBottomSpace29", content);
            before.gameObject.AddComponent<LayoutElement>().preferredHeight = 10;
            after.gameObject.AddComponent<LayoutElement>().preferredHeight = 10;
            before.SetSiblingIndex(auto29ProgramFirst.GetSiblingIndex()); after.SetSiblingIndex(auto29ProgramLast.GetSiblingIndex() + 1);
            foreach (Transform child in content)
                if (child.gameObject.activeSelf && ProgramCard07Identity(child.name, out _, out bool localCard) && !localCard)
                {
                    Image row = child.GetComponent<Image>(); Transform oldPlate = child.Find("Auto26MaterialPlate");
                    Color tint = oldPlate != null && oldPlate.gameObject.activeSelf ? oldPlate.GetComponent<Image>().color : Color.white;
                    AutomaticsPressFeedback26.RestoreMaterialPlate(row);
                    row.sprite = null; row.type = UnityEngine.UI.Image.Type.Simple;
                    row.color = tint * autoPaper;
                    Rect("ArenaProgramRow29", child).gameObject.SetActive(false);
                }
            // Original program rows stay direct content children, with exact IDs, order, callbacks and live measurements.
        }

        private void FitArenaProgram29()
        {
            if (auto29ProgramPlate == null || auto29ProgramFirst == null || auto29ProgramLast == null || content == null) return;
            var corners = new Vector3[4]; auto29ProgramFirst.GetWorldCorners(corners);
            float top = content.InverseTransformPoint(corners[1]).y + 10;
            auto29ProgramLast.GetWorldCorners(corners); float bottom = content.InverseTransformPoint(corners[0]).y - 10;
            RectTransform rect = auto29ProgramPlate.rectTransform;
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, 1);
            rect.anchoredPosition = new Vector2(0, top); rect.sizeDelta = new Vector2(-8, Mathf.Max(1, top - bottom));
        }

        private void ApplyAutomaticsFinish26()
        {
            if (!autoStyle || content == null) return;
            if (auto26Generation != socialViewGeneration)
            {
                auto26Generation = socialViewGeneration; auto26ModuleCopy.Clear();
                ArrangeLocalModules26();
                PrepareArenaProgram29();
                Transform budget = content.Find("AutomaticsBudget");
                Transform stage = content.Find("AutomaticsLive3DFrame");
                if (budget != null && stage != null)
                {
                    if (budget.Find("BuildProblem") == null)
                    {
                        auto28Budget = (RectTransform)budget; budget.SetParent(stage, false);
                        LayoutElement budgetLayout = budget.GetComponent<LayoutElement>() ?? budget.gameObject.AddComponent<LayoutElement>();
                        budgetLayout.ignoreLayout = true; stage.SetSiblingIndex(0);
                    }
                    else { budget.SetSiblingIndex(0); stage.SetSiblingIndex(1); }
                    Image frame = stage.GetComponent<Image>(); AutomaticsPressFeedback26.RestoreMaterialPlate(frame);
                    frame.sprite = null; frame.color = Color.clear;
                }
                else if (stage != null)
                {
                    int order = 0; Transform hud = content.Find("AutomaticsTeamHUD"), clock = content.Find("AutomaticsClock");
                    if (hud != null) hud.SetSiblingIndex(order++);
                    if (clock != null) clock.SetSiblingIndex(order++);
                    stage.SetSiblingIndex(order++); Transform progress = content.Find("TickProgress");
                    if (progress != null) progress.SetSiblingIndex(order);
                }
            }
            if (auto26Stage != null)
            {
                Image frame = auto26Stage.GetComponent<Image>();
                AutomaticsPressFeedback26.RestoreMaterialPlate(frame); frame.sprite = null; frame.color = Color.clear;
            }
            heading!.fontStyle = FontStyle.Bold;
            if (content.TryGetComponent<VerticalLayoutGroup>(out VerticalLayoutGroup stack))
            { stack.padding = new RectOffset(12, 12, 8, 12); stack.spacing = 8; }
            foreach (Button button in canvas!.GetComponentsInChildren<Button>(false))
            {
                if (!button.transform.IsChildOf(content) && (auto28Footer == null || !button.transform.IsChildOf(auto28Footer))) continue;
                bool primary = button.name == "Ready" || button.name == "Draft20Save" || button.name == "MatchReplay";
                AutomaticsPressFeedback26.Attach(button, primary);
                Text? ordinary = button.transform.Find("Label")?.GetComponent<Text>();
                if (button.name == "Draft20Save" && ordinary != null)
                    ordinary.text = Auto31DraftSaveCaption;
                if (ordinary != null && ordinary.gameObject.activeSelf)
                { ordinary.font = BookFontForText28(primary ? "Rubik-800" : "Rubik-700", ordinary.text); ordinary.fontStyle = FontStyle.Normal; }
                if (primary && ordinary != null)
                { ordinary.fontSize = Mathf.RoundToInt((RobotFocus32 && button.name == "Draft20Save" ? 16 : 19) * scale); button.GetComponent<LayoutElement>().minHeight = Mathf.Max(58, button.GetComponent<LayoutElement>().minHeight); }
                string prefix = button.name.StartsWith("Draft20Module-", StringComparison.Ordinal) ? "Draft20Module-" :
                    button.name.StartsWith("AutoModule-", StringComparison.Ordinal) ? "AutoModule-" : string.Empty;
                if (prefix.Length == 0) continue;
                Text label = button.transform.Find(prefix == "Draft20Module-" ? "Label" : "ModuleName").GetComponent<Text>();
                if (!auto26ModuleCopy.TryGetValue(label, out string raw)) { raw = label.text; auto26ModuleCopy[label] = raw; }
                label.font = BookFont28("Rubik-500"); label.fontStyle = FontStyle.Normal;
                label.fontSize = Mathf.RoundToInt(14 * scale); label.color = autoInk; label.alignment = TextAnchor.MiddleLeft;
                label.lineSpacing = 1.2f;
                int firstSplit = raw.IndexOf(" · ", StringComparison.Ordinal);
                int split = prefix == "Draft20Module-" ? firstSplit < 0 ? -1 : raw.IndexOf(" · ", firstSplit + 3, StringComparison.Ordinal) : raw.IndexOf('\n');
                if (split > 0 && raw.IndexOfAny(new[] { '<', '>' }) < 0)
                {
                    string tail = raw.Substring(split + (prefix == "Draft20Module-" ? 3 : 1));
                    if (tail == "добавить бесплатно") tail = "Добавить";
                    label.supportRichText = true;
                    label.text = "<b>" + raw.Substring(0, split) + "</b>" + (button.name.EndsWith("-dash", StringComparison.Ordinal) ? " · " : "\n") +
                        "<size=" + Mathf.RoundToInt(12 * scale) + ">" + tail + "</size>";
                }
                label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(68, 12); label.rectTransform.offsetMax = new Vector2(-12, -12);
                if (button.name.EndsWith("-dash", StringComparison.Ordinal))
                { label.rectTransform.offsetMin = new Vector2(68, 6); label.rectTransform.offsetMax = new Vector2(-12, -6); }
                string module = button.name.Substring(prefix.Length);
                if (module == "dash" && button.transform.Find("Icon-dash") == null && Resources.Load<Sprite>("UiAutomaticsFinish26/modules/dash") == null)
                    AutoModuleIcon(button.transform, module, autoBlue); // Preserve the original dash visual only when the candidate sprite is unavailable.
                UIReference24ModuleIcon.Attach(button, module);
            }
            foreach (Transform child in content)
                if (child.TryGetComponent<Text>(out Text paragraph))
                {
                    paragraph.font = BookFont28("Rubik-400"); paragraph.fontStyle = FontStyle.Normal;
                    string raw = paragraph.text;
                    if (raw == "ЛОКАЛЬНЫЙ ЧЕРНОВИК · БЕЗ БОЯ И НАГРАД" ||
                        raw == "Собери базового робота из бесплатных модулей и задай две карточки по порядку. Здесь нет боя с ботом, XP и Искр. Для настоящего боя нужны два игрока и подтверждение сервера." ||
                        raw == "Изменения сохраняются после выбора. Даже недопустимая сборка остаётся черновиком: исправь отмеченные причины перед применением в матче." ||
                        raw == "Последние изменения пока только на экране. Повтори сохранение или явно открой сохранённый вариант.")
                    { child.gameObject.SetActive(false); continue; }
                    if (raw == "ЗАПИСЬ БОЯ · НАГРАДА НЕ НАЧИСЛЯЕТСЯ ПОВТОРНО") paragraph.text = "Повтор · без повторной награды";
                    else if (raw == "МОДУЛИ · ЦЕНА В БЮДЖЕТЕ, НЕ ПОКУПКА" || raw == "МОДУЛИ · СИНИЕ УСТАНОВЛЕНЫ") paragraph.text = "Модули";
                    else if (raw == "ПРОГРАММА · ПЕРВАЯ ПОДХОДЯЩАЯ КАРТОЧКА" || raw == "ПРОГРАММА · КОСНИСЬ КАРТОЧКИ" || raw == "ТВОЯ ПРОГРАММА") paragraph.text = "Команды · по порядку";
                    else if (raw == "РОБОТЫ ДЕЙСТВУЮТ САМИ · ПЕРВАЯ ПОДХОДЯЩАЯ КАРТОЧКА") paragraph.text = "Роботы действуют сами";
                    else if (raw == "Проверяем карточку 1, затем 2. Робот берёт первую с подходящим условием. Если для неё не хватило энергии, он ждёт, а не переходит к следующей.")
                        paragraph.text = "Робот выбирает первую подходящую команду. Если энергии не хватит — ждёт.";
                    else if (raw == "Число на плитке — цена установки. Движение и импульс обязательны; всего не больше 4 модулей и бюджета 10.")
                        paragraph.text = "До 4 модулей и бюджета 10. Движение и импульс — основные.";
                    else if (raw == "ПОСЛЕ ГОТОВНОСТИ ПРОГРАММА ЗАКРЫТА ДЛЯ ИЗМЕНЕНИЙ")
                        paragraph.text = "После готовности сборку уже нельзя менять.";
                    if (paragraph.text == "Модули" || paragraph.text == "Команды · по порядку")
                    { paragraph.font = BookFont28("Rubik-700"); paragraph.fontSize = Mathf.RoundToInt((ArenaProgram29 ? 15 : 16) * scale); }
                }
            if (page == "auto-local-draft20" && draft20Record?.CanWrite == true && !draft20Unsaved &&
                (draft20Status == draft20Record.Message || draft20Status == "Черновик сохранён на этом устройстве для текущего профиля. Для боя его ещё должен принять сервер."))
                foreach (Transform child in content)
                    if (child.name == "AutomaticsStatus" && child.Find("Status")?.GetComponent<Text>().text == draft20Status)
                        child.gameObject.SetActive(false); // Ordinary state moves to the quiet header; errors/unknown records stay visible.
            PrepareAutoFooter28();
            PrepareRobotFocus32();
            // Earlier paragraph/banner bounds use generic Measure; fit their actual wrap after composition.
            Layout();
            if (page == "auto-local-draft20" && draft21ExplicitSaveResult != Draft21ExplicitSaveResult.None)
            {
                Transform save = content.Find("Draft20Save");
                if (save != null) Reveal(save);
            }
        }

        private void PrepareRobotFocus32()
        {
            if (!RobotFocus32 || content == null || safeRoot == null || auto26Stage == null || auto32Sections != null) return;
            if (!ReferenceEquals(auto32Owner, local)) { auto32Owner = local; auto32Reveal = 0; auto32ReturnFocus = null; }
            long view = socialViewGeneration; object? owner = local; object? blueprint = draft20Blueprint;
            Func<bool> socialView = CaptureSocialView(false);
            bool Current() => this != null && isActiveAndEnabled && socialView() && Draft20Context() && view == socialViewGeneration &&
                ReferenceEquals(local, owner) && ReferenceEquals(draft20Blueprint, blueprint);
            auto32ViewCurrent = Current;
            auto26Stage.SetSiblingIndex(0);
            Image commandBase = Image("Auto32CommandGroup", content, new Color32(255, 247, 232, 255)); commandBase.raycastTarget = false;
            auto32CommandGroup = commandBase.rectTransform; auto32CommandGroup.SetSiblingIndex(1);
            var commandLayout = auto32CommandGroup.gameObject.AddComponent<VerticalLayoutGroup>();
            commandLayout.spacing = scale > 1.25f ? 8 : 6; commandLayout.childControlWidth = commandLayout.childControlHeight = true;
            commandLayout.childForceExpandHeight = false; commandLayout.childForceExpandWidth = true;
            foreach (string name in new[] { "Draft20Card-0", "Draft20Card-1" })
            {
                Transform card = content.Find(name); if (card == null) continue;
                card.SetParent(auto32CommandGroup, false); Image skin = card.GetComponent<Image>();
                AutomaticsPressFeedback26.RestoreMaterialPlate(skin); skin.sprite = null; skin.color = new Color32(255, 247, 232, 255);
                Button commandButton = card.GetComponent<Button>(); ColorBlock commandColors = commandButton.colors;
                commandColors.normalColor = new Color(1, 1, 1, .01f); commandColors.highlightedColor = new Color(.9f, .95f, 1, .12f);
                commandColors.pressedColor = new Color(.7f, .85f, 1, .3f); commandColors.selectedColor = new Color(.8f, .9f, 1, .2f); commandButton.colors = commandColors;
                card.GetComponent<LayoutElement>().minHeight = scale > 1.25f ? 60 : 44;
            }
            auto32Sections = AutoRow("Auto32Sections", content, scale > 1.25f ? 58 : 44); auto32Sections.SetSiblingIndex(2);
            foreach (bool modules in new[] { true, false })
            {
                bool modulePanel = modules;
                Button entry = AutoRowButton(modules ? "Auto32Modules" : "Auto32Program", auto32Sections,
                    modules ? "Модули · " + draft20Blueprint!.modules.Length : "Программа · " + draft20Blueprint!.cards.Length, () =>
                {
                    if (!Current() || auto32Reveal != 0) return;
                    auto32ReturnFocus = auto32Sections.Find(modulePanel ? "Auto32Modules" : "Auto32Program").GetComponent<Button>();
                    auto32Reveal = modulePanel ? 1 : 2; SetRobotFocusReveal32(); Layout();
                });
                Auto26ButtonSurface(entry, "navy-button"); Text label = entry.transform.Find("Label").GetComponent<Text>();
                label.font = BookFont28("Rubik-700"); label.fontStyle = FontStyle.Normal; label.fontSize = Mathf.RoundToInt(15 * scale); label.color = Color.white;
                AutomaticsPressFeedback26.Attach(entry, false);
            }
            auto32Scrim = Image("Auto32DrawerScrim", safeRoot, new Color(0, 0, 0, .22f)); Stretch(auto32Scrim.rectTransform);
            auto32Drawer = Image("Auto32Drawer", safeRoot, new Color32(255, 247, 232, 255)); auto32Drawer.raycastTarget = true;
            Text title = Label("Auto32DrawerTitle", auto32Drawer.transform, string.Empty, Mathf.RoundToInt(20 * scale));
            title.font = BookFont28("Rubik-700"); title.color = autoInk;
            auto32Close = MakeButton("Auto32Close", auto32Drawer.transform, "Закрыть", () =>
            {
                if (!Current() || auto32Reveal == 0) return;
                int closedPanel = auto32Reveal;
                auto32Reveal = 0; SetRobotFocusReveal32(); Layout();
                if (UnityEngine.EventSystems.EventSystem.current != null)
                    UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(auto32ReturnFocus != null ? auto32ReturnFocus.gameObject : auto32Sections.Find(closedPanel == 1 ? "Auto32Modules" : "Auto32Program").gameObject);
            });
            visibleButtons.Add(auto32Close); Auto26ButtonSurface(auto32Close, "ivory-button");
            Text closeText = auto32Close.transform.Find("Label").GetComponent<Text>(); closeText.font = BookFont28("Rubik-700"); closeText.fontSize = Mathf.RoundToInt(13 * scale); closeText.color = autoInk;
            RectTransform viewRect = Rect("Auto32DrawerViewport", auto32Drawer.transform);
            viewRect.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .01f); viewRect.gameObject.AddComponent<RectMask2D>();
            auto32DrawerScroll = viewRect.gameObject.AddComponent<ScrollRect>(); auto32DrawerScroll.viewport = viewRect; auto32DrawerScroll.horizontal = false;
            auto32DrawerScroll.movementType = ScrollRect.MovementType.Clamped;
            auto32DrawerContent = Rect("Auto32DrawerContent", viewRect); auto32DrawerContent.anchorMin = new Vector2(0, 1); auto32DrawerContent.anchorMax = Vector2.one;
            auto32DrawerContent.pivot = new Vector2(.5f, 1); auto32DrawerContent.sizeDelta = Vector2.zero;
            var drawerLayout = auto32DrawerContent.gameObject.AddComponent<VerticalLayoutGroup>(); drawerLayout.padding = new RectOffset(12, 12, 8, 12); drawerLayout.spacing = 8;
            drawerLayout.childControlWidth = drawerLayout.childControlHeight = true; drawerLayout.childForceExpandHeight = false;
            auto32DrawerContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize; auto32DrawerScroll.content = auto32DrawerContent;
            auto34Games = null;
            foreach (Transform child in content)
            {
                // Begin disables old roots before deferred Destroy; bind the current generation's action only.
                if (child.gameObject.activeSelf && child.name == "Draft20Games") auto34Games = child.GetComponent<Button>();
                if (child.name.StartsWith("Auto26LocalModulesRow", StringComparison.Ordinal)) auto32ModuleRows.Add(child);
                else if (child.TryGetComponent<Text>(out Text label) && label.text == "Модули")
                    child.gameObject.SetActive(false); // The drawer already has its own single title.
                else if (child.name == "Draft20Swap" || child.TryGetComponent<Text>(out Text copy) &&
                    (copy.text == "Команды · по порядку" || copy.text.StartsWith("Чтобы сначала проверить условие второй карточки,", StringComparison.Ordinal))) auto32ProgramTools.Add(child);
            }
            if (auto28Budget != null)
            {
                auto28Budget.SetParent(safeRoot, false);
                RectTransform counter = Rect("Auto32CounterRow", auto28Budget);
                var layout = counter.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 8; layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandHeight = false; layout.childForceExpandWidth = false;
                counter.gameObject.AddComponent<LayoutElement>();
                foreach (string name in new[] { "Budget", "ModuleCount29" })
                {
                    Text? value = null;
                    foreach (Text item in auto28Budget.GetComponentsInChildren<Text>(true)) if (item.name == name) { value = item; break; }
                    if (value == null) continue;
                    Transform oldRow = value.transform.parent; value.transform.SetParent(counter, false); oldRow.gameObject.SetActive(false);
                    value.fontSize = Mathf.RoundToInt(14 * scale);
                    LayoutElement metric = value.GetComponent<LayoutElement>(); metric.minWidth = metric.preferredWidth = Mathf.Ceil(value.preferredWidth); metric.flexibleWidth = 0;
                    if (name == "Budget") auto32BudgetValue = value; else auto32ModuleValue = value;
                }
            }
            foreach (Transform row in auto32ModuleRows) row.SetParent(auto32DrawerContent, false);
            foreach (Transform tool in auto32ProgramTools) tool.SetParent(auto32DrawerContent, false);
            foreach (string module in new[] { "move", "impulse", "shield", "repair" })
            {
                string selected = module;
                Button point = MakeButton("Auto32Point-" + module, auto26Stage, Dvoroviki.R1.Client.R1AutomaticsProgram.BudgetCosts[module].ToString(System.Globalization.CultureInfo.InvariantCulture), () =>
                {
                    if (!Current() || auto32Reveal != 0) return;
                    auto32ReturnFocus = auto32Points[selected]; auto32Reveal = 1; SetRobotFocusReveal32(); Layout(); Canvas.ForceUpdateCanvases();
                    Transform? selectedButton = null;
                    foreach (Transform row in auto32ModuleRows) if (row.Find("Draft20Module-" + selected) is Transform found) { selectedButton = found; break; }
                    if (selectedButton != null && auto32DrawerScroll != null && auto32DrawerContent != null)
                    {
                        var corners = new Vector3[4]; ((RectTransform)selectedButton).GetWorldCorners(corners);
                        float top = -auto32DrawerContent.InverseTransformPoint(corners[1]).y;
                        auto32DrawerContent.anchoredPosition = new Vector2(0, Mathf.Clamp(top - 8, 0, Mathf.Max(0, auto32DrawerContent.rect.height - auto32DrawerScroll.viewport.rect.height)));
                        if (UnityEngine.EventSystems.EventSystem.current != null && selectedButton.GetComponent<Button>().IsInteractable())
                            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(selectedButton.gameObject);
                    }
                });
                visibleButtons.Add(point); auto32Points[module] = point; Auto26ButtonSurface(point, "ivory-button");
                Sprite sprite = Resources.Load<Sprite>("UiFinish31/modules/" + module);
                if (sprite != null)
                {
                    Image icon = Image("ContextIcon32", point.transform, Color.white); icon.sprite = sprite; icon.preserveAspect = true; icon.raycastTarget = false;
                    icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(.5f, 1); icon.rectTransform.pivot = new Vector2(.5f, 1);
                    icon.rectTransform.anchoredPosition = new Vector2(0, -2); icon.rectTransform.sizeDelta = Vector2.one * (scale > 1.25f ? 52 : 48);
                }
                Text cost = point.transform.Find("Label").GetComponent<Text>(); cost.font = BookFont28("Rubik-700"); cost.fontStyle = FontStyle.Normal;
                cost.fontSize = Mathf.RoundToInt(11 * scale); cost.color = autoBlue; cost.rectTransform.anchorMin = Vector2.zero; cost.rectTransform.anchorMax = new Vector2(1, .34f);
                cost.rectTransform.offsetMin = cost.rectTransform.offsetMax = Vector2.zero;
                ColorBlock colors = point.colors; colors.normalColor = Array.IndexOf(draft20Blueprint!.modules, module) >= 0 ? (Color)new Color32(217, 232, 255, 255) : Color.white; point.colors = colors;
                AutomaticsPressFeedback26.Attach(point, false);
                Image line = Image("Auto32Connector-" + module, auto26Stage, new Color32(255, 247, 232, 210)); line.raycastTarget = false;
                line.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; line.transform.SetSiblingIndex(1);
            }
            foreach (Button button in visibleButtons) if (button != null) auto32GroupNavigation.Add(button);
            SetRobotFocusReveal32();
        }

        private void SetRobotFocusReveal32()
        {
            bool open = auto32Reveal != 0;
            if (auto32Drawer != null) auto32Drawer.gameObject.SetActive(open);
            if (auto32Scrim != null) auto32Scrim.gameObject.SetActive(open);
            if (auto32CommandGroup != null && auto32DrawerContent != null && content != null)
            {
                Transform parent = auto32Reveal == 2 ? auto32DrawerContent : content;
                if (auto32CommandGroup.parent != parent) auto32CommandGroup.SetParent(parent, false);
                auto32CommandGroup.SetSiblingIndex(auto32Reveal == 2 ? 0 : 1);
            }
            if (auto34Games != null && auto32Drawer != null && content != null)
            {
                Transform parent = auto32Reveal == 2 ? auto32Drawer.transform : content;
                if (auto34Games.transform.parent != parent) auto34Games.transform.SetParent(parent, false);
                auto34Games.gameObject.SetActive(auto32Reveal == 2 || draft20Unsaved);
                if (parent == content)
                {
                    auto34Games.transform.SetAsLastSibling();
                    Text label = auto34Games.transform.Find("Label").GetComponent<Text>();
                    Stretch(label.rectTransform, 6); label.color = autoInk;
                    Auto26ButtonSurface(auto34Games, "ivory-button");
                }
            }
            foreach (Transform row in auto32ModuleRows) if (row != null) row.gameObject.SetActive(auto32Reveal == 1);
            foreach (Transform control in auto32ProgramTools) if (control != null) control.gameObject.SetActive(auto32Reveal == 2);
            if (auto32Drawer != null) auto32Drawer.transform.Find("Auto32DrawerTitle").GetComponent<Text>().text = auto32Reveal == 1 ? "Модули" : "Программа";
            if (open && auto32DrawerScroll != null && auto32DrawerContent != null)
            {
                auto32DrawerScroll.StopMovement(); auto32DrawerContent.anchoredPosition = Vector2.zero;
            }
            foreach (Button button in auto32GroupNavigation)
            {
                if (button == null) continue; visibleButtons.Remove(button);
                bool allowedRegion = !open || button == auto32Close || auto32Drawer != null && button.transform.IsChildOf(auto32Drawer.transform) ||
                    auto28Footer != null && button.transform.IsChildOf(auto28Footer);
                if (button.gameObject.activeInHierarchy && allowedRegion)
                {
                    visibleButtons.Add(button);
                    bool originalGroupAction = button.name.StartsWith("Draft20Module-", StringComparison.Ordinal) ||
                        button.name.StartsWith("Draft20Card-", StringComparison.Ordinal) || button.name == "Draft20Swap";
                    AutomaticsDraftEditGuard guard = button.GetComponent<AutomaticsDraftEditGuard>();
                    // This existing guard deliberately discards its binding on disable.
                    // Reopen only the original admitted actions with the same captured view/profile/blueprint fence.
                    if (originalGroupAction && guard != null && auto32ViewCurrent != null)
                        guard.Bind(auto32ViewCurrent, new[] { button });
                }
            }
        }

        private void ArrangeLocalModules26()
        {
            if (page != "auto-local-draft20" || content == null) return;
            var buttons = new List<Button>();
            foreach (Transform child in content)
                if (child.gameObject.activeSelf && child.name.StartsWith("Draft20Module-", StringComparison.Ordinal) && child.TryGetComponent<Button>(out Button button))
                    buttons.Add(button);
            if (buttons.Count == 0) return;
            int first = buttons[0].transform.GetSiblingIndex(), columns = scale > 1.25f ? 1 : 2;
            for (int i = 0; i < buttons.Count; i += columns)
            {
                bool compactDash = buttons[i].name == "Draft20Module-dash" && i + 1 == buttons.Count;
                int rowColumns = compactDash ? 1 : columns;
                RectTransform row = AutoRow("Auto26LocalModulesRow" + i / columns, content, compactDash ? scale > 1.25f ? 68 : 48 : scale > 1.25f ? 84 : 68);
                row.SetSiblingIndex(first + i / columns);
                for (int j = i; j < Math.Min(i + rowColumns, buttons.Count); j++)
                {
                    buttons[j].transform.SetParent(row, false);
                    LayoutElement element = buttons[j].GetComponent<LayoutElement>();
                    element.minWidth = 0; element.preferredWidth = 1; element.flexibleWidth = 1;
                }
                if (!compactDash && columns == 2 && i + 1 == buttons.Count)
                    Rect("Auto26EmptyModuleSlot", row).gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            }
        }

        private void PrepareAutoFooter28()
        {
            if (content == null || safeRoot == null || auto28Footer != null) return;
            Transform primary = content.Find(page == "auto-local-draft20" ? "Draft20Save" : "Ready");
            if (primary == null || !primary.gameObject.activeSelf) return;
            auto28Footer = Rect("AutomaticsFooter28", safeRoot);
            var stack = auto28Footer.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset(16, 16, 8, 12); stack.childControlWidth = stack.childControlHeight = true;
            stack.childForceExpandHeight = false; primary.SetParent(auto28Footer, false);
            if (RobotFocus32) stack.padding = new RectOffset(12, 12, 4, 8);
            if (page == "auto-local-draft20")
            {
                string state = draft20Unsaved || draft21ExplicitSaveResult == Draft21ExplicitSaveResult.Failed ? "Изменения не сохранены" :
                    draft20Record?.State == Dvoroviki.R1.Client.AutomaticsDraft20State.Loaded ? "Черновик сохранён" : "Черновик не сохранён";
                auto31SaveState = Label("AutoSaveState31", auto28Footer, state, Mathf.RoundToInt(11 * scale));
                auto31SaveState.font = BookFont28("Rubik-500"); auto31SaveState.color = draft20Unsaved ? AutoWarning : autoInk;
                auto31SaveState.alignment = TextAnchor.MiddleCenter;
                auto31SaveState.gameObject.AddComponent<LayoutElement>().minHeight = RobotFocus32 ? Mathf.Ceil(13 * scale) : 16 * scale;
            }
        }

        private bool FitAutoFooter28()
        {
            if (scroll == null) return false;
            if (auto28Footer == null)
            {
                float emptyBottom = notice != null && !string.IsNullOrEmpty(notice.text) ? notice.rectTransform.rect.height + 8 : 8;
                Vector2 previous = scroll.viewport.offsetMin;
                if (Mathf.Abs(previous.y - emptyBottom) <= .1f) return false;
                previous.y = emptyBottom; scroll.viewport.offsetMin = previous; return true;
            }
            auto28Footer.anchorMin = Vector2.zero; auto28Footer.anchorMax = new Vector2(1, 0); auto28Footer.pivot = new Vector2(.5f, 0);
            auto28Footer.sizeDelta = new Vector2(0, auto28Footer.sizeDelta.y); Canvas.ForceUpdateCanvases();
            foreach (Button button in auto28Footer.GetComponentsInChildren<Button>(false))
            {
                Text label = button.transform.Find("Label").GetComponent<Text>();
                if (page == "auto-local-draft20" && button.name == "Draft20Save") label.text = Auto31DraftSaveCaption;
                float padding = label.rectTransform.offsetMin.y - label.rectTransform.offsetMax.y;
                FitContentElement25(button.GetComponent<LayoutElement>(), label, RobotFocus32 && scale > 1.25f ? 64 : 58, padding);
            }
            if (auto31SaveState != null)
            {
                auto31SaveState.text = draft20Unsaved || draft21ExplicitSaveResult == Draft21ExplicitSaveResult.Failed ? "Изменения не сохранены" :
                    draft20Record?.State == Dvoroviki.R1.Client.AutomaticsDraft20State.Loaded ? "Черновик сохранён" : "Черновик не сохранён";
                auto31SaveState.color = draft20Unsaved ? AutoWarning : autoInk;
                FitContentElement25(auto31SaveState.GetComponent<LayoutElement>(), auto31SaveState, RobotFocus32 ? Mathf.Ceil(13 * scale) : 16 * scale, RobotFocus32 ? 0 : 2);
            }
            Canvas.ForceUpdateCanvases();
            float height = Mathf.Ceil(auto28Footer.GetComponent<VerticalLayoutGroup>().preferredHeight);
            if (RobotFocus32) height = Mathf.Max(scale > 1.25f ? 100 : 86, height);
            float bottom = notice != null && !string.IsNullOrEmpty(notice.text) ? notice.rectTransform.rect.height + 8 : 8;
            bool changed = Mathf.Abs(auto28Footer.rect.height - height) > .1f || Mathf.Abs(scroll.viewport.offsetMin.y - (height + bottom + 8)) > .1f;
            auto28Footer.anchoredPosition = new Vector2(0, bottom); auto28Footer.sizeDelta = new Vector2(0, height);
            Vector2 minimum = scroll.viewport.offsetMin; minimum.y = height + bottom + 8; scroll.viewport.offsetMin = minimum;
            return changed;
        }

        private void LayoutAutoHeader28()
        {
            if (!autoStyle || safeRoot == null || heading == null || back == null || scroll == null) return;
            FitAutoBackdrop29();
            if (auto28Header == null)
            {
                auto28Header = Image("AutoHeadingPlate28", safeRoot, Color.white); auto28Header.raycastTarget = false;
                auto28Header.transform.SetSiblingIndex(heading.transform.GetSiblingIndex());
                auto28Title = Label("AutoChapterTitle28", auto28Header.transform, string.Empty, 25);
                Auto26Surface(auto28Header, "navy-panel");
            }
            bool arena = page == "auto-replay" || page == "auto-replay-text" || page == "match" && !auto26StageBuilder;
            Sprite sign = Resources.Load<Sprite>("UiRevision29/auto/arena-sign-reference");
            bool useSign = arena && sign != null;
            if (useSign && auto29Sign == null)
            {
                auto29Sign = Image("AutoArenaSign29", auto28Header.transform, Color.white);
                auto29Sign.sprite = sign; auto29Sign.preserveAspect = true; auto29Sign.raycastTarget = false;
                Stretch(auto29Sign.rectTransform);
            }
            if (auto29Sign != null) auto29Sign.gameObject.SetActive(useSign);
            if (useSign)
            { AutomaticsPressFeedback26.RestoreMaterialPlate(auto28Header); auto28Header.sprite = null; auto28Header.color = Color.clear; }
            else Auto26Surface(auto28Header, "navy-panel");
            auto28Title!.text = arena ? "АВТОМАТИКА" : "Мастерская";
            auto28Title.font = BookFont28("Rubik-900"); auto28Title.fontStyle = FontStyle.Normal;
            auto28Title.fontSize = arena ? scale > 1.25f ? 44 : 31 : Mathf.RoundToInt(25 * scale);
            auto28Title.color = useSign ? Color.clear : new Color32(255, 246, 222, 255); auto28Title.alignment = TextAnchor.MiddleCenter;
            Top(auto28Header.rectTransform, 12, 8, -24, 64); Stretch(auto28Title.rectTransform, 10);
            float height = Mathf.Ceil(auto28Title.preferredHeight) + 24;
            if (useSign) height = 108;
            Top(auto28Header.rectTransform, 12, 8, -24, height);
            heading.font = BookFont28("Rubik-500"); heading.fontStyle = FontStyle.Normal; heading.fontSize = Mathf.RoundToInt(12 * scale);
            if (page == "auto-local-draft20")
            {
                heading.text = "Без сети"; heading.color = autoInk;
            }
            if (RobotFocus32 && auto32Sections != null && auto26Stage != null)
            {
                if (auto28Header.transform.parent != safeRoot) auto28Header.transform.SetParent(safeRoot, false);
                AutomaticsPressFeedback26.RestoreMaterialPlate(auto28Header); auto28Header.sprite = null; auto28Header.color = Color.clear;
                Text caption = back.transform.Find("Label").GetComponent<Text>(); caption.text = "←";
                caption.font = BookFontForText28("Rubik-700", caption.text); caption.fontStyle = FontStyle.Normal; caption.fontSize = Mathf.RoundToInt(20 * scale);
                float px = Mathf.Max(0, caption.rectTransform.offsetMin.x - caption.rectTransform.offsetMax.x), py = Mathf.Max(0, caption.rectTransform.offsetMin.y - caption.rectTransform.offsetMax.y);
                float backWidth = Mathf.Max(48, Mathf.Ceil(caption.preferredWidth + px + 4));
                Top((RectTransform)back.transform, 12, 8, backWidth, 56); caption.rectTransform.ForceUpdateRectTransforms();
                float backHeight = Mathf.Max(56, Mathf.Ceil(caption.preferredHeight + py + 4)); Top((RectTransform)back.transform, 12, 8, backWidth, backHeight);
                float left = Mathf.Max(72, backWidth + 24);
                auto28Title!.text = "Автоматика"; auto28Title.fontSize = Mathf.RoundToInt(21 * scale); auto28Title.color = autoInk; auto28Title.alignment = TextAnchor.MiddleLeft;
                Top(auto28Header.rectTransform, left, 4, -(left + 12), Mathf.Ceil(auto28Title.preferredHeight) + 4); Stretch(auto28Title.rectTransform);
                heading.text = "Без сети"; heading.fontSize = Mathf.RoundToInt(11 * scale);
                Top(heading.rectTransform, left, scale > 1.25f ? 68 : 46, 70 * scale, 24 * scale);
                float headerHeight = Mathf.Max(scale > 1.25f ? 104 : 72, 12 + backHeight);
                if (auto31OfflineChip == null)
                {
                    auto31OfflineChip = Image("Auto32HeaderBand33", safeRoot, new Color(1, 247 / 255f, 232 / 255f, .90f));
                    auto31OfflineChip.raycastTarget = false; auto31OfflineChip.transform.SetAsFirstSibling();
                }
                auto31OfflineChip.gameObject.SetActive(true);
                Top(auto31OfflineChip.rectTransform, 0, 0, safeRoot.rect.width, headerHeight);
                Vector2 headerMax = scroll.viewport.offsetMax; headerMax.y = -headerHeight; scroll.viewport.offsetMax = headerMax;
                return;
            }
            if (auto26StageBuilder && auto26Stage != null)
            {
                // Header, counter and the true 3D viewport occupy distinct regions of one courtyard stage.
                if (auto28Header.transform.parent != auto26Stage) auto28Header.transform.SetParent(auto26Stage, false);
                float unit = auto26Stage.rect.width / 336f;
                Top(auto28Header.rectTransform, 0, 12, scale > 1.25f ? auto26Stage.rect.width : 196 * unit, scale > 1.25f ? 78 : 60);
                if (page == "match" && heading.text == "СОБЕРИ РОБОТА") heading.text = "Твоя сборка";
                if (page == "auto-local-draft20")
                {
                    if (auto31OfflineChip == null)
                    {
                        auto31OfflineChip = Image("AutoOfflineChip31", safeRoot, new Color32(232, 240, 216, 255));
                        auto31OfflineChip.raycastTarget = false; auto31OfflineChip.transform.SetSiblingIndex(heading.transform.GetSiblingIndex());
                    }
                    Top(auto31OfflineChip.rectTransform, 12, 12, 90 * scale, 32 * scale);
                    Top(heading.rectTransform, 20, 12, 90 * scale - 16, 32 * scale);
                }
                else Top(heading.rectTransform, 12, 8, -124, 56);
                Top((RectTransform)back.transform, -112, 8, 100, 56, true);
                Text toolbarBack = back.transform.Find("Label").GetComponent<Text>();
                toolbarBack.font = BookFont28("Rubik-700"); toolbarBack.fontSize = Mathf.RoundToInt(15 * scale);
                Vector2 toolbarMaximum = scroll.viewport.offsetMax; toolbarMaximum.y = -72; scroll.viewport.offsetMax = toolbarMaximum;
                return;
            }
            Top(heading.rectTransform, 12, height + 16, -124, 44);
            float info = Mathf.Max(44, Mathf.Ceil(heading.preferredHeight) + 4);
            Top(heading.rectTransform, 12, height + 16, -124, info);
            Top((RectTransform)back.transform, -112, height + 16, 100, 44, true);
            Text backText = back.transform.Find("Label").GetComponent<Text>(); backText.font = BookFont28("Rubik-700"); backText.fontStyle = FontStyle.Normal; backText.fontSize = Mathf.RoundToInt(15 * scale);
            float backPadding = Mathf.Max(0, backText.rectTransform.offsetMin.y - backText.rectTransform.offsetMax.y);
            info = Mathf.Max(info, Mathf.Ceil(backText.preferredHeight + backPadding + 4));
            Top(heading.rectTransform, 12, height + 16, -124, info);
            Top((RectTransform)back.transform, -112, height + 16, 100, info, true);
            Vector2 maximum = scroll.viewport.offsetMax; maximum.y = -(height + info + 24); scroll.viewport.offsetMax = maximum;
        }

        private bool FitAutomaticsFinish26()
        {
            if (!autoStyle || content == null) return false;
            bool changed = FitAutoFooter28();
            if (content.Find("AutomaticsTeamHUD") is RectTransform teams)
            {
                Canvas.ForceUpdateCanvases();
                float teamHeight = scale > 1.25f ? 116 : 84;
                foreach (Transform team in teams)
                {
                    if (!team.name.StartsWith("Team", StringComparison.Ordinal) || !team.TryGetComponent<VerticalLayoutGroup>(out VerticalLayoutGroup teamStack)) continue;
                    Transform readouts = team.Find("TeamReadouts33-" + team.name.Substring(4));
                    if (readouts != null)
                    {
                        Transform numbers = readouts.Find("TeamNumbers33-" + team.name.Substring(4));
                        if (numbers != null)
                            readouts.GetComponent<LayoutElement>().preferredHeight = Mathf.Max(44 * scale, Mathf.Ceil(numbers.GetComponent<VerticalLayoutGroup>().preferredHeight));
                    }
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)team);
                    teamHeight = Mathf.Max(teamHeight, Mathf.Ceil(teamStack.preferredHeight));
                }
                LayoutElement teamSize = teams.GetComponent<LayoutElement>();
                if (Mathf.Abs(teamSize.preferredHeight - teamHeight) > .1f) { teamSize.preferredHeight = teamHeight; changed = true; }
            }
            if (auto26Stage != null && auto26Stage.gameObject.activeInHierarchy && safeRoot != null && !auto26StageBuilder)
            {
                float height = Mathf.Max(1, auto26Stage.rect.width) * 5 / 7;
                LayoutElement stageSize = auto26Stage.GetComponent<LayoutElement>();
                if (Mathf.Abs(stageSize.preferredHeight - height) > .1f) { stageSize.preferredHeight = height; changed = true; }
            }
            if (auto28Budget != null && auto26Stage != null)
            {
                auto28Budget.anchorMin = auto28Budget.anchorMax = Vector2.one; auto28Budget.pivot = Vector2.one;
                float unit = auto26Stage.rect.width / 336f;
                auto28Budget.anchoredPosition = new Vector2(scale > 1.25f ? 0 : -4 * unit, scale > 1.25f ? -98 : -12);
                var metricStack = auto28Budget.GetComponent<VerticalLayoutGroup>();
                metricStack.padding = scale > 1.25f ? new RectOffset() : new RectOffset(3, 3, 3, 3); metricStack.spacing = 0;
                Transform slots = auto28Budget.Find("BudgetSlots"); if (slots != null) slots.gameObject.SetActive(false);
                foreach (Transform metric in auto28Budget)
                {
                    if (!metric.gameObject.activeSelf || !metric.TryGetComponent<HorizontalLayoutGroup>(out HorizontalLayoutGroup metricRow)) continue;
                    float metricHeight = 0;
                    foreach (Text label in metric.GetComponentsInChildren<Text>(false))
                    {
                        LayoutElement item = label.GetComponent<LayoutElement>();
                        if (RobotFocus32 && (label == auto32BudgetValue || label == auto32ModuleValue))
                        {
                            // Font/Canvas metrics can settle after initial composition. Allocate the current native width.
                            float counterRequiredWidth = Mathf.Ceil(label.preferredWidth);
                            if (item.minWidth < counterRequiredWidth || item.preferredWidth < counterRequiredWidth || item.flexibleWidth != 0)
                            {
                                item.minWidth = Mathf.Max(item.minWidth, counterRequiredWidth);
                                item.preferredWidth = Mathf.Max(item.preferredWidth, counterRequiredWidth);
                                item.flexibleWidth = 0; changed = true;
                            }
                        }
                        item.minHeight = item.preferredHeight = Mathf.Ceil(label.preferredHeight);
                        metricHeight = Mathf.Max(metricHeight, item.preferredHeight);
                    }
                    metric.GetComponent<LayoutElement>().preferredHeight = Mathf.Max(scale > 1.25f ? 0 : 28, metricHeight);
                }
                Canvas.ForceUpdateCanvases();
                float requiredWidth = Mathf.Ceil(LayoutUtility.GetPreferredWidth(auto28Budget));
                float availableWidth = Mathf.Max(1, auto26Stage.rect.width - 24);
                auto28Budget.sizeDelta = new Vector2(Mathf.Min(availableWidth, Mathf.Max(scale > 1.25f ? 200 : 124, requiredWidth)), auto28Budget.sizeDelta.y);
                Canvas.ForceUpdateCanvases();
                float budgetHeight = Mathf.Max(RobotFocus32 ? 24 * scale : scale > 1.25f ? 72 : 62, Mathf.Ceil(metricStack.preferredHeight));
                if (Mathf.Abs(auto28Budget.sizeDelta.y - budgetHeight) > .1f)
                { auto28Budget.sizeDelta = new Vector2(auto28Budget.sizeDelta.x, budgetHeight); changed = true; }
                Image budgetSurface = auto28Budget.GetComponent<Image>(); AutomaticsPressFeedback26.RestoreMaterialPlate(budgetSurface);
                budgetSurface.sprite = null; budgetSurface.color = new Color32(255, 249, 236, 240);
            }
            if (auto26StageBuilder && auto26Stage != null && auto26Stage.Find("AutomaticsLive3D") is RectTransform preview && !RobotFocus32)
            {
                float unit = auto26Stage.rect.width / 336f;
                float previewTop = scale > 1.25f ? 176 : 74;
                float previewWidth = (scale > 1.25f ? 328 : 200) * unit, previewHeight = scale > 1.25f ? 190 : 136;
                if (auto28Budget != null)
                {
                    Canvas.ForceUpdateCanvases();
                    var corners = new Vector3[4]; auto28Budget.GetWorldCorners(corners);
                    Vector3 budgetMin = auto26Stage.InverseTransformPoint(corners[0]), budgetMax = auto26Stage.InverseTransformPoint(corners[2]);
                    float previewLeft = auto26Stage.rect.xMin + 4 * unit;
                    if (previewLeft < budgetMax.x && previewLeft + previewWidth > budgetMin.x)
                        previewTop = Mathf.Max(previewTop, auto26Stage.rect.yMax - budgetMin.y + 4);
                }
                Top(preview, 4 * unit, previewTop, previewWidth, previewHeight);
                float height = Mathf.Max(scale > 1.25f ? 366 : 210, previewTop + previewHeight);
                LayoutElement stageSize = auto26Stage.GetComponent<LayoutElement>();
                if (Mathf.Abs(stageSize.preferredHeight - height) > .1f) { stageSize.preferredHeight = height; changed = true; }
            }
            Canvas.ForceUpdateCanvases();
            foreach (Transform row in content)
            {
                if (!row.gameObject.activeSelf) continue;
                if (row.name.StartsWith("Auto26LocalModulesRow", StringComparison.Ordinal) || row.name.StartsWith("AutomaticsModules", StringComparison.Ordinal))
                {
                    bool compactDash = row.Find("Draft20Module-dash") != null && row.GetComponentsInChildren<Button>(false).Length == 1;
                    float height = compactDash ? scale > 1.25f ? 68 : 48 : scale > 1.25f ? 84 : 68;
                    foreach (Button button in row.GetComponentsInChildren<Button>(false))
                    {
                        Transform node = button.transform.Find(button.name.StartsWith("Draft20Module-", StringComparison.Ordinal) ? "Label" : "ModuleName");
                        if (node != null) height = Mathf.Max(height, Mathf.Ceil(node.GetComponent<Text>().preferredHeight + (compactDash ? 16 : 28)));
                    }
                    LayoutElement element = row.GetComponent<LayoutElement>();
                    if (element != null && Mathf.Abs(element.preferredHeight - height) > .1f)
                    { element.preferredHeight = height; changed = true; }
                }
                else if (row.TryGetComponent<Text>(out Text paragraph) && row.TryGetComponent<LayoutElement>(out LayoutElement element))
                {
                    float height = Mathf.Max(element.minHeight, Mathf.Ceil(paragraph.preferredHeight + 12));
                    if (Mathf.Abs(element.preferredHeight - height) > .1f) { element.preferredHeight = height; changed = true; }
                }
            }
            Canvas.ForceUpdateCanvases(); LayoutAutoHeader28(); FitArenaProgram29();
            if (RobotFocus32 && auto32Sections != null) changed |= FitRobotFocus32();
            return changed;
        }

        private bool FitRobotFocus32()
        {
            if (auto26Stage == null || auto32Sections == null || safeRoot == null || scroll == null) return false;
            bool large = scale > 1.25f; float width = safeRoot.rect.width;
            var stack = content!.GetComponent<VerticalLayoutGroup>(); stack.padding = new RectOffset(0, 0, 0, 4); stack.spacing = 8;
            stack.childForceExpandWidth = false; stack.childAlignment = TextAnchor.UpperCenter;
            float programHeight = large ? 128 : 94;
            if (auto32CommandGroup != null) programHeight = Mathf.Max(programHeight, LayoutUtility.GetPreferredHeight(auto32CommandGroup));
            float entryHeight = large ? 58 : 44;
            foreach (Button entry in auto32Sections.GetComponentsInChildren<Button>(false))
            {
                Text label = entry.transform.Find("Label").GetComponent<Text>(); FitContentElement25(entry.GetComponent<LayoutElement>(), label, entryHeight, 8);
                entryHeight = Mathf.Max(entryHeight, entry.GetComponent<LayoutElement>().preferredHeight);
            }
            LayoutElement entries = auto32Sections.GetComponent<LayoutElement>(); entries.preferredWidth = width - 24; entries.preferredHeight = entryHeight;
            if (auto32CommandGroup != null)
            {
                LayoutElement commandSize = auto32CommandGroup.GetComponent<LayoutElement>() ?? auto32CommandGroup.gameObject.AddComponent<LayoutElement>();
                commandSize.preferredWidth = width - 24;
            }
            bool recoveryChanged = false;
            if (draft20Unsaved)
                foreach (string name in new[] { "Draft20ReopenSaved", "Draft20Games" })
                {
                    Transform action = content.Find(name);
                    if (action == null || !action.gameObject.activeSelf) continue;
                    // These original actions stay visible in the main scroll, outside the optional drawers.
                    LayoutElement actionSize = action.GetComponent<LayoutElement>();
                    float actionWidth = Mathf.Max(1, width - 24);
                    recoveryChanged |= Mathf.Abs(actionSize.minWidth - actionWidth) > .1f || Mathf.Abs(actionSize.preferredWidth - actionWidth) > .1f;
                    actionSize.minWidth = actionSize.preferredWidth = actionWidth; actionSize.flexibleWidth = 0;
                    Canvas.ForceUpdateCanvases();
                    Text label = action.Find("Label").GetComponent<Text>();
                    float padding = Mathf.Max(0, label.rectTransform.offsetMin.y - label.rectTransform.offsetMax.y);
                    recoveryChanged |= FitContentElement25(actionSize, label, large ? 68 : 56, padding);
                }
            float headerHeight = -scroll.viewport.offsetMax.y;
            Canvas.ForceUpdateCanvases();
            float otherHeight = 0; int activeChildren = 0;
            foreach (Transform child in content)
            {
                if (!child.gameObject.activeSelf || child.TryGetComponent<LayoutElement>(out LayoutElement item) && item.ignoreLayout) continue;
                activeChildren++;
                if (child != auto26Stage) otherHeight += LayoutUtility.GetPreferredHeight((RectTransform)child);
            }
            if (auto32CommandGroup != null && auto32CommandGroup.parent != content)
            { otherHeight += programHeight; activeChildren++; } // Keep the collapsed composition stable while its commands are in the drawer.
            float layoutSpacing = stack.spacing * Mathf.Max(0, activeChildren - 1) + stack.padding.vertical;
            // The final viewport already reserves the actual footer/notice/header and their gutters.
            float height = Mathf.Clamp(scroll.viewport.rect.height - otherHeight - layoutSpacing - 4, 288, 560);
            LayoutElement stage = auto26Stage.GetComponent<LayoutElement>();
            bool changed = recoveryChanged || Mathf.Abs(stage.preferredHeight - height) > .1f; stage.preferredHeight = height; stage.minWidth = stage.preferredWidth = width;
            if (auto26Stage.Find("AutomaticsLive3D") is RectTransform preview) Stretch(preview);
            if (auto28Budget != null)
            {
                float budgetWidth = Mathf.Ceil(LayoutUtility.GetPreferredWidth(auto28Budget));
                Top(auto28Budget, -budgetWidth - 12, large ? 55 : 38, budgetWidth, Mathf.Max(24 * scale, auto28Budget.rect.height), true);
            }
            foreach (var item in auto32Points)
            {
                bool right = item.Key == "repair" || item.Key == "shield", lower = item.Key == "move" || item.Key == "shield";
                float side = large ? 64 : 56, boxHeight = large ? 76 : 64;
                float x = right ? width - side - 8 : 8, y = lower ? height - boxHeight - 8 : 8;
                Top((RectTransform)item.Value.transform, x, y, side, boxHeight);
                Transform line = auto26Stage.Find("Auto32Connector-" + item.Key);
                if (line != null)
                {
                    Vector2 anchor = item.Key == "impulse" ? new Vector2(.16f, .52f) : item.Key == "repair" ? new Vector2(.77f, .32f) : item.Key == "move" ? new Vector2(.27f, .8f) : new Vector2(.82f, .59f);
                    Vector2 start = new Vector2(x + side / 2, -(y + boxHeight / 2)), end = new Vector2(anchor.x * width, -anchor.y * height);
                    RectTransform rect = (RectTransform)line; rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, .5f);
                    rect.anchoredPosition = start; rect.sizeDelta = new Vector2(Vector2.Distance(start, end), 1); rect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(end.y - start.y, end.x - start.x) * Mathf.Rad2Deg);
                }
            }
            if (auto32Drawer != null && auto32DrawerScroll != null)
            {
                float available = scroll.viewport.rect.height;
                float drawerHeight = Mathf.Min(.72f * (safeRoot.rect.height - headerHeight), Mathf.Max(160, available - 176));
                float drawerBottom = scroll.viewport.offsetMin.y;
                RectTransform rect = auto32Drawer.rectTransform; rect.anchorMin = Vector2.zero; rect.anchorMax = new Vector2(1, 0); rect.pivot = new Vector2(.5f, 0);
                rect.anchoredPosition = new Vector2(0, drawerBottom); rect.sizeDelta = new Vector2(0, drawerHeight);
                float drawerHeader = large ? 72 : 56, returnHeight = 0;
                if (auto32Reveal == 2 && auto34Games != null)
                {
                    RectTransform action = (RectTransform)auto34Games.transform;
                    action.anchorMin = Vector2.zero; action.anchorMax = new Vector2(1, 0); action.pivot = new Vector2(.5f, 0);
                    action.anchoredPosition = new Vector2(0, 8); action.sizeDelta = new Vector2(-24, large ? 56 : 44);
                    Canvas.ForceUpdateCanvases();
                    Text label = auto34Games.transform.Find("Label").GetComponent<Text>();
                    label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
                    label.rectTransform.offsetMin = new Vector2(12, 8); label.rectTransform.offsetMax = new Vector2(-12, -8);
                    label.color = ContentInk25;
                    AutomaticsPressFeedback26.RestoreMaterialPlate(auto34Games.GetComponent<Image>());
                    UIReference24Visuals.Surface(auto34Games.GetComponent<Image>(), "ivory-button");
                    auto34Games.GetComponent<Image>().color = new Color32(255, 247, 232, 255);
                    Canvas.ForceUpdateCanvases();
                    float padding = Mathf.Max(0, label.rectTransform.offsetMin.y - label.rectTransform.offsetMax.y);
                    LayoutElement actionSize = auto34Games.GetComponent<LayoutElement>();
                    changed |= FitContentElement25(actionSize, label, large ? 56 : 44, padding);
                    returnHeight = actionSize.preferredHeight;
                    action.sizeDelta = new Vector2(-24, returnHeight);
                    // The original full loss warning can grow; only the command body scrolls.
                    drawerHeight = Mathf.Min(available, Mathf.Max(drawerHeight, drawerHeader + returnHeight + 16 + 88));
                    rect.sizeDelta = new Vector2(0, drawerHeight);
                }
                Top(auto32Drawer.transform.Find("Auto32DrawerTitle").GetComponent<RectTransform>(), 12, 8, -124, drawerHeader - 16);
                Top((RectTransform)auto32Close!.transform, -112, 8, 100, Mathf.Max(44, drawerHeader - 16), true);
                if (auto32Scrim != null)
                { auto32Scrim.rectTransform.offsetMin = new Vector2(0, drawerBottom); auto32Scrim.rectTransform.offsetMax = Vector2.zero; }
                RectTransform viewport = auto32DrawerScroll.viewport; viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
                viewport.offsetMin = new Vector2(0, returnHeight > 0 ? returnHeight + 16 : 4); viewport.offsetMax = new Vector2(0, -drawerHeader);
                foreach (Transform row in auto32ModuleRows)
                    if (row.TryGetComponent<LayoutElement>(out LayoutElement rowSize)) rowSize.preferredHeight = Mathf.Max(rowSize.preferredHeight, large ? 104 : 88);
            }
            return changed;
        }
    }
}
