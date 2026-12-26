#nullable enable
using System;
using System.IO;
using System.Security;
using Dvoroviki.ImpulseRuntime;
using Dvoroviki.StoriesPuzzles.Client;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Client
{
    public enum HeadquartersG3Panel { Closed, Care, More }

    /// <summary>Visible synthetic HQ shell. Composition must supply accepted rules, clock, store and V4 sprite.</summary>
    public sealed class HeadquartersB0View : MonoBehaviour, IHeadquartersB0Screen
    {
        [SerializeField] private Sprite? courtyardV4;
        [SerializeField] private ImpulseNeutralBinding? neutralPreviewBinding;
        [SerializeField] private float textScale = 1f;
        private HeadquartersB0Presenter? presenter;
        private Canvas? canvas;
        private CanvasScaler? scaler;
        private Text? status;
        private Text? reaction;
        private Text? profileTitle;
        private Text? boundary;
        private Text? careTitle;
        private Text? moreTitle;
        private Image? profileFrame;
        private Button? profileSwitch;
        private Button? teamButton;
        private Text? team;
        private Text? heroCaption;
        private Text? reviewWarning;
        private readonly Text[] needs = new Text[3];
        private readonly HeadquartersB0Pictograms[] needIcons = new HeadquartersB0Pictograms[3];
        private readonly HeadquartersB0Pictograms[] careIcons = new HeadquartersB0Pictograms[4];
        private readonly Image[] needCards = new Image[3];
        private readonly Image[] needTracks = new Image[3];
        private readonly Image[] needFills = new Image[3];
        private readonly Button[] profiles = new Button[2];
        private readonly Button[] care = new Button[4];
        private readonly Button[] routes = new Button[4];
        private readonly Button[] navigation = new Button[4];
        private Button? reveal;
        private Button? retry;
        private Button? careLauncher;
        private Button? moreLauncher;
        private Button? careClose;
        private Button? moreClose;
        private Image? modalScrim;
        private Image? carePanel;
        private Image? morePanel;
        private TemporaryImpulseSilhouette? silhouette;
        private ImpulseNeutralPreviewBridge? neutralPreview;
        private HeadquartersB0RenderModel? last;
        private HeadquartersV2Profile selectedLayout;
        private bool layoutVerified;
        private bool geometryFits;
        private HeadquartersV2Profile? simulatedProfile;
        private Rect simulatedSafeArea;
        private int previousWidth;
        private int previousHeight;
        private Rect previousSafeArea;
        private bool compositionFailed;
        private HeadquartersG3Panel openPanel;
        private StoriesPuzzlesPanel? storyPuzzlePanel;
        private StoriesPuzzlesDuelBridge? duelBridge;
        private string? storyPuzzleRoot;
        private string? routeError;
        private Func<SyntheticProfileSlot, bool>? canOpenWalk;
        private Action<SyntheticProfileSlot>? openWalk;
        private Func<bool>? canSwitchWalkProfile;
        private Action<SyntheticProfileSlot>? walkProfileChanged;
        private Rect logicalSafeArea;
#if UNITY_EDITOR
        private bool measureOwnedUpdateCpu;
        public int LastOwnedUpdateFrameId { get; private set; } = -1;
        public double LastOwnedUpdateCpuMilliseconds { get; private set; } = double.NaN;

        public void ConfigureOwnedUpdateCpuSampling(bool enabled)
        {
            measureOwnedUpdateCpu = enabled;
            LastOwnedUpdateFrameId = -1;
            LastOwnedUpdateCpuMilliseconds = double.NaN;
        }
#endif

        public bool IsComposed => presenter != null && courtyardV4 != null;
        public bool LayoutFits => layoutVerified;
        public bool ReducedEffects { get; private set; }
        public HeadquartersG3Panel OpenPanel => openPanel;
        public SyntheticProfileSlot CurrentProfileSlot => last?.State.Slot ?? SyntheticProfileSlot.A;

        /// <summary>A neutral callback; unbound headquarters retains its disabled Route0.</summary>
        public void BindSyntheticWalkRoute(Func<SyntheticProfileSlot, bool> canOpen,
            Action<SyntheticProfileSlot> open, Func<bool> canSwitchProfile,
            Action<SyntheticProfileSlot> profileChanged)
        {
            if (openWalk != null) throw new InvalidOperationException("Walk route already bound.");
            canOpenWalk = canOpen ?? throw new ArgumentNullException(nameof(canOpen));
            openWalk = open ?? throw new ArgumentNullException(nameof(open));
            canSwitchWalkProfile = canSwitchProfile ?? throw new ArgumentNullException(nameof(canSwitchProfile));
            walkProfileChanged = profileChanged ?? throw new ArgumentNullException(nameof(profileChanged));
            profileChanged(CurrentProfileSlot);
            RenderLast();
        }

        public void RefreshSyntheticWalkRoute() => RenderLast();

        /// <summary>Fail-closed entry for the one runtime composer before Configure.</summary>
        public void ReportCompositionFailure(HeadquartersFailure reason, string message)
        {
            if (presenter != null) throw new InvalidOperationException("A composed headquarters has its own controller errors.");
            if (reason == HeadquartersFailure.None || string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("A typed failure and safe message are required.");
            compositionFailed = true;
            if (canvas == null) BuildVisuals();
            Render(new HeadquartersB0RenderModel(new HeadquartersB0State(SyntheticProfileSlot.A,
                HeadquartersB0Phase.Error, null, reason, null, 0, false, false, 0, 0),
                message, string.Empty));
        }

        public void ConfigureLocalDemo(HeadquartersRules rules, IUtcClock clock, string absoluteDemoRoot,
            Func<string, SyntheticProfileProvider, HeadquartersLocalCodec, IHeadquartersStore>? domainStoreFactory = null)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (clock == null) throw new ArgumentNullException(nameof(clock));
            if (presenter != null) throw new InvalidOperationException("Headquarters B0 already composed.");
            try
            {
                var provider = new SyntheticProfileProvider();
                var codec = new HeadquartersLocalCodec(provider, rules);
                IHeadquartersStore store = domainStoreFactory == null ?
                    new HeadquartersLocalStore(absoluteDemoRoot, provider, codec) :
                    domainStoreFactory(absoluteDemoRoot, provider, codec);
                var acknowledgement = new HeadquartersRevealAcknowledgementStore(absoluteDemoRoot, provider);
                storyPuzzleRoot = Path.Combine(absoluteDemoRoot, "StoriesPuzzles-local-v1");
                Configure(new HeadquartersB0Controller(rules, clock, _ => store, acknowledgement));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is SecurityException || error is NotSupportedException)
            {
                ReportCompositionFailure(HeadquartersFailure.StoreFailure,
                    "Нет доступа к локальному сохранению. Действия заблокированы.");
            }
        }

        public void ConfigureReducedEffects(bool reduced) => ReducedEffects = reduced;

        public void ConfigureLayoutSimulation(HeadquartersV2Profile profile, Rect safeArea, float scale)
        {
            simulatedProfile = profile; simulatedSafeArea = safeArea;
            ConfigureTextScale(scale);
        }

        public void SetCourtyardV4(Sprite sprite)
        {
            courtyardV4 = sprite ?? throw new ArgumentNullException(nameof(sprite));
            if (canvas != null)
            {
                Image background = canvas.transform.Find("CourtyardV4").GetComponent<Image>();
                background.sprite = sprite; background.color = Color.white;
                AspectRatioFitter fit = background.GetComponent<AspectRatioFitter>();
                fit.aspectRatio = sprite.rect.width / sprite.rect.height;
            }
            RenderLast();
        }

        /// <summary>Only a separately pinned neutral import may fill this optional scene slot.</summary>
        public void SetNeutralPreviewBinding(ImpulseNeutralBinding? binding)
        {
            neutralPreviewBinding = binding;
            neutralPreview?.Bind(binding);
            RenderLast();
        }

        public void Configure(HeadquartersB0Controller controller)
        {
            if (controller == null) throw new ArgumentNullException(nameof(controller));
            if (presenter != null) throw new InvalidOperationException("Headquarters B0 already composed.");
            if (courtyardV4 == null) throw new InvalidOperationException("The approved V4 courtyard sprite is required.");
            if (canvas == null) BuildVisuals();
            presenter = new HeadquartersB0Presenter(controller, this);
            presenter.Select(SyntheticProfileSlot.A);
        }

        public void ConfigureTextScale(float scale)
        {
            if (scale < 1f || scale > 1.5f) throw new ArgumentOutOfRangeException(nameof(scale));
            textScale = scale;
            if (canvas != null) ApplyLayout();
        }

        private void Awake() => BuildVisuals();
        private void Start() { if (presenter == null && !compositionFailed) ShowDependencyState(); }
        private void OnDestroy()
        {
            if (neutralPreview != null)
                neutralPreview.ReadyChanged -= OnNeutralPreviewReady;
            if (retry != null) retry.onClick.RemoveListener(OnRetryClicked);
            neutralPreview?.HideAndRelease();
            presenter?.Dispose();
        }
        private void OnApplicationPause(bool paused)
        {
            if (paused) presenter?.Pause(); else presenter?.Resume();
        }

        private void Update()
        {
#if UNITY_EDITOR
            long updateStarted = measureOwnedUpdateCpu ?
                System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
            try
            {
#endif
            if (openPanel != HeadquartersG3Panel.Closed && Input.GetKeyDown(KeyCode.Escape))
                RouteBackThroughSelection();
            if (Screen.width == previousWidth && Screen.height == previousHeight &&
                Screen.safeArea == previousSafeArea) return;
            ApplyLayout();
#if UNITY_EDITOR
            }
            finally
            {
                if (measureOwnedUpdateCpu)
                {
                    LastOwnedUpdateFrameId = Time.frameCount;
                    LastOwnedUpdateCpuMilliseconds =
                        (System.Diagnostics.Stopwatch.GetTimestamp() - updateStarted) *
                        1000d / System.Diagnostics.Stopwatch.Frequency;
                }
            }
#endif
        }

        public void OpenCare() => Open(HeadquartersG3Panel.Care);
        public void OpenMore() => Open(HeadquartersG3Panel.More);
        public void OpenStory()
        {
            if (!CanOpenTechnicalRoute() || openPanel != HeadquartersG3Panel.More) return;
            ClosePanel();
            try
            {
                EnsureStoryPuzzlePanel();
                HeadquartersG3Layout l = HeadquartersG3Layout.For(selectedLayout, textScale);
                storyPuzzlePanel!.OpenStory(CurrentStoryPuzzleSlot(), l.Width, l.Height,
                    logicalSafeArea, textScale);
                routeError = null;
                RefreshHeroVisual();
            }
            catch (Exception error) when (IsLocalRouteError(error))
            { ShowRouteError("История недоступна: " + error.GetType().Name); }
        }

        public void OpenPuzzle()
        {
            if (!CanOpenTechnicalRoute() || openPanel != HeadquartersG3Panel.More) return;
            ClosePanel();
            try
            {
                EnsureStoryPuzzlePanel();
                HeadquartersG3Layout l = HeadquartersG3Layout.For(selectedLayout, textScale);
                storyPuzzlePanel!.OpenPuzzle(CurrentStoryPuzzleSlot(), l.Width, l.Height,
                    logicalSafeArea, textScale);
                routeError = null;
                RefreshHeroVisual();
            }
            catch (Exception error) when (IsLocalRouteError(error))
            { ShowRouteError("Задача недоступна: " + error.GetType().Name); }
        }

        public void OpenTechnicalArena()
        {
            if (!CanOpenTechnicalRoute()) return;
            if (storyPuzzlePanel != null && storyPuzzlePanel.IsOpen) storyPuzzlePanel.Close();
            if (openPanel != HeadquartersG3Panel.Closed) ClosePanel();
            if (duelBridge == null)
            {
                var root = new GameObject("M3DuelBridge");
                if (root.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                duelBridge = root.AddComponent<StoriesPuzzlesDuelBridge>();
            }
            routeError = null;
            neutralPreview?.HideAndRelease();
            duelBridge.Enter(gameObject, ShowRouteError);
        }

        private bool CanOpenTechnicalRoute() => IsComposed && !string.IsNullOrWhiteSpace(storyPuzzleRoot) &&
            layoutVerified && last != null &&
            last.State.Phase == HeadquartersB0Phase.Ready &&
            (duelBridge == null || !duelBridge.InDuel);

        private StoryPuzzleSlot CurrentStoryPuzzleSlot() => last!.State.Slot == SyntheticProfileSlot.A ?
            StoryPuzzleSlot.A : StoryPuzzleSlot.B;

        private void EnsureStoryPuzzlePanel()
        {
            if (storyPuzzlePanel != null) return;
            if (string.IsNullOrWhiteSpace(storyPuzzleRoot))
                throw new InvalidOperationException("The synthetic local content root is not composed.");
            StoryPuzzleContent content = StoryPuzzleContent.LoadFromResources();
            var root = new GameObject("M3StoriesPuzzles", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(StoriesPuzzlesPanel));
            root.transform.SetParent(transform, false);
            root.SetActive(false);
            try
            {
                StoriesPuzzlesPanel panel = root.GetComponent<StoriesPuzzlesPanel>();
                panel.Configure(content, storyPuzzleRoot, OnStoryPuzzleClosed, OpenTechnicalArena);
                storyPuzzlePanel = panel;
            }
            catch { Destroy(root); throw; }
        }

        private void OnStoryPuzzleClosed()
        {
            RenderLast();
            if (EventSystem.current != null && moreLauncher != null && moreLauncher.interactable)
                EventSystem.current.SetSelectedGameObject(moreLauncher.gameObject);
        }

        /// <summary>Reacquire an owned hero preview after the separate duel scene returns.</summary>
        public void RefreshHeroAfterRouteReturn() => RenderLast();

        private void ShowRouteError(string message)
        {
            routeError = message;
            RenderLast();
        }

        private static bool IsLocalRouteError(Exception error) => error is IOException ||
            error is UnauthorizedAccessException || error is SecurityException ||
            error is NotSupportedException || error is InvalidOperationException ||
            error is ArgumentException;
        public bool HandleBack()
        {
            if (openPanel == HeadquartersG3Panel.Closed) return false;
            ClosePanel();
            return true;
        }

        private void RouteBackThroughSelection()
        {
            EventSystem? events = EventSystem.current;
            GameObject? selected = events == null ? null : events.currentSelectedGameObject;
            if (events != null && selected != null && selected.transform.IsChildOf(transform))
            {
                var cancel = new BaseEventData(events);
                ExecuteEvents.Execute(selected, cancel, ExecuteEvents.cancelHandler);
                if (cancel.used) return;
            }
            HandleBack();
        }
        public void ClosePanel()
        {
            if (openPanel == HeadquartersG3Panel.Closed) return;
            HeadquartersG3Panel previous = openPanel;
            openPanel = HeadquartersG3Panel.Closed;
            SetPanelVisibility();
            RenderLast();
            Button? trigger = previous == HeadquartersG3Panel.Care ? careLauncher : moreLauncher;
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(trigger != null &&
                    trigger.gameObject.activeInHierarchy && trigger.interactable ?
                    trigger.gameObject : null);
        }

        private void Open(HeadquartersG3Panel panel)
        {
            if (panel == HeadquartersG3Panel.Closed) { ClosePanel(); return; }
            if (canvas == null || !layoutVerified || openPanel != HeadquartersG3Panel.Closed) return;
            if (last == null || last.State.Phase != HeadquartersB0Phase.Ready) return;
            openPanel = panel;
            SetPanelVisibility();
            RenderLast();
            if (openPanel == HeadquartersG3Panel.Closed) return;
            ConfigurePanelNavigation();
            GameObject focus = panel == HeadquartersG3Panel.Care && care[0].interactable ?
                care[0].gameObject : panel == HeadquartersG3Panel.Care ?
                careClose!.gameObject : moreClose!.gameObject;
            if (EventSystem.current != null && focus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(focus);
        }

        private void ConfigurePanelNavigation()
        {
            if (openPanel == HeadquartersG3Panel.More)
            {
                if (moreClose != null && EventSystem.current != null &&
                    EventSystem.current.currentSelectedGameObject != moreClose.gameObject)
                    EventSystem.current.SetSelectedGameObject(moreClose.gameObject);
                return;
            }
            if (openPanel != HeadquartersG3Panel.Care || careClose == null) return;
            bool canCare = care[0].interactable;
            bool large = textScale > 1.25f;
            if (EventSystem.current != null)
            {
                GameObject? selected = EventSystem.current.currentSelectedGameObject;
                if (selected != null && selected != careClose.gameObject &&
                    Array.FindIndex(care, button => button.gameObject == selected &&
                        button.interactable) < 0)
                    EventSystem.current.SetSelectedGameObject(canCare ?
                        care[0].gameObject : careClose.gameObject);
            }
            careClose.navigation = ModalNavigation(canCare ? care[0] : null,
                canCare ? care[0] : null, null, null);
            for (int i = 0; i < care.Length; i++)
            {
                if (!canCare)
                {
                    care[i].navigation = new Navigation { mode = Navigation.Mode.None };
                    continue;
                }
                Selectable up = large ? (i == 0 ? careClose : care[i - 1]) :
                    (i < 2 ? careClose : care[i - 2]);
                Selectable down = large ? (i == 3 ? careClose : care[i + 1]) :
                    (i >= 2 ? careClose : care[i + 2]);
                Selectable left = large || i % 2 == 0 ? null : care[i - 1];
                Selectable right = large || i % 2 == 1 ? null : care[i + 1];
                care[i].navigation = ModalNavigation(up, down, left, right);
            }
        }

        private static Navigation ModalNavigation(Selectable up, Selectable down,
            Selectable left, Selectable right) => new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnUp = up,
            selectOnDown = down,
            selectOnLeft = left,
            selectOnRight = right
        };

        private void SetPanelVisibility()
        {
            bool careOpen = openPanel == HeadquartersG3Panel.Care;
            bool moreOpen = openPanel == HeadquartersG3Panel.More;
            modalScrim?.gameObject.SetActive(careOpen || moreOpen);
            carePanel?.gameObject.SetActive(careOpen);
            morePanel?.gameObject.SetActive(moreOpen);
            careTitle?.gameObject.SetActive(careOpen);
            moreTitle?.gameObject.SetActive(moreOpen);
            careClose?.gameObject.SetActive(careOpen);
            moreClose?.gameObject.SetActive(moreOpen);
            foreach (Button button in care) if (button != null) button.gameObject.SetActive(careOpen);
            for (int i = 2; i < routes.Length; i++)
                if (routes[i] != null) routes[i].gameObject.SetActive(moreOpen);
        }

        public void Render(HeadquartersB0RenderModel model)
        {
            if (last != null && last.State.Slot != model.State.Slot)
                neutralPreview?.HideAndRelease();
            if (storyPuzzlePanel != null && storyPuzzlePanel.IsOpen &&
                (last != null && last.State.Slot != model.State.Slot ||
                 model.State.Phase != HeadquartersB0Phase.Ready))
                storyPuzzlePanel.CloseForStateChange();
            if (openPanel != HeadquartersG3Panel.Closed &&
                ((last != null && last.State.Slot != model.State.Slot) ||
                 model.State.Phase == HeadquartersB0Phase.Error ||
                 model.State.Phase == HeadquartersB0Phase.Empty ||
                 model.State.Phase == HeadquartersB0Phase.Paused))
            {
                openPanel = HeadquartersG3Panel.Closed;
                SetPanelVisibility();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            }
            last = model;
            if (status == null) return;
            status.text = string.IsNullOrEmpty(routeError) ? model.Status : model.Status + " · " + routeError;
            reaction!.text = model.Reaction;
            bool hasHero = model.State.Snapshot != null;
            bool detailState = model.State.Phase == HeadquartersB0Phase.Error ||
                model.State.Phase == HeadquartersB0Phase.Empty || model.State.Phase == HeadquartersB0Phase.Paused;
            heroCaption!.text = hasHero ? "ИМПУЛЬС · УР. " + model.State.Snapshot!.Level : "ИМПУЛЬС · ОЖИДАНИЕ";
            team!.text = "К";
            profileTitle!.text = textScale > 1.25f ?
                "ТЕСТ " + model.State.Slot + " · ИМПУЛЬС" :
                hasHero ? "ИМПУЛЬС · УР. " + model.State.Snapshot!.Level : "ИМПУЛЬС";
            boundary!.text = "ТЕСТ " + model.State.Slot + " · ЛОКАЛЬНО";
            boundary.gameObject.SetActive(textScale <= 1.25f);
            bool walkAllowsProfileSwitch = canSwitchWalkProfile?.Invoke() ?? true;
            profileSwitch!.gameObject.GetComponent<HeadquartersAccessibleName>().Name =
                "Тестовый профиль " + model.State.Slot +
                (walkAllowsProfileSwitch ? ". Переключить A/B" : ". Смена занята прогулкой");
            if (hasHero)
            {
                NeedState n = model.State.Snapshot!.Needs;
                needs[0].text = "Сытость";
                needs[1].text = "Бодрость";
                needs[2].text = textScale > 1.25f &&
                    (selectedLayout == HeadquartersV2Profile.GalaxyA17 ||
                     selectedLayout == HeadquartersV2Profile.GalaxyA07) ?
                    "Настро\nение" : "Настроение";
                FillNeed(0, n.Satiety, model.State.NeedMinimum, model.State.NeedMaximum);
                FillNeed(1, n.Energy, model.State.NeedMinimum, model.State.NeedMaximum);
                FillNeed(2, n.Mood, model.State.NeedMinimum, model.State.NeedMaximum);
            }
            else
            {
                foreach (Text need in needs) need.text = "—";
                for (int i = 0; i < 3; i++) needFills[i].rectTransform.sizeDelta = new Vector2(0f, 0f);
            }
            reveal!.gameObject.SetActive(model.State.Phase == HeadquartersB0Phase.Revealing);
            UpdateRetryAction();
            HeadquartersG3Layout l = HeadquartersG3Layout.For(selectedLayout, textScale);
            Put(status, detailState ? l.FallbackStatus :
                model.State.Phase == HeadquartersB0Phase.Revealing ?
                    new Rect(8f, l.Hero.yMax - 125f, l.Width - 16f, 48f) : l.Status);
            layoutVerified = geometryFits && VisibleTextFits();
            if (!layoutVerified) Put(status, l.FallbackStatus);
            reviewWarning!.gameObject.SetActive(!layoutVerified);
            if (!FeedbackZonesDoNotOverlap()) layoutVerified = false;
            RefreshHeroVisual();
            UpdateRetryAction();
            if (!layoutVerified && openPanel != HeadquartersG3Panel.Closed)
            {
                openPanel = HeadquartersG3Panel.Closed;
                SetPanelVisibility();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            }
            for (int index = 0; index < care.Length; index++)
                care[index].interactable = openPanel == HeadquartersG3Panel.Care &&
                    IsComposed && layoutVerified && model.CanCare;
            bool closed = openPanel == HeadquartersG3Panel.Closed;
            careLauncher!.interactable = closed && IsComposed && layoutVerified &&
                model.State.Phase == HeadquartersB0Phase.Ready;
            moreLauncher!.interactable = closed && IsComposed && layoutVerified &&
                model.State.Phase == HeadquartersB0Phase.Ready;
            profileSwitch.interactable = closed && IsComposed && layoutVerified &&
                walkAllowsProfileSwitch;
            reveal.interactable = closed && geometryFits;
            profiles[0].interactable = IsComposed && geometryFits && walkAllowsProfileSwitch &&
                model.State.Slot != SyntheticProfileSlot.A;
            profiles[1].interactable = IsComposed && geometryFits && walkAllowsProfileSwitch &&
                model.State.Slot != SyntheticProfileSlot.B;
            bool routesReady = IsComposed && !string.IsNullOrWhiteSpace(storyPuzzleRoot) &&
                layoutVerified && model.State.Phase == HeadquartersB0Phase.Ready &&
                (storyPuzzlePanel == null || !storyPuzzlePanel.IsOpen) &&
                (duelBridge == null || !duelBridge.InDuel);
            routes[0].interactable = openWalk != null && closed && IsComposed &&
                layoutVerified && model.State.Phase == HeadquartersB0Phase.Ready &&
                !model.State.HasPending && (storyPuzzlePanel == null || !storyPuzzlePanel.IsOpen) &&
                (duelBridge == null || !duelBridge.InDuel) &&
                canOpenWalk != null && canOpenWalk(model.State.Slot);
            routes[0].GetComponent<HeadquartersAccessibleName>().Name = openWalk == null ?
                "Гулять — пока недоступно: измеренная прогулка M2" :
                routes[0].interactable ? "Гулять — внутренний синтетический маршрут" :
                "Гулять — внутренний маршрут сейчас недоступен";
            routes[1].interactable = routesReady && openPanel == HeadquartersG3Panel.Closed;
            routes[2].interactable = routesReady && openPanel == HeadquartersG3Panel.More;
            routes[3].interactable = routesReady && openPanel == HeadquartersG3Panel.More;
        }

        private void RenderLast()
        {
            if (last != null) Render(last);
            else if (presenter == null && !compositionFailed) ShowDependencyState();
        }

        private void RefreshHeroVisual()
        {
            if (silhouette == null || neutralPreview == null) return;
            bool hasHero = last?.State.Snapshot != null;
            HeadquartersB0Phase phase = last?.State.Phase ?? HeadquartersB0Phase.Loading;
            bool detailState = phase == HeadquartersB0Phase.Error ||
                phase == HeadquartersB0Phase.Empty || phase == HeadquartersB0Phase.Paused;
            bool showHero = hasHero && !detailState && layoutVerified &&
                (storyPuzzlePanel == null || !storyPuzzlePanel.IsOpen) &&
                (duelBridge == null || !duelBridge.InDuel);
            bool previewReady = neutralPreview.Show(showHero);
            silhouette.gameObject.SetActive(showHero && !previewReady);
        }

        private void OnNeutralPreviewReady()
        {
            RefreshHeroVisual();
            UpdateRetryAction();
        }

        private void UpdateRetryAction()
        {
            if (retry == null || last == null) return;
            HeadquartersB0Phase phase = last.State.Phase;
            bool presenterRecovery = presenter != null &&
                (phase == HeadquartersB0Phase.Error || phase == HeadquartersB0Phase.Empty);
            bool previewRecovery = presenter != null && phase == HeadquartersB0Phase.Ready &&
                neutralPreview != null && neutralPreview.RequiresExplicitRetry;
            retry.gameObject.SetActive(presenterRecovery || previewRecovery);
            retry.interactable = (presenterRecovery || previewRecovery) &&
                openPanel == HeadquartersG3Panel.Closed && geometryFits;
        }

        private void OnRetryClicked()
        {
            if (retry == null || !retry.gameObject.activeInHierarchy ||
                !retry.interactable || last == null) return;
            if (last.State.Phase == HeadquartersB0Phase.Ready)
            {
                if (neutralPreview == null || !neutralPreview.RequiresExplicitRetry) return;
                // Hide synchronously: a second click cannot route into presenter recovery.
                retry.interactable = false;
                retry.gameObject.SetActive(false);
                neutralPreview.RetryFailedPreview();
                RefreshHeroVisual();
                UpdateRetryAction();
                return;
            }
            if (last.State.Phase == HeadquartersB0Phase.Error ||
                last.State.Phase == HeadquartersB0Phase.Empty)
                presenter?.Retry();
        }

        private void ShowDependencyState()
        {
            if (status == null) return;
            status.text = "Ожидаем проверенные правила, локальное хранилище и V4-фон";
            reaction!.text = "INTERNAL / SYNTHETIC · НЕ ГОТОВО К M1";
            foreach (Button button in care) button.interactable = false;
            foreach (Button button in profiles) button.interactable = false;
            if (careLauncher != null) careLauncher.interactable = false;
            if (moreLauncher != null) moreLauncher.interactable = false;
            if (profileSwitch != null) profileSwitch.interactable = false;
            if (reveal != null) reveal.gameObject.SetActive(false);
            if (retry != null) retry.gameObject.SetActive(false);
            silhouette!.gameObject.SetActive(false);
            neutralPreview?.Show(false);
        }

        private void BuildVisuals()
        {
            if (canvas != null) return;
            if (EventSystem.current == null)
            {
                var events = new GameObject("HeadquartersEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(transform, false);
            }
            var root = new GameObject("HeadquartersB0Canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) throw new InvalidOperationException("Unity UI font is missing.");
            Image background = ImageAt("CourtyardV4", root.transform, Color.white);
            background.sprite = courtyardV4;
            background.rectTransform.anchorMin = Vector2.zero; background.rectTransform.anchorMax = Vector2.one;
            background.rectTransform.offsetMin = Vector2.zero; background.rectTransform.offsetMax = Vector2.zero;
            AspectRatioFitter backgroundFit = background.gameObject.AddComponent<AspectRatioFitter>();
            backgroundFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            backgroundFit.aspectRatio = courtyardV4 == null ? 1f : courtyardV4.rect.width / courtyardV4.rect.height;
            Image tint = ImageAt("ReadableTint", root.transform, new Color(0.02f, 0.04f, 0.07f, 0.28f));
            tint.rectTransform.anchorMin = Vector2.zero; tint.rectTransform.anchorMax = Vector2.one;
            tint.rectTransform.offsetMin = Vector2.zero; tint.rectTransform.offsetMax = Vector2.zero;
            profileFrame = ImageAt("ProfileCard", root.transform, new Color(.06f, .12f, .19f, .92f));
            profileFrame.raycastTarget = true;
            profileSwitch = profileFrame.gameObject.AddComponent<Button>();
            profileSwitch.onClick.AddListener(() =>
            {
                if (last == null || presenter == null || !profileSwitch.interactable ||
                    openPanel != HeadquartersG3Panel.Closed ||
                    canSwitchWalkProfile != null && !canSwitchWalkProfile()) return;
                ClosePanel();
                SyntheticProfileSlot next = last.State.Slot == SyntheticProfileSlot.A ?
                    SyntheticProfileSlot.B : SyntheticProfileSlot.A;
                presenter.Select(next);
                if (CurrentProfileSlot == next) walkProfileChanged?.Invoke(next);
            });
            profileFrame.gameObject.AddComponent<HeadquartersAccessibleName>();
            profileTitle = Label("Profile", profileFrame.transform, font, 18, TextAnchor.MiddleLeft);
            boundary = Label("SyntheticBoundary", profileFrame.transform, font, 13, TextAnchor.MiddleCenter);
            teamButton = ButtonAt("TeamButton", root.transform, font, string.Empty);
            teamButton.interactable = false;
            teamButton.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Команда — пока недоступно";
            team = Label("Team", root.transform, font, 18, TextAnchor.MiddleCenter);
            heroCaption = Label("HeroCaption", root.transform, font, 20, TextAnchor.MiddleCenter);
            Color[] needColors =
            {
                new Color(0.95f, 0.66f, 0.27f), new Color(0.40f, 0.78f, 0.94f),
                new Color(0.95f, 0.53f, 0.70f)
            };
            for (int i = 0; i < 3; i++)
            {
                needCards[i] = ImageAt("NeedCard" + i, root.transform,
                    new Color(.03f, .11f, .19f, .94f));
                Outline outline = needCards[i].gameObject.AddComponent<Outline>();
                outline.effectColor = needColors[i];
                outline.effectDistance = new Vector2(1f, 1f);
                needs[i] = Label("Need" + i, root.transform, font, 14, TextAnchor.MiddleCenter);
                needs[i].gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                    new[] { "Сытость", "Бодрость", "Настроение" }[i];
                needIcons[i] = PictogramAt("NeedIcon" + i, root.transform, (HeadquartersPictogram)i);
                needIcons[i].color = needColors[i];
                needTracks[i] = ImageAt("NeedTrack" + i, root.transform, new Color(0f, 0f, 0f, 0.60f));
                needFills[i] = ImageAt("NeedFill" + i, needTracks[i].transform, needColors[i]);
            }
            silhouette = new GameObject("TemporaryImpulse", typeof(RectTransform), typeof(TemporaryImpulseSilhouette))
                .GetComponent<TemporaryImpulseSilhouette>();
            silhouette.transform.SetParent(root.transform, false);
            neutralPreview = new GameObject("NeutralImpulsePreview", typeof(RectTransform),
                typeof(RawImage), typeof(ImpulseNeutralPreviewBridge))
                .GetComponent<ImpulseNeutralPreviewBridge>();
            neutralPreview.transform.SetParent(root.transform, false);
            neutralPreview.Bind(neutralPreviewBinding);
            neutralPreview.ReadyChanged += OnNeutralPreviewReady;
            neutralPreview.gameObject.SetActive(false);
            status = Label("Status", root.transform, font, 18, TextAnchor.MiddleCenter);
            reaction = Label("Reaction", root.transform, font, 18, TextAnchor.MiddleCenter);
            careTitle = Label("CareTitle", root.transform, font, 18, TextAnchor.MiddleLeft);
            careTitle.text = "Забота об Импульсе";
            careTitle.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Забота об Импульсе";
            reviewWarning = Label("UxReviewRequired", root.transform, font, 18, TextAnchor.MiddleCenter);
            reviewWarning.text = "SAFE AREA / ТЕКСТ / 48 PT: НУЖЕН UX REVIEW";
            reveal = ButtonAt("Reveal", root.transform, font, "ПОЗНАКОМИТЬСЯ");
            reveal.onClick.AddListener(() => presenter?.CompleteReveal());
            retry = ButtonAt("Retry", root.transform, font, "ПОВТОРИТЬ ЗАГРУЗКУ");
            retry.onClick.AddListener(OnRetryClicked);
            for (int i = 0; i < 2; i++)
            {
                int slot = i;
                profiles[i] = ButtonAt("Profile" + i, root.transform, font, i == 0 ? "A" : "B");
                profiles[i].onClick.AddListener(() =>
                {
                    if (presenter == null ||
                        canSwitchWalkProfile != null && !canSwitchWalkProfile()) return;
                    SyntheticProfileSlot next = (SyntheticProfileSlot)slot;
                    presenter.Select(next);
                    if (CurrentProfileSlot == next) walkProfileChanged?.Invoke(next);
                });
                profiles[i].gameObject.SetActive(false); // Exact synthetic A/B fixture, not a real account route.
            }
            string[] careLabels = { "Накормить", "Поиграть со своим героем", "Умыться", "Отдых" };
            for (int i = 0; i < 4; i++)
            {
                CareKind kind = (CareKind)i;
                int actionIndex = i;
                care[i] = ButtonAt("Care" + i, root.transform, font, careLabels[i]);
                careIcons[i] = PictogramAt("CarePictogram", care[i].transform, (HeadquartersPictogram)(i + 3));
                care[i].gameObject.AddComponent<HeadquartersAccessibleName>().Name = careLabels[i];
                care[i].onClick.AddListener(() =>
                {
                    if (openPanel != HeadquartersG3Panel.Care ||
                        !care[actionIndex].gameObject.activeInHierarchy ||
                        !care[actionIndex].interactable) return;
                    presenter?.Care(kind);
                    ClosePanel();
                });
            }
            string[] routeLabels = { "Гулять", "На арену", "Истории", "Задачи" };
            for (int i = 0; i < 4; i++)
            {
                routes[i] = ButtonAt("Route" + i, root.transform, font, routeLabels[i]);
                routes[i].gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                    i == 0 ? "Гулять — пока недоступно: измеренная прогулка M2" :
                    i == 1 ? "На арену — техническая Меловая дуэль" :
                    routeLabels[i] + " — внутренний материал, синтетический профиль";
                routes[i].interactable = false;
                routes[i].GetComponentInChildren<Text>().fontSize = 23;
            }
            routes[0].onClick.AddListener(() =>
            {
                if (openWalk == null || last == null || !routes[0].interactable ||
                    openPanel != HeadquartersG3Panel.Closed) return;
                openWalk(last.State.Slot);
            });
            routes[1].onClick.AddListener(OpenTechnicalArena);
            routes[2].onClick.AddListener(OpenStory);
            routes[3].onClick.AddListener(OpenPuzzle);
            string[] navLabels = { "Дом", "Приключения", "Игры", "Друзья" };
            for (int i = 0; i < 4; i++)
            {
                navigation[i] = ButtonAt("Nav" + i, root.transform, font, navLabels[i]);
                navigation[i].interactable = false;
                navigation[i].gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                    navLabels[i] + " — пока недоступно";
            }
            careLauncher = ButtonAt("CareLauncher", root.transform, font, "Забота об Импульсе  ▾");
            careLauncher.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Забота об Импульсе, открыть действия";
            careLauncher.onClick.AddListener(OpenCare);
            moreLauncher = ButtonAt("MoreLauncher", root.transform, font, "Ещё  ▾");
            moreLauncher.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Ещё, открыть Истории и Задачи";
            moreLauncher.onClick.AddListener(OpenMore);
            modalScrim = ImageAt("ModalScrim", root.transform, new Color(.01f, .02f, .04f, .64f));
            modalScrim.raycastTarget = true; // Intercepts all background pointer input.
            carePanel = ImageAt("CarePanel", root.transform, new Color(.02f, .16f, .25f, .98f));
            carePanel.raycastTarget = true;
            morePanel = ImageAt("MorePanel", root.transform, new Color(.04f, .11f, .23f, .98f));
            morePanel.raycastTarget = true;
            careTitle.transform.SetAsLastSibling();
            moreTitle = Label("MoreTitle", root.transform, font, 23, TextAnchor.MiddleLeft);
            moreTitle.text = "Ещё";
            moreTitle.gameObject.AddComponent<HeadquartersAccessibleName>().Name = "Ещё";
            foreach (Button button in care) button.transform.SetAsLastSibling();
            for (int i = 2; i < routes.Length; i++) routes[i].transform.SetAsLastSibling();
            careClose = ButtonAt("CareClose", root.transform, font, "×");
            moreClose = ButtonAt("MoreClose", root.transform, font, "×");
            careClose.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Забота об Импульсе. Закрыть панель";
            moreClose.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Ещё: Истории и Задачи. Закрыть панель";
            careClose.onClick.AddListener(ClosePanel);
            moreClose.onClick.AddListener(ClosePanel);
            moreClose.navigation = new Navigation { mode = Navigation.Mode.None };
            careClose.gameObject.AddComponent<HeadquartersG3CancelTarget>().Bind(this);
            moreClose.gameObject.AddComponent<HeadquartersG3CancelTarget>().Bind(this);
            foreach (Button button in care)
                button.gameObject.AddComponent<HeadquartersG3CancelTarget>().Bind(this);
            SetPanelVisibility();
            ApplyLayout();
        }

        private void ApplyLayout()
        {
            if (canvas == null || scaler == null) return;
            previousWidth = Screen.width; previousHeight = Screen.height;
            if (previousWidth <= 0 || previousHeight <= 0) return;
            selectedLayout = simulatedProfile ?? HeadquartersV2Layout.Closest(previousWidth, previousHeight);
            HeadquartersG3Layout l = HeadquartersG3Layout.For(selectedLayout, textScale);
            scaler.referenceResolution = new Vector2(l.Width, l.Height);
            Rect safe = Screen.safeArea;
            previousSafeArea = safe;
            float logicalHeight = Screen.height * (float)l.Width / Screen.width;
            float safeLeft = safe.xMin * l.Width / Screen.width;
            float safeRight = (Screen.width - safe.xMax) * l.Width / Screen.width;
            int safeTop = Mathf.CeilToInt((Screen.height - safe.yMax) * l.Width / Screen.width);
            int safeBottom = Mathf.CeilToInt(safe.yMin * l.Width / Screen.width);
            Rect logicalSafe = simulatedProfile.HasValue ? simulatedSafeArea :
                new Rect(safeLeft, safeTop, l.Width - safeLeft - safeRight, logicalHeight - safeTop - safeBottom);
            logicalSafeArea = logicalSafe;
            geometryFits = l.MeetsTouchTargets() && l.FitsSafeArea(logicalSafe);
            layoutVerified = geometryFits;
            Scale(profileTitle!, 18); Scale(boundary!, 13); Scale(team!, 18);
            Scale(heroCaption!, 20); Scale(status!, 18); Scale(reaction!, 18);
            Scale(reviewWarning!, 18); Scale(careTitle!, 18); Scale(moreTitle!, 23);
            Scale(careLauncher!.GetComponentInChildren<Text>(true), 18);
            Scale(moreLauncher!.GetComponentInChildren<Text>(true), 23);
            Scale(careClose!.GetComponentInChildren<Text>(true), 24);
            Scale(moreClose!.GetComponentInChildren<Text>(true), 24);
            foreach (Text need in needs) Scale(need, 14);
            for (int i = 0; i < 4; i++)
            {
                Scale(routes[i].GetComponentInChildren<Text>(true), 23);
                Scale(navigation[i].GetComponentInChildren<Text>(true), 18);
            }
            Scale(reveal!.GetComponentInChildren<Text>(true), 18);
            Scale(retry!.GetComponentInChildren<Text>(true), 18);
            Scale(silhouette!.GetComponentInChildren<Text>(true), 10);
            foreach (Button button in profiles) Scale(button.GetComponentInChildren<Text>(true), 18);
            Put(profileFrame!, l.Profile);
            Put(profileTitle!, new Rect(6f, 0f, l.Profile.width - 12f,
                textScale > 1.25f ? 52f : 32f));
            Put(boundary!, new Rect(6f, 32f, l.Profile.width - 12f, 20f));
            Put(teamButton!, l.Team);
            Put(team!, l.Team);
            Put(heroCaption!, l.HeroCaption);
            Put(silhouette!, l.Silhouette);
            Put(neutralPreview!, l.Silhouette);
            neutralPreview.NotifyRectChanged();
            for (int i = 0; i < 3; i++)
            {
                Rect panel = l.NeedPanel(i);
                Put(needCards[i], panel);
                bool large = textScale > 1.25f;
                Put(needIcons[i], new Rect(panel.x + 4f, panel.y + (large ? 39f : 23f), 16f, 16f));
                Put(needs[i], new Rect(panel.x + 3f, panel.y + (large ? 3f : 2f),
                    panel.width - 6f, large ? 50f : 24f));
                Put(needTracks[i], new Rect(panel.x + 26f, panel.y + (large ? 55f : 36f),
                    panel.width - 32f, 4f));
                needFills[i].rectTransform.anchorMin = new Vector2(0f, 0f);
                needFills[i].rectTransform.anchorMax = new Vector2(0f, 1f);
                needFills[i].rectTransform.pivot = new Vector2(0f, 0.5f);
                needFills[i].rectTransform.anchoredPosition = Vector2.zero;
            }
            Put(status!, l.Status);
            Put(reaction!, l.Reaction);
            Put(profiles[0], new Rect(l.Profile.x + 2f, l.Profile.y + 2f, 48f, 48f));
            Put(profiles[1], new Rect(l.Profile.x + 52f, l.Profile.y + 2f, 48f, 48f));
            Put(routes[0], l.Route(0)); Put(routes[1], l.Route(1));
            routes[1].GetComponentInChildren<Text>(true).text = textScale > 1.25f ?
                "На\nарену" : "На арену";
            Put(moreLauncher!, l.Route(2));
            Put(routes[2], l.MoreButton(0)); Put(routes[3], l.MoreButton(1));
            Put(careLauncher!, l.CareLauncher);
            for (int i = 0; i < 4; i++)
            {
                Put(care[i], l.CareButton(i)); Put(navigation[i], l.NavigationButton(i));
                care[i].GetComponentInChildren<Text>(true).text =
                    new[] { "Накормить", "Поиграть", "Умыться", "Отдых" }[i];
                Scale(care[i].GetComponentInChildren<Text>(true), 18);
                Rect buttonRect = l.CareButton(i);
                Put(careIcons[i], new Rect(5f, (buttonRect.height - 20f) / 2f, 20f, 20f));
                Put(care[i].GetComponentInChildren<Text>(true),
                    new Rect(27f, 2f, buttonRect.width - 31f, buttonRect.height - 4f));
            }
            LayoutNavigationLabels(l);
            Put(modalScrim!, new Rect(0f, 0f, l.Width, Mathf.Max(l.Height, logicalHeight)));
            Put(carePanel!, l.CareSheet); Put(morePanel!, l.MoreSheet);
            Put(careTitle!, l.SheetTitle(true)); Put(moreTitle!, l.SheetTitle(false));
            Put(careClose!, l.SheetClose(true)); Put(moreClose!, l.SheetClose(false));
            Put(reviewWarning!, l.ReviewWarning);
            Put(reveal!, l.RevealOrRetry);
            Put(retry!, l.RevealOrRetry);
            reviewWarning!.gameObject.SetActive(!layoutVerified);
            RenderLast();
            if (storyPuzzlePanel != null && storyPuzzlePanel.IsOpen)
                storyPuzzlePanel.UpdateLayout(l.Width, l.Height, logicalSafe, textScale);
            if (openPanel != HeadquartersG3Panel.Closed) ConfigurePanelNavigation();
        }

        private static Image ImageAt(string name, Transform parent, Color color)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Image));
            child.transform.SetParent(parent, false);
            Image image = child.GetComponent<Image>(); image.color = color; image.raycastTarget = false;
            return image;
        }
        private static Text Label(string name, Transform parent, Font font, int size, TextAnchor alignment)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Text));
            child.transform.SetParent(parent, false);
            Text label = child.GetComponent<Text>(); label.font = font; label.fontSize = size;
            label.alignment = alignment; label.color = Color.white; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }
        private static Button ButtonAt(string name, Transform parent, Font font, string label)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            child.transform.SetParent(parent, false);
            child.GetComponent<Image>().color = new Color(0.06f, 0.12f, 0.19f, 0.92f);
            Button button = child.GetComponent<Button>();
            Text text = Label("Label", child.transform, font, 18, TextAnchor.MiddleCenter);
            text.text = label; text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(4f, 0f); text.rectTransform.offsetMax = new Vector2(-4f, 0f);
            return button;
        }
        private static void Put(Component target, Rect rect)
        {
            var transform = (RectTransform)target.transform;
            transform.anchorMin = new Vector2(0f, 1f); transform.anchorMax = new Vector2(0f, 1f);
            transform.pivot = new Vector2(0f, 1f);
            transform.anchoredPosition = new Vector2(rect.x, -rect.y);
            transform.sizeDelta = new Vector2(rect.width, rect.height);
        }

        private void LayoutNavigationLabels(HeadquartersG3Layout layout)
        {
            string[] words = { "Дом", "Приключения", "Игры", "Друзья" };
            var labels = new Text[4];
            var widths = new float[4];
            var heights = new float[4];
            float combinedWidth = 0f;
            for (int index = 0; index < labels.Length; index++)
            {
                Text label = navigation[index].GetComponentInChildren<Text>(true);
                label.text = words[index];
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Truncate;
                labels[index] = label;
            }
            Canvas.ForceUpdateCanvases();
            for (int index = 0; index < labels.Length; index++)
            {
                widths[index] = Mathf.Ceil(labels[index].preferredWidth + 1f);
                heights[index] = Mathf.Ceil(labels[index].preferredHeight + 1f);
                combinedWidth += widths[index];
            }
            Rect nav = layout.Navigation;
            const float gap = 12f;
            const float edgeInset = 8f;
            bool oneRow = combinedWidth + gap * 3f + edgeInset * 2f <= nav.width;
            if (oneRow && textScale <= 1.25f)
            {
                for (int index = 0; index < labels.Length; index++)
                {
                    Rect cell = layout.NavigationButton(index);
                    Put(labels[index], new Rect((cell.width - widths[index]) / 2f,
                        (cell.height - heights[index]) / 2f,
                        widths[index], heights[index]));
                }
                return;
            }
            if (oneRow)
            {
                float left = nav.x + (nav.width - combinedWidth - gap * 3f) / 2f;
                for (int index = 0; index < labels.Length; index++)
                {
                    Rect cell = layout.NavigationButton(index);
                    Put(labels[index], new Rect(left - cell.x,
                        (cell.height - heights[index]) / 2f,
                        widths[index], heights[index]));
                    left += widths[index] + gap;
                }
                return;
            }
            // Large-text profiles without comfortable gaps need two visual text lanes. Their four
            // original button hit rects and the accepted G3 navigation bar stay put.
            Rect adventureCell = layout.NavigationButton(1);
            float adventureX = Mathf.Clamp(adventureCell.center.x - widths[1] / 2f,
                nav.x + 4f, nav.xMax - widths[1] - 4f);
            Put(labels[1], new Rect(adventureX - adventureCell.x, 2f,
                widths[1], heights[1]));
            float bottomY = nav.height - Mathf.Max(heights[0], heights[2], heights[3]) - 2f;
            Rect homeCell = layout.NavigationButton(0);
            float homeX = homeCell.center.x - widths[0] / 2f;
            Put(labels[0], new Rect(homeX - homeCell.x, bottomY,
                widths[0], heights[0]));
            Rect friendsCell = layout.NavigationButton(3);
            float friendsX = nav.xMax - widths[3] - 4f;
            Put(labels[3], new Rect(friendsX - friendsCell.x, bottomY,
                widths[3], heights[3]));
            Rect gamesCell = layout.NavigationButton(2);
            float gamesX = Mathf.Min(gamesCell.center.x - widths[2] / 2f,
                friendsX - widths[2] - 8f);
            Put(labels[2], new Rect(gamesX - gamesCell.x, bottomY,
                widths[2], heights[2]));
        }

        public bool NavigationLabelsReadable()
        {
            if (canvas == null) return false;
            Canvas.ForceUpdateCanvases();
            string[] expected = { "Дом", "Приключения", "Игры", "Друзья" };
            var rects = new Rect[4];
            for (int index = 0; index < navigation.Length; index++)
            {
                Text label = navigation[index].GetComponentInChildren<Text>(true);
                if (label.text != expected[index] ||
                    label.fontSize != Mathf.RoundToInt(18f * textScale) ||
                    label.preferredWidth > label.rectTransform.rect.width + 1f ||
                    label.preferredHeight > label.rectTransform.rect.height + 1f)
                    return false;
                var corners = new Vector3[4];
                label.rectTransform.GetWorldCorners(corners);
                rects[index] = new Rect(corners[0].x, corners[0].y,
                    corners[2].x - corners[0].x, corners[2].y - corners[0].y);
            }
            for (int first = 0; first < rects.Length; first++)
                for (int second = first + 1; second < rects.Length; second++)
                    if (rects[first].Overlaps(rects[second])) return false;
            return true;
        }
        private void Scale(Text text, int baseSize) => text.fontSize = Mathf.RoundToInt(baseSize * textScale);

        public static Rect StatusZone(HeadquartersV2Layout layout) =>
            new Rect(8f, layout.Hero.y + 42f, layout.Width - 16f, 104f);
        public static Rect WarningZone(HeadquartersV2Layout layout) =>
            new Rect(8f, layout.Hero.y + 154f, layout.Width - 16f, 48f);

        public bool FeedbackZonesDoNotOverlap()
        {
            if (status == null || reviewWarning == null || !reviewWarning.gameObject.activeSelf) return true;
            var statusCorners = new Vector3[4]; var warningCorners = new Vector3[4];
            status.rectTransform.GetWorldCorners(statusCorners); reviewWarning.rectTransform.GetWorldCorners(warningCorners);
            var statusRect = new Rect(statusCorners[0].x, statusCorners[0].y,
                statusCorners[2].x - statusCorners[0].x, statusCorners[2].y - statusCorners[0].y);
            var warningRect = new Rect(warningCorners[0].x, warningCorners[0].y,
                warningCorners[2].x - warningCorners[0].x, warningCorners[2].y - warningCorners[0].y);
            return !statusRect.Overlaps(warningRect);
        }

        private static HeadquartersB0Pictograms PictogramAt(string name, Transform parent, HeadquartersPictogram kind)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer),
                typeof(HeadquartersB0Pictograms));
            child.transform.SetParent(parent, false);
            HeadquartersB0Pictograms graphic = child.GetComponent<HeadquartersB0Pictograms>();
            graphic.Kind = kind; graphic.raycastTarget = false; graphic.color = Color.white; return graphic;
        }

        private bool VisibleTextFits()
        {
            if (canvas == null) return false;
            Canvas.ForceUpdateCanvases();
            foreach (Text text in canvas.GetComponentsInChildren<Text>(false))
            {
                if (text == reviewWarning || string.IsNullOrEmpty(text.text)) continue;
                if (text.preferredHeight > text.rectTransform.rect.height + 1f) return false;
            }
            return true;
        }

        private void FillNeed(int index, int value, int minimum, int maximum)
        {
            float ratio = maximum <= minimum ? 0f :
                Mathf.Clamp01((value - minimum) / (float)(maximum - minimum));
            float width = needTracks[index].rectTransform.sizeDelta.x;
            needFills[index].rectTransform.sizeDelta = new Vector2(width * ratio, 0f);
        }
    }

    /// <summary>Stable semantic name for UI automation and a later platform accessibility adapter.</summary>
    public sealed class HeadquartersAccessibleName : MonoBehaviour
    {
        [SerializeField] private string semanticName = string.Empty;
        public string Name { get => semanticName; set => semanticName = value ?? string.Empty; }
    }

    /// <summary>Routes the EventSystem Cancel action from a selected sheet control.</summary>
    public sealed class HeadquartersG3CancelTarget : MonoBehaviour, ICancelHandler
    {
        private HeadquartersB0View? view;
        public void Bind(HeadquartersB0View owner) => view = owner ??
            throw new ArgumentNullException(nameof(owner));
        public void OnCancel(BaseEventData eventData)
        {
            if (view != null && view.HandleBack()) eventData.Use();
        }
    }
}
