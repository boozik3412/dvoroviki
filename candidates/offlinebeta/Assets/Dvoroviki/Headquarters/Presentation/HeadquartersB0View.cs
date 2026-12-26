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
    public enum HeadquartersG3Panel { Closed, Care, More, Profile }

    /// <summary>Visible synthetic HQ shell. Composition must supply accepted rules, clock, store and V4 sprite.</summary>
    public sealed class HeadquartersB0View : MonoBehaviour, IHeadquartersB0Screen
    {
        [SerializeField] private Sprite? courtyardV4;
        [SerializeField] private ImpulseNeutralBinding? neutralPreviewBinding;
        [SerializeField] private float textScale = 1f;
        private Font? homeWalkTypeface, homeArenaTypeface, homeSecondaryTypeface, homeCompactTypeface;
        private int homeWalkTypeSize = 22, homeArenaTypeSize = 22, homeSecondaryTypeSize = 22;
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
        private Image? profileAvatar, homeLogo, homeNamePencil02, homeParentsLock02, homeTeamPeople02;
        private bool headerReferenceAssets02Ready;
        private Font? homeCareTypeface;
        private readonly Image[] teamPortraits = new Image[3];
        private Image? homeFeedbackPanel;
        private long homeFeedbackSequence31 = -1;
        private SyntheticProfileSlot? homeFeedbackSlot31;
        private float homeReactionUntil31;
        private Image? homeCareStrip, homeNavigationStrip;
        private Button? profileSwitch;
        private Button? profileOptions;
        private bool homePresentation;
        private bool activityOpen;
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
        private readonly HeadquartersHome36Meter[] homeNeedMeters = new HeadquartersHome36Meter[3];
        private float HomeNeedIconSize => textScale > 1.25f ? 28f : 26f;
        private float HomeNeedTextLeft => HomeNeedIconSize + 16f;
        private readonly Button[] profiles = new Button[2];
        private readonly Button[] care = new Button[4];
        private readonly Button[] routes = new Button[4];
        private readonly bool[] homeRouteIconVisible = new bool[4];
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
        private Func<bool>? externalPanelOpen;
        private Action? closeExternalPanel;
        private Action<SyntheticProfileSlot>? openEventPreview;
        private bool ExternalPanelOpen => activityOpen || (externalPanelOpen?.Invoke() ?? false);
        private Rect logicalSafeArea;
        private HeadquartersG3Layout? runtimeLayout;
        private float viewportLeft;
        private Vector2Int? prototypeViewport;
        private Image? profilePanel;
        private Text? profileHeading;
        private Button? profileClose, normalText, largeText;
        private readonly Image[] referenceNeeds = new Image[3];
        private readonly Image[] referenceCare = new Image[4];
        private readonly Image[] referenceNav = new Image[4];
        private float NavigationCaptionTopInset => homePresentation ? 43f : 26f;
        private const float NavigationCaptionTextPadding = 2f;
        private float NavigationCaptionInset38 => homePresentation && textScale > 1.25f ? HeadquartersG3Layout.NavigationLabelInset38 : 2f;
        // Home's sliced skin has an inset solid fill; the button rectangle includes its outer glow.
        private float NavigationCaptionBottomInset => homePresentation ? 6f : 2f;
        private HeadquartersG3Layout CurrentLayout => runtimeLayout ?? HeadquartersG3Layout.For(selectedLayout, textScale);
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

        public void ConfigureHomePresentation()
        {
            homePresentation = true;
            homeCareTypeface = Resources.Load<Font>("UiRevision29Home/Fonts/Caveat-600");
            neutralPreview?.ConfigureFullBodyFraming(true);
            neutralPreview?.BindIdle(Resources.Load<Home33IdleBinding>("Home33/Idle33Binding"));
            if (modalScrim != null)
            {
                foreach (Button button in care) button.transform.SetSiblingIndex(modalScrim.transform.GetSiblingIndex());
                for (int i = 2; i < routes.Length; i++) routes[i].transform.SetSiblingIndex(modalScrim.transform.GetSiblingIndex());
                careTitle!.transform.SetSiblingIndex(modalScrim.transform.GetSiblingIndex());
            }
            openPanel = HeadquartersG3Panel.Closed;
            SetPanelVisibility();
            ApplyLayout();
        }

        /// <summary>Apply the handed-off route typeface before glyph measurement; preserves labels, roots and text scale.</summary>
        public void ConfigureHomeRouteTypefaces(Font walk, Font arena, Font secondary, Font compact, int walkSize, int arenaSize, int secondarySize)
        {
            if (walk == null) throw new ArgumentNullException(nameof(walk));
            if (arena == null) throw new ArgumentNullException(nameof(arena));
            if (secondary == null) throw new ArgumentNullException(nameof(secondary));
            if (compact == null) throw new ArgumentNullException(nameof(compact));
            if (walkSize <= 0 || arenaSize <= 0 || secondarySize <= 0) throw new ArgumentOutOfRangeException(nameof(walkSize));
            if (homeWalkTypeface == walk && homeArenaTypeface == arena && homeSecondaryTypeface == secondary && homeCompactTypeface == compact && homeWalkTypeSize == walkSize &&
                homeArenaTypeSize == arenaSize && homeSecondaryTypeSize == secondarySize) return;
            homeWalkTypeface = walk; homeArenaTypeface = arena; homeSecondaryTypeface = secondary; homeCompactTypeface = compact;
            homeWalkTypeSize = walkSize; homeArenaTypeSize = arenaSize; homeSecondaryTypeSize = secondarySize;
            if (homePresentation && canvas != null) ApplyLayout();
        }

        public void ConfigureHeaderReferenceAssets02(Sprite portrait, Sprite pencil, Sprite parentsLock,
            Sprite firstTeamPortrait, Sprite secondTeamPortrait, Sprite thirdTeamPortrait, Sprite logo, Sprite teamPeople)
        {
            if (portrait == null || pencil == null || parentsLock == null || firstTeamPortrait == null ||
                secondTeamPortrait == null || thirdTeamPortrait == null || logo == null || teamPeople == null)
                throw new ArgumentException("Complete reference header decoration sprites are required.");
            if (headerReferenceAssets02Ready && profileAvatar!.sprite == portrait && homeNamePencil02!.sprite == pencil &&
                homeParentsLock02!.sprite == parentsLock && homeLogo!.sprite == logo && homeTeamPeople02!.sprite == teamPeople &&
                teamPortraits[0].sprite == firstTeamPortrait && teamPortraits[1].sprite == secondTeamPortrait &&
                teamPortraits[2].sprite == thirdTeamPortrait) return;
            profileAvatar!.sprite = portrait;
            homeNamePencil02!.sprite = pencil; homeParentsLock02!.sprite = parentsLock;
            teamPortraits[0].sprite = firstTeamPortrait;
            teamPortraits[1].sprite = secondTeamPortrait;
            teamPortraits[2].sprite = thirdTeamPortrait;
            homeLogo!.sprite = logo; homeTeamPeople02!.sprite = teamPeople;
            headerReferenceAssets02Ready = true;
            if (homePresentation) ApplyLayout();
        }

        // Presentation boundary only. The existing controller owns loading and pending decisions.
        public void SetActivityPresentation(bool open)
        {
            // Reload publishes Loading and Ready synchronously. Keep the route presentation
            // closed over both notifications so transient status geometry cannot consume the
            // retained Home frame or resize its target before the confirmed state is restored.
            activityOpen = true;
            if (open) { openPanel = HeadquartersG3Panel.Closed; SetPanelVisibility(); }
            else
            {
                routeError = null;
                try
                {
                    if (last?.State.Phase == HeadquartersB0Phase.Ready && !last.State.HasPending)
                        presenter?.Refresh();
                }
                finally { activityOpen = false; }
            }
            RenderLast();
        }

        public bool IsComposed => presenter != null && courtyardV4 != null;
        public bool LayoutFits => layoutVerified;
        public bool ReducedEffects { get; private set; }
        public float TextScale => textScale;
        public bool IsHomePresentation => homePresentation;
        public bool HomeRouteIconVisible(int index) => index >= 0 && index < 4 && homeRouteIconVisible[index];
        public bool HomeMotionAllowed => homePresentation && openPanel == HeadquartersG3Panel.Closed &&
            !ExternalPanelOpen && (storyPuzzlePanel == null || !storyPuzzlePanel.IsOpen) &&
            (duelBridge == null || !duelBridge.InDuel);
        public bool HomeFeedbackIsError => homePresentation && last != null &&
            (last.State.Phase == HeadquartersB0Phase.Error || last.State.Failure != HeadquartersFailure.None ||
             last.State.Phase == HeadquartersB0Phase.Ready && neutralPreview != null && neutralPreview.RequiresExplicitRetry);
        public bool HomeFeedbackIsConfirmed => homePresentation && last?.State.Phase == HeadquartersB0Phase.Ready &&
            last!.State.Failure == HeadquartersFailure.None && !last.State.HasPending && string.IsNullOrEmpty(routeError) &&
            (neutralPreview == null || !neutralPreview.RequiresExplicitRetry);
        public event Action<SyntheticProfileSlot>? LocalProfileSelected;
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

        /// <summary>One composition-owned modal boundary; no domain or persistence policy.</summary>
        public void BindSyntheticRoutePanels(Func<bool> isOpen, Action close,
            Action<SyntheticProfileSlot> previewEvents)
        {
            if (externalPanelOpen != null) throw new InvalidOperationException("Route panels already bound.");
            externalPanelOpen = isOpen ?? throw new ArgumentNullException(nameof(isOpen));
            closeExternalPanel = close ?? throw new ArgumentNullException(nameof(close));
            openEventPreview = previewEvents ?? throw new ArgumentNullException(nameof(previewEvents));
            navigation[1].GetComponent<HeadquartersAccessibleName>().Name =
                "Технический просмотр событий · SYNTHETIC · не награда за шаги";
            ApplyLayout();
        }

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
            Func<string, SyntheticProfileProvider, HeadquartersLocalCodec, IHeadquartersStore>? domainStoreFactory = null,
            SyntheticProfileSlot initialSlot = SyntheticProfileSlot.A)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (clock == null) throw new ArgumentNullException(nameof(clock));
            if (!Enum.IsDefined(typeof(SyntheticProfileSlot), initialSlot)) throw new ArgumentOutOfRangeException(nameof(initialSlot));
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
                Configure(new HeadquartersB0Controller(rules, clock, _ => store, acknowledgement), initialSlot);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is SecurityException || error is NotSupportedException)
            {
                ReportCompositionFailure(HeadquartersFailure.StoreFailure,
                    "Нет доступа к локальному сохранению. Действия заблокированы.");
            }
        }

        public void ConfigureReducedEffects(bool reduced)
        { ReducedEffects = reduced; neutralPreview?.ConfigureIdlePlayback(HomeMotionAllowed, reduced); }

        public void ConfigureLayoutSimulation(HeadquartersV2Profile profile, Rect safeArea, float scale)
        {
            prototypeViewport = null;
            simulatedProfile = profile; simulatedSafeArea = safeArea;
            ConfigureTextScale(scale);
        }

        public void ConfigurePrototypeViewport(int width, int height, Rect safeArea, float scale)
        {
            prototypeViewport = new Vector2Int(width, height); simulatedProfile = null;
            simulatedSafeArea = safeArea; ConfigureTextScale(scale);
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

        public void Configure(HeadquartersB0Controller controller, SyntheticProfileSlot initialSlot = SyntheticProfileSlot.A)
        {
            if (controller == null) throw new ArgumentNullException(nameof(controller));
            if (!Enum.IsDefined(typeof(SyntheticProfileSlot), initialSlot)) throw new ArgumentOutOfRangeException(nameof(initialSlot));
            if (presenter != null) throw new InvalidOperationException("Headquarters B0 already composed.");
            if (courtyardV4 == null) throw new InvalidOperationException("The approved V4 courtyard sprite is required.");
            if (canvas == null) BuildVisuals();
            presenter = new HeadquartersB0Presenter(controller, this);
            presenter.Select(initialSlot);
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
            if (homePresentation && homeReactionUntil31 > 0f && Time.unscaledTime >= homeReactionUntil31)
            {
                homeReactionUntil31 = 0f;
                RenderLast(); // Reclaim actor space when the one acknowledged care response ends.
            }
            if ((openPanel != HeadquartersG3Panel.Closed || ExternalPanelOpen) && Input.GetKeyDown(KeyCode.Escape))
                RouteBackThroughSelection();
            if (openPanel != HeadquartersG3Panel.Closed && Input.GetKeyDown(KeyCode.Tab))
                CyclePanelFocus();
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

        public void OpenCare()
        {
            if (!homePresentation) { Open(HeadquartersG3Panel.Care); return; }
            if (!ExternalPanelOpen && openPanel == HeadquartersG3Panel.Closed && care[0].IsInteractable() && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(care[0].gameObject);
        }
        public void OpenMore() { if (!homePresentation) Open(HeadquartersG3Panel.More); }
        public void OpenStory()
        {
            if (!CanOpenTechnicalRoute() || openPanel != (homePresentation ? HeadquartersG3Panel.Closed : HeadquartersG3Panel.More)) return;
            ClosePanel();
            try
            {
                EnsureStoryPuzzlePanel();
                HeadquartersG3Layout l = CurrentLayout;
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
            if (!CanOpenTechnicalRoute() || openPanel != (homePresentation ? HeadquartersG3Panel.Closed : HeadquartersG3Panel.More)) return;
            ClosePanel();
            try
            {
                EnsureStoryPuzzlePanel();
                HeadquartersG3Layout l = CurrentLayout;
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

        private bool CanOpenTechnicalRoute() => !ExternalPanelOpen && IsComposed && !string.IsNullOrWhiteSpace(storyPuzzleRoot) &&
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
            Button? returnButton = homePresentation ? routes[2] : moreLauncher;
            if (EventSystem.current != null && returnButton != null && returnButton.IsInteractable())
                EventSystem.current.SetSelectedGameObject(returnButton.gameObject);
        }

        /// <summary>Reacquire an owned hero preview after the separate duel scene returns.</summary>
        public void RefreshHeroAfterRouteReturn() => RenderLast();
        public void ReportLocalNotice(string message) => ShowRouteError(message);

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
            if (ExternalPanelOpen) { closeExternalPanel?.Invoke(); return true; }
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
            Button? trigger = previous == HeadquartersG3Panel.Profile ? profileSwitch : previous == HeadquartersG3Panel.Care ? careLauncher : moreLauncher;
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(trigger != null &&
                    trigger.gameObject.activeInHierarchy && trigger.interactable ?
                    trigger.gameObject : null);
        }

        private void Open(HeadquartersG3Panel panel)
        {
            if (ExternalPanelOpen) return;
            if (panel == HeadquartersG3Panel.Closed) { ClosePanel(); return; }
            if (canvas == null || !layoutVerified || openPanel != HeadquartersG3Panel.Closed) return;
            if (last == null || last.State.Phase != HeadquartersB0Phase.Ready) return;
            openPanel = panel;
            SetPanelVisibility();
            RenderLast();
            if (openPanel == HeadquartersG3Panel.Closed) return;
            ConfigurePanelNavigation();
            if (panel == HeadquartersG3Panel.Profile)
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(profileClose!.gameObject);
                return;
            }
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
            bool careOpen = !homePresentation && openPanel == HeadquartersG3Panel.Care;
            bool moreOpen = !homePresentation && openPanel == HeadquartersG3Panel.More;
            bool profileOpen = openPanel == HeadquartersG3Panel.Profile;
            modalScrim?.gameObject.SetActive(careOpen || moreOpen || profileOpen);
            profilePanel?.gameObject.SetActive(profileOpen);
            profileHeading?.gameObject.SetActive(profileOpen);
            profileClose?.gameObject.SetActive(profileOpen);
            normalText?.gameObject.SetActive(profileOpen);
            largeText?.gameObject.SetActive(profileOpen);
            foreach (Button button in profiles) if (button != null) button.gameObject.SetActive(profileOpen);
            carePanel?.gameObject.SetActive(careOpen);
            morePanel?.gameObject.SetActive(moreOpen);
            careTitle?.gameObject.SetActive(careOpen);
            moreTitle?.gameObject.SetActive(moreOpen);
            careClose?.gameObject.SetActive(careOpen);
            moreClose?.gameObject.SetActive(moreOpen);
            careLauncher?.gameObject.SetActive(!homePresentation);
            moreLauncher?.gameObject.SetActive(!homePresentation);
            profileOptions?.gameObject.SetActive(homePresentation);
            if (homePresentation) careTitle?.gameObject.SetActive(true);
            foreach (Button button in care) if (button != null) button.gameObject.SetActive(homePresentation || careOpen);
            for (int i = 2; i < routes.Length; i++)
                if (routes[i] != null) routes[i].gameObject.SetActive(homePresentation || moreOpen);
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
            if (homePresentation)
            {
                bool sameSlot = homeFeedbackSlot31 == model.State.Slot;
                bool confirmed = model.State.Phase == HeadquartersB0Phase.Ready &&
                    model.State.Failure == HeadquartersFailure.None && !model.State.HasPending;
                if (!sameSlot || !confirmed) homeReactionUntil31 = 0f;
                if (confirmed && model.State.Cue.HasValue && (!sameSlot || homeFeedbackSequence31 != model.State.CueSequence))
                    homeReactionUntil31 = Time.unscaledTime + 6f;
                homeFeedbackSlot31 = model.State.Slot;
                homeFeedbackSequence31 = model.State.CueSequence;
            }
            last = model;
            if (status == null) return;
            status.text = string.IsNullOrEmpty(routeError) ? model.Status : model.Status + " · " + routeError;
            if (homePresentation && model.State.Phase == HeadquartersB0Phase.Ready &&
                model.State.Failure == HeadquartersFailure.None && !model.State.HasPending &&
                string.IsNullOrEmpty(routeError) && neutralPreview != null && neutralPreview.RequiresExplicitRetry)
                status.text = "Портрет не загрузился. Можно повторить.";
            reaction!.text = model.Reaction;
            bool hasHero = model.State.Snapshot != null;
            bool detailState = model.State.Phase == HeadquartersB0Phase.Error ||
                model.State.Phase == HeadquartersB0Phase.Empty || model.State.Phase == HeadquartersB0Phase.Paused;
            heroCaption!.text = hasHero ? "ИМПУЛЬС · УР. " + model.State.Snapshot!.Level : "ИМПУЛЬС · ОЖИДАНИЕ";
            team!.text = homePresentation ? "Команда" : "К";
            profileTitle!.text = homePresentation ? "Импульс" : textScale > 1.25f ?
                "ИМПУЛЬС · " + (model.State.Slot == SyntheticProfileSlot.A ? "А" : "Б") :
                hasHero ? "ИМПУЛЬС · УР. " + model.State.Snapshot!.Level : "ИМПУЛЬС";
            boundary!.text = homePresentation && hasHero ? "Уровень " + model.State.Snapshot!.Level :
                "Профиль " + (model.State.Slot == SyntheticProfileSlot.A ? "А" : "Б") + " · на устройстве";
            heroCaption!.gameObject.SetActive(!homePresentation);
            bool quietSavedHome = homePresentation && HomeFeedbackIsConfirmed && !model.State.Offline;
            status.gameObject.SetActive(!homePresentation || !quietSavedHome && !string.IsNullOrEmpty(status.text));
            if (homePresentation && profileHeading != null)
                profileHeading.text = HomeFeedbackIsConfirmed ? "Сохранено\nна устройстве" : "У каждого — свой прогресс";
            if (homePresentation && profileOptions != null)
                profileOptions.GetComponent<HeadquartersAccessibleName>().Name = "Родителям. Профиль на устройстве и размер текста. " + model.Status;
            reaction!.gameObject.SetActive(!homePresentation ||
                model.State.Phase == HeadquartersB0Phase.Ready && model.State.Failure == HeadquartersFailure.None &&
                !model.State.HasPending && (neutralPreview == null || !neutralPreview.RequiresExplicitRetry) &&
                string.IsNullOrEmpty(routeError) && !string.IsNullOrEmpty(model.Reaction) && Time.unscaledTime < homeReactionUntil31);
            boundary.gameObject.SetActive(homePresentation || textScale <= 1.25f);
            bool walkAllowsProfileSwitch = !ExternalPanelOpen && (canSwitchWalkProfile?.Invoke() ?? true);
            profileSwitch!.gameObject.GetComponent<HeadquartersAccessibleName>().Name =
                "Тестовый профиль " + model.State.Slot +
                (walkAllowsProfileSwitch ? ". Открыть профиль на устройстве" : ". Смена занята прогулкой");
            if (hasHero)
            {
                NeedState n = model.State.Snapshot!.Needs;
                needs[0].text = "Сытость";
                needs[1].text = !homePresentation && textScale > 1.25f && CurrentLayout.Width < 360 ? "Бод-\nрость" : "Бодрость";
                needs[2].text = !homePresentation && textScale > 1.25f &&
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
                for (int i = 0; i < 3; i++)
                {
                    needFills[i].rectTransform.sizeDelta = new Vector2(0f, 0f);
                    homeNeedMeters[i].SetValue(0f);
                }
            }
            PrepareHomeNeedTracking(CurrentLayout);
            if (MeasuredRowsNeedLayout(CurrentLayout)) { ApplyLayout(); return; }
            LayoutProfileText(CurrentLayout);
            reveal!.gameObject.SetActive(model.State.Phase == HeadquartersB0Phase.Revealing);
            UpdateRetryAction();
            HeadquartersG3Layout l = CurrentLayout;
            bool feedbackFits = !homePresentation || LayoutHomeFeedback(l);
            if (!homePresentation) PutMeasuredStatus(l, detailState ? l.FallbackStatus :
                model.State.Phase == HeadquartersB0Phase.Revealing ?
                    new Rect(8f, l.Hero.yMax - 125f, l.Width - 16f, 48f) : l.Status);
            bool visibleTextFits = !geometryFits || VisibleTextFits();
            layoutVerified = geometryFits && feedbackFits && visibleTextFits;
            if (!layoutVerified && !homePresentation) Put(status, l.FallbackStatus);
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
                care[index].interactable = !ExternalPanelOpen &&
                    openPanel == (homePresentation ? HeadquartersG3Panel.Closed : HeadquartersG3Panel.Care) &&
                    IsComposed && layoutVerified && model.CanCare;
            bool closed = openPanel == HeadquartersG3Panel.Closed && !ExternalPanelOpen;
            careLauncher!.interactable = closed && IsComposed && layoutVerified &&
                model.State.Phase == HeadquartersB0Phase.Ready;
            moreLauncher!.interactable = closed && IsComposed && layoutVerified &&
                model.State.Phase == HeadquartersB0Phase.Ready;
            profileSwitch.interactable = closed && IsComposed && layoutVerified &&
                walkAllowsProfileSwitch;
            if (profileOptions != null) profileOptions.interactable = profileSwitch.interactable;
            reveal.interactable = closed && geometryFits;
            profiles[0].interactable = IsComposed && geometryFits && walkAllowsProfileSwitch &&
                model.State.Slot != SyntheticProfileSlot.A;
            profiles[1].interactable = IsComposed && geometryFits && walkAllowsProfileSwitch &&
                model.State.Slot != SyntheticProfileSlot.B;
            bool routesReady = !ExternalPanelOpen && IsComposed && !string.IsNullOrWhiteSpace(storyPuzzleRoot) &&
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
            routes[2].interactable = routesReady && openPanel == (homePresentation ? HeadquartersG3Panel.Closed : HeadquartersG3Panel.More);
            routes[3].interactable = routes[2].interactable;
            foreach (Button button in navigation) button.interactable = routesReady && closed;
            teamButton!.interactable = routesReady && closed;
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
            bool showHero = !ExternalPanelOpen && hasHero && !detailState && layoutVerified &&
                (storyPuzzlePanel == null || !storyPuzzlePanel.IsOpen) &&
                (duelBridge == null || !duelBridge.InDuel);
            neutralPreview.ConfigureIdlePlayback(HomeMotionAllowed, ReducedEffects);
            bool previewReady = neutralPreview.Show(showHero);
            silhouette.gameObject.SetActive(showHero && !previewReady);
        }

        private void OnNeutralPreviewReady()
        {
            RefreshHeroVisual();
            UpdateRetryAction();
            if (homePresentation) RenderLast(); // Reserve retry space after the actual preview state settles.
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
            reaction!.text = "Локальный прототип · загрузка";
            foreach (Button button in care) button.interactable = false;
            foreach (Button button in profiles) button.interactable = false;
            if (careLauncher != null) careLauncher.interactable = false;
            if (moreLauncher != null) moreLauncher.interactable = false;
            if (profileSwitch != null) profileSwitch.interactable = false;
            if (profileOptions != null) profileOptions.interactable = false;
            if (reveal != null) reveal.gameObject.SetActive(false);
            if (retry != null) retry.gameObject.SetActive(false);
            silhouette!.gameObject.SetActive(false);
            neutralPreview?.Show(false);
            if (homePresentation)
            {
                status.gameObject.SetActive(true);
                reaction.gameObject.SetActive(!string.IsNullOrEmpty(reaction.text));
                LayoutHomeFeedback(CurrentLayout);
            }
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
            homeCareStrip = ImageAt("HomeCarePanel25", root.transform, new Color32(6, 35, 73, 255));
            homeNavigationStrip = ImageAt("HomeNavigationPanel25", root.transform, new Color32(6, 35, 73, 255));
            homeCareStrip.gameObject.SetActive(false); homeNavigationStrip.gameObject.SetActive(false);
            profileFrame = ImageAt("ProfileCard", root.transform, new Color(.06f, .12f, .19f, .92f));
            profileFrame.raycastTarget = true;
            profileSwitch = profileFrame.gameObject.AddComponent<Button>();
            profileSwitch.onClick.AddListener(() =>
            {
                if (last == null || presenter == null || !profileSwitch.interactable ||
                    ExternalPanelOpen ||
                    openPanel != HeadquartersG3Panel.Closed ||
                    canSwitchWalkProfile != null && !canSwitchWalkProfile()) return;
                Open(HeadquartersG3Panel.Profile);
            });
            profileFrame.gameObject.AddComponent<HeadquartersAccessibleName>();
            profileOptions = ButtonAt("ProfileOptions", root.transform, font, "Родителям");
            profileOptions.gameObject.AddComponent<HeadquartersAccessibleName>().Name = "Родителям. Профиль на устройстве и размер текста";
            profileOptions.onClick.AddListener(() =>
            {
                if (profileSwitch.IsInteractable()) profileSwitch.onClick.Invoke();
            });
            profileTitle = Label("Profile", profileFrame.transform, font, 18, TextAnchor.MiddleLeft);
            boundary = Label("SyntheticBoundary", profileFrame.transform, font, 13, TextAnchor.MiddleCenter);
            profileAvatar = ImageAt("Reference-avatar", profileFrame.transform, Color.white);
            profileAvatar.preserveAspect = true;
            profileAvatar.gameObject.SetActive(false);
            // Reference decorations are separate noninteractive children of existing guarded entries.
            // Their exact delivered sprites and paint rectangles are bound by the header consumer.
            homeNamePencil02 = ImageAt("HomeHeaderPencil02", profileFrame.transform, Color.white);
            homeNamePencil02.preserveAspect = true; homeNamePencil02.gameObject.SetActive(false);
            homeParentsLock02 = ImageAt("HomeHeaderLock02", profileOptions.transform, Color.white);
            homeParentsLock02.preserveAspect = true; homeParentsLock02.gameObject.SetActive(false);
            teamButton = ButtonAt("TeamButton", root.transform, font, string.Empty);
            teamButton.interactable = false;
            teamButton.onClick.AddListener(() => ShowRouteError("Команда появится позже. Сейчас доступна игра на этом устройстве."));
            teamButton.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Команда — пока недоступно";
            team = Label("Team", root.transform, font, 18, TextAnchor.MiddleCenter);
            for (int i = 0; i < teamPortraits.Length; i++)
            {
                teamPortraits[i] = ImageAt("TeamDecoration29-" + i, teamButton.transform, Color.white);
                teamPortraits[i].preserveAspect = true;
                teamPortraits[i].name = "TeamDecoration29-" + i;
                teamPortraits[i].raycastTarget = false; teamPortraits[i].gameObject.SetActive(false);
            }
            homeTeamPeople02 = ImageAt("HomeHeaderPeople02", teamButton.transform, Color.white);
            homeTeamPeople02.preserveAspect = true; homeTeamPeople02.gameObject.SetActive(false);
            homeTeamPeople02.transform.SetAsFirstSibling();
            homeLogo = ImageAt("HomeLogo29", root.transform, Color.white);
            // The exact main_screen logo is supplied only by the complete Header02 binding.
            homeLogo.preserveAspect = true; homeLogo.gameObject.SetActive(false);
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
                var meter = new GameObject("Home36NeedMeter", typeof(RectTransform), typeof(CanvasRenderer),
                    typeof(HeadquartersHome36Meter));
                meter.transform.SetParent(needTracks[i].transform, false);
                homeNeedMeters[i] = meter.GetComponent<HeadquartersHome36Meter>();
                RectTransform meterRect = homeNeedMeters[i].rectTransform;
                meterRect.anchorMin = Vector2.zero; meterRect.anchorMax = Vector2.one;
                meterRect.offsetMin = meterRect.offsetMax = Vector2.zero;
                homeNeedMeters[i].raycastTarget = false; meter.SetActive(false);
            }
            silhouette = new GameObject("TemporaryImpulse", typeof(RectTransform), typeof(TemporaryImpulseSilhouette))
                .GetComponent<TemporaryImpulseSilhouette>();
            silhouette.transform.SetParent(root.transform, false);
            neutralPreview = new GameObject("NeutralImpulsePreview", typeof(RectTransform),
                typeof(RawImage), typeof(ImpulseNeutralPreviewBridge))
                .GetComponent<ImpulseNeutralPreviewBridge>();
            neutralPreview.transform.SetParent(root.transform, false);
            neutralPreview.Bind(neutralPreviewBinding);
            neutralPreview.ConfigureFullBodyFraming(homePresentation);
            neutralPreview.ReadyChanged += OnNeutralPreviewReady;
            neutralPreview.gameObject.SetActive(false);
            homeFeedbackPanel = ImageAt("HomeFeedbackPanel25", root.transform, new Color32(6, 35, 73, 255));
            homeFeedbackPanel.gameObject.SetActive(false);
            status = Label("Status", root.transform, font, 18, TextAnchor.MiddleCenter);
            reaction = Label("Reaction", root.transform, font, 18, TextAnchor.MiddleCenter);
            careTitle = Label("CareTitle", root.transform, font, 18, TextAnchor.MiddleLeft);
            careTitle.text = "Забота об Импульсе";
            careTitle.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Забота об Импульсе";
            reviewWarning = Label("UxReviewRequired", root.transform, font, 18, TextAnchor.MiddleCenter);
            reviewWarning.text = "Недостаточно места. Поверни экран вертикально.";
            reveal = ButtonAt("Reveal", root.transform, font, "ПОЗНАКОМИТЬСЯ");
            reveal.onClick.AddListener(() => presenter?.CompleteReveal());
            retry = ButtonAt("Retry", root.transform, font, "ПОВТОРИТЬ ЗАГРУЗКУ");
            retry.onClick.AddListener(OnRetryClicked);
            for (int i = 0; i < 2; i++)
            {
                int slot = i;
                profiles[i] = ButtonAt("Profile" + i, root.transform, font, i == 0 ? "Профиль А" : "Профиль Б");
                profiles[i].onClick.AddListener(() =>
                {
                    if (presenter == null || ExternalPanelOpen ||
                        canSwitchWalkProfile != null && !canSwitchWalkProfile()) return;
                    SyntheticProfileSlot next = (SyntheticProfileSlot)slot;
                    ClosePanel();
                    presenter.Select(next);
                    if (CurrentProfileSlot == next) { walkProfileChanged?.Invoke(next); LocalProfileSelected?.Invoke(next); }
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
                    if (ExternalPanelOpen || openPanel != (homePresentation ? HeadquartersG3Panel.Closed : HeadquartersG3Panel.Care) ||
                        !care[actionIndex].gameObject.activeInHierarchy ||
                        !care[actionIndex].interactable) return;
                    presenter?.Care(kind);
                    if (!homePresentation) ClosePanel();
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
            navigation[1].onClick.AddListener(() =>
            {
                OpenMore(); OpenStory();
            });
            navigation[0].onClick.AddListener(() => ShowRouteError("Ты в штабе Импульса."));
            navigation[2].onClick.AddListener(OpenTechnicalArena);
            navigation[3].onClick.AddListener(() => ShowRouteError("Друзья появятся позже. Сетевой игры пока нет."));
            careLauncher = ButtonAt("CareLauncher", root.transform, font, "Забота об Импульсе  ▾");
            careLauncher.gameObject.AddComponent<HeadquartersAccessibleName>().Name =
                "Забота об Импульсе, открыть действия";
            careLauncher.onClick.AddListener(OpenCare);
            moreLauncher = ButtonAt("MoreLauncher", root.transform, font, "Ещё");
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
            profilePanel = ImageAt("ProfilePanel", root.transform, new Color(.02f, .11f, .25f, 1));
            profilePanel.raycastTarget = true;
            profileHeading = Label("ProfileHeading", root.transform, font, 18, TextAnchor.MiddleLeft);
            profileHeading.text = "У каждого — свой прогресс";
            foreach (Button button in profiles) button.transform.SetAsLastSibling();
            normalText = ButtonAt("Text100", root.transform, font, "Текст 100%");
            largeText = ButtonAt("Text150", root.transform, font, "Текст 150%");
            normalText.onClick.AddListener(() => ConfigureTextScale(1));
            largeText.onClick.AddListener(() => ConfigureTextScale(1.5f));
            profileClose = ButtonAt("ProfileClose", root.transform, font, "×");
            profileClose.onClick.AddListener(ClosePanel);
            ApplyReferenceSkin();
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
            int logicalWidth = simulatedProfile.HasValue || homePresentation ? HeadquartersV2Layout.For(selectedLayout).Width : Mathf.Clamp(Screen.width, 320, 412);
            scaler.referenceResolution = new Vector2(logicalWidth, Screen.height * (float)logicalWidth / Screen.width);
            Rect safe = Screen.safeArea;
            previousSafeArea = safe;
            float logicalHeight = Screen.height * (float)logicalWidth / Screen.width;
            float safeLeft = safe.xMin * logicalWidth / Screen.width;
            float safeRight = (Screen.width - safe.xMax) * logicalWidth / Screen.width;
            int safeTop = Mathf.CeilToInt((Screen.height - safe.yMax) * logicalWidth / Screen.width);
            int safeBottom = Mathf.CeilToInt(safe.yMin * logicalWidth / Screen.width);
            viewportLeft = simulatedProfile.HasValue ? 0 : safeLeft;
            runtimeLayout = homePresentation ?
                (simulatedProfile.HasValue ? HeadquartersG3Layout.ForHome(selectedLayout, textScale) :
                HeadquartersG3Layout.ForHome(selectedLayout, textScale,
                    Mathf.Max(320, Mathf.FloorToInt(logicalWidth - safeLeft - safeRight)),
                    Mathf.RoundToInt(logicalHeight), safeTop, safeBottom)) :
                simulatedProfile.HasValue ? HeadquartersG3Layout.For(selectedLayout, textScale) :
                HeadquartersG3Layout.ForViewport(Mathf.Max(320, Mathf.FloorToInt(logicalWidth - safeLeft - safeRight)),
                    Mathf.RoundToInt(logicalHeight), safeTop, safeBottom, textScale);
            if (prototypeViewport.HasValue)
            {
                Vector2Int size = prototypeViewport.Value;
                scaler.referenceResolution = size;
                runtimeLayout = homePresentation ? HeadquartersG3Layout.ForHome(selectedLayout, textScale, size.x, size.y,
                    Mathf.RoundToInt(simulatedSafeArea.y), Mathf.RoundToInt(size.y - simulatedSafeArea.yMax)) :
                    HeadquartersG3Layout.ForViewport(size.x, size.y,
                    Mathf.RoundToInt(simulatedSafeArea.y), Mathf.RoundToInt(size.y - simulatedSafeArea.yMax), textScale);
                logicalHeight = size.y; viewportLeft = 0;
            }
            HeadquartersG3Layout l = runtimeLayout;
            Rect logicalSafe = simulatedProfile.HasValue || prototypeViewport.HasValue ? simulatedSafeArea :
                new Rect(0, safeTop, l.Width, logicalHeight - safeTop - safeBottom);
            logicalSafeArea = logicalSafe;
            geometryFits = l.MeetsTouchTargets() && l.FitsSafeArea(logicalSafe);
            layoutVerified = geometryFits;
            Scale(profileTitle!, homePresentation ? 16 : 18); Scale(boundary!, homePresentation ? 11 : 13); Scale(team!, homePresentation ? 14 : 18);
            if (homePresentation && homeSecondaryTypeface != null) profileTitle!.font = homeSecondaryTypeface;
            if (homePresentation && homeCompactTypeface != null) { boundary!.font = homeCompactTypeface; team!.font = homeCompactTypeface; }
            if (homePresentation && homeCareTypeface != null) { careTitle!.font = homeCareTypeface; careTitle.fontStyle = FontStyle.Normal; }
            profileTitle!.fontStyle = homePresentation && homeSecondaryTypeface == null ? FontStyle.Bold : FontStyle.Normal;
            profileTitle.color = homePresentation ? new Color32(245, 249, 255, 255) : Color.white;
            boundary!.color = homePresentation ? new Color32(244, 248, 255, 255) : Color.white;
            if (homePresentation) ConfigureHeaderTypography02(l);
            Scale(heroCaption!, 16); Scale(status!, homePresentation ? 13 : 14); Scale(reaction!, homePresentation ? 13 : 14);
            Scale(reviewWarning!, 18); Scale(careTitle!, 18); Scale(moreTitle!, 23);
            Scale(careLauncher!.GetComponentInChildren<Text>(true), 18);
            Scale(moreLauncher!.GetComponentInChildren<Text>(true), 22);
            Scale(careClose!.GetComponentInChildren<Text>(true), 24);
            Scale(moreClose!.GetComponentInChildren<Text>(true), 24);
            foreach (Text need in needs)
            {
                if (homePresentation && homeCompactTypeface != null) need.font = homeCompactTypeface;
                Scale(need, homePresentation && homeCompactTypeface != null ? 11 : 14);
                need.fontStyle = !homePresentation || homeCompactTypeface != null ? FontStyle.Normal : FontStyle.Bold;
                need.color = homePresentation ? new Color32(245, 249, 255, 255) : Color.white;
            }
            for (int i = 0; i < 4; i++)
            {
                Text routeCaption = routes[i].GetComponentInChildren<Text>(true);
                Font? handedOffFace = i == 0 ? homeWalkTypeface : i == 1 ? homeArenaTypeface : homeSecondaryTypeface;
                if (homePresentation && handedOffFace != null) routeCaption.font = handedOffFace;
                int routeTypeSize = !homePresentation || handedOffFace == null ? 22 :
                    i == 0 ? homeWalkTypeSize : i == 1 ? homeArenaTypeSize : homeSecondaryTypeSize;
                Scale(routeCaption, routeTypeSize);
                // The imported static faces already contain their real weight/italic outlines.
                routeCaption.fontStyle = !homePresentation || handedOffFace != null ? FontStyle.Normal : FontStyle.Bold;
                if (homePresentation && handedOffFace != null)
                {
                    // Designer primary line-height1.04 / secondary1.2, using this imported font's own metrics.
                    routeCaption.lineSpacing = handedOffFace.lineHeight > 0 && handedOffFace.fontSize > 0
                        ? (i < 2 ? 1.04f : 1.2f) * handedOffFace.fontSize / handedOffFace.lineHeight : 1f;
                    HomeShape27TextTracking.PrepareLettering(routeCaption, -.015f);
                }
                Text navCaption = navigation[i].GetComponentInChildren<Text>(true);
                if (homePresentation && homeCompactTypeface != null) navCaption.font = homeCompactTypeface;
                Scale(navCaption, homePresentation ? 12 : 14);
                navCaption.fontStyle = !homePresentation || homeCompactTypeface != null ? FontStyle.Normal : FontStyle.Bold;
            }
            PrepareHomeNeedTracking(l);
            if (homePresentation && textScale > 1.25f)
            {
                // Measure the actual selected font/size for every caption, not fixed button weights.
                var widths = new Vector4();
                for (int i = 0; i < navigation.Length; i++)
                    widths[i] = navigation[i].GetComponentInChildren<Text>(true).preferredWidth;
                l = l.WithNavigationCaptionWidths38(widths); runtimeLayout = l;
            }
            // Reserve actual wrapped caption height at the unchanged font scale before positioning rows.
            LayoutNavigationLabels(l);
            Canvas.ForceUpdateCanvases();
            float requiredNavigationHeight = l.Navigation.height;
            for (int i = 0; i < navigation.Length; i++)
            {
                Text label = navigation[i].GetComponentInChildren<Text>(true);
                float captionHeight = label.preferredHeight;
                if (homePresentation || captionHeight > label.rectTransform.rect.height + 1f)
                    requiredNavigationHeight = Mathf.Max(requiredNavigationHeight, Mathf.Ceil(captionHeight) +
                        NavigationCaptionTopInset + NavigationCaptionBottomInset + NavigationCaptionTextPadding);
            }
            if (homePresentation)
            {
                l = l.WithHeaderText02(HeaderPreferredSize02(profileTitle!, l, "name"),
                    HeaderPreferredSize02(boundary!, l, "level"), HeaderPreferredSize02(team!, l, "team"),
                    HeaderPreferredSize02(profileOptions!.GetComponentInChildren<Text>(true), l, "parents"));
                runtimeLayout = l;
            }
            float requiredNeedHeight = RequiredNeedHeight(l);
            float requiredProfileHeight = RequiredProfileHeight(l);
            float requiredCareHeight = RequiredCareHeight(l);
            float requiredPrimaryHeight = RequiredRouteHeight33(l, 0, .68f);
            float requiredSecondaryHeight = RequiredRouteHeight33(l, 2, .70f);
            if (requiredNavigationHeight > l.Navigation.height || requiredNeedHeight > l.NeedPanel(0).height ||
                requiredProfileHeight > l.Profile.height || requiredCareHeight > l.CareLauncher.height ||
                requiredPrimaryHeight > l.Route(0).height || requiredSecondaryHeight > l.MoreButton(0).height)
            {
                l = l.WithMinimumRowHeights(requiredNavigationHeight, requiredNeedHeight, requiredProfileHeight, requiredCareHeight, requiredPrimaryHeight, requiredSecondaryHeight);
                runtimeLayout = l;
                geometryFits = l.MeetsTouchTargets() && l.FitsSafeArea(logicalSafe);
                layoutVerified = geometryFits;
            }
            Scale(reveal!.GetComponentInChildren<Text>(true), 18);
            Scale(retry!.GetComponentInChildren<Text>(true), 18);
            Text temporaryDisclosure = silhouette!.GetComponentInChildren<Text>(true);
            Scale(temporaryDisclosure, 10);
            foreach (Button button in profiles) Scale(button.GetComponentInChildren<Text>(true), 18);
            Put(profileFrame!, l.Profile);
            LayoutProfileText(l);
            if (homePresentation)
            {
                Put(profileOptions!, l.ProfileOptions);
                PutHeaderText02(profileOptions!.GetComponentInChildren<Text>(true), "parents", l.HeaderTextRect02("parents"), l.ProfileOptions, l);
            }
            LayoutHomeHeader02(l);
            if (homePresentation)
            {
                l = l.WithHomeHeaderContentBottom(HomeHeaderContentBottom34(l));
                runtimeLayout = l;
                geometryFits = l.MeetsTouchTargets() && l.FitsSafeArea(logicalSafe);
                layoutVerified = geometryFits;
            }
            Put(heroCaption!, l.HeroCaption);
            if (!homePresentation) PlaceHeroPreview(l.Silhouette);
            for (int i = 0; i < 3; i++)
            {
                Rect panel = l.NeedPanel(i);
                homeNeedMeters[i].gameObject.SetActive(homePresentation);
                if (homePresentation)
                {
                    Color accent = i == 0 ? new Color32(117, 235, 176, 255) :
                        i == 1 ? new Color32(255, 216, 98, 255) : new Color32(255, 130, 200, 255);
                    needCards[i].GetComponent<Outline>().effectColor = accent;
                    needIcons[i].color = accent;
                    homeNeedMeters[i].SetAccent(accent);
                    needTracks[i].color = Color.clear;
                    needFills[i].color = Color.clear;
                }
                Put(needCards[i], panel);
                bool sideBySide = homePresentation && HomeNeedSideBySide(l, i);
                float iconSize = homePresentation ? HomeNeedIconSize : 16f;
                float rowTop = panel.yMax - iconSize - (homePresentation ? 6f : 4f);
                Rect iconRect = sideBySide ? new Rect(panel.x + 6f, panel.y + (panel.height - iconSize) * .5f, iconSize, iconSize) :
                    new Rect(panel.x + 6f, rowTop, iconSize, iconSize);
                Put(needIcons[i], iconRect);
                // Existing sprite has transparent optical padding. Enlarge only the noninteractive
                // image around the same centre; preserve the reserved caption and progress geometry.
                float opticalSide = homePresentation ? iconSize * (96f / 56f) : iconSize;
                float opticalInset = (opticalSide - iconSize) * .5f;
                Put(referenceNeeds[i], new Rect(iconRect.x - opticalInset, iconRect.y - opticalInset,
                    opticalSide, opticalSide));
                Put(needs[i], sideBySide ? new Rect(panel.x + HomeNeedTextLeft, panel.y + 6f, panel.width - HomeNeedTextLeft - 6f, panel.height - 22f) :
                    new Rect(panel.x + (homePresentation ? 4f : 8f), panel.y + 4f,
                        panel.width - (homePresentation ? 8f : 16f), panel.height - iconSize - (homePresentation ? 16f : 12f)));
                float barHeight = homePresentation ? 8f : 6f;
                Put(needTracks[i], sideBySide ? new Rect(panel.x + HomeNeedTextLeft,
                    panel.yMax - 14f, panel.width - HomeNeedTextLeft - 6f, barHeight) :
                    new Rect(panel.x + iconSize + 12f, rowTop + (iconSize - barHeight) * .5f,
                        panel.width - iconSize - 18f, barHeight));
                if (!homePresentation)
                {
                    Put(needIcons[i], new Rect(panel.x + 8f, panel.yMax - 22f, 16f, 16f));
                    Put(referenceNeeds[i], new Rect(panel.x + 8f, panel.yMax - 22f, 16f, 16f));
                    Put(needs[i], new Rect(panel.x + 8f, panel.y + 6f, panel.width - 16f, panel.height - 32f));
                    Put(needTracks[i], new Rect(panel.x + 32f, panel.yMax - 17f, panel.width - 40f, 6f));
                }
                needFills[i].rectTransform.anchorMin = new Vector2(0f, 0f);
                needFills[i].rectTransform.anchorMax = new Vector2(0f, 1f);
                needFills[i].rectTransform.pivot = new Vector2(0f, 0.5f);
                needFills[i].rectTransform.anchoredPosition = Vector2.zero;
            }
            Put(status!, l.Status);
            Put(reaction!, l.Reaction);
            Put(profiles[0], new Rect(l.Profile.x + 2f, l.Profile.y + 2f, 48f, 48f));
            Put(profiles[1], new Rect(l.Profile.x + 52f, l.Profile.y + 2f, 48f, 48f));
            float sheetY = Mathf.Max(l.SafeTop + 60, (l.Height - 360) / 2f);
            Put(profilePanel!, new Rect(12, sheetY, l.Width - 24, 340));
            Put(profileHeading!, new Rect(24, sheetY + 8, l.Width - 100, 80));
            Scale(profileHeading!, 18);
            Put(profileClose!, new Rect(l.Width - 66, sheetY + 8, 48, 48));
            for (int i = 0; i < 2; i++) Put(profiles[i], new Rect(24, sheetY + 96 + i * 66, l.Width - 48, 60));
            Put(normalText!, new Rect(24, sheetY + 236, (l.Width - 54) / 2, 80));
            Put(largeText!, new Rect(30 + (l.Width - 54) / 2, sheetY + 236, (l.Width - 54) / 2, 80));
            Scale(normalText!.GetComponentInChildren<Text>(), 16); Scale(largeText!.GetComponentInChildren<Text>(), 16);
            Put(routes[0], l.Route(0)); Put(routes[1], l.Route(1));
            routes[0].GetComponentInChildren<Text>(true).text = homePresentation ? "Гулять" : "Гулять\nдемо";
            routes[1].GetComponentInChildren<Text>(true).text = !homePresentation && textScale > 1.25f ?
                "На\nарену" : "На арену";
            Put(moreLauncher!, l.Route(2));
            Put(routes[2], l.MoreButton(0)); Put(routes[3], l.MoreButton(1));
            LayoutHomeRouteLabels(l);
            Put(careLauncher!, l.CareLauncher);
            homeCareStrip!.gameObject.SetActive(homePresentation);
            homeNavigationStrip!.gameObject.SetActive(homePresentation);
            Put(homeCareStrip, homePresentation ? new Rect(l.CareLauncher.x, l.CareLauncher.y - l.HomeCareTitleHeight,
                l.CareLauncher.width, l.CareLauncher.height + l.HomeCareTitleHeight) : l.CareLauncher);
            Put(homeNavigationStrip, l.Navigation);
            for (int i = 0; i < 4; i++)
            {
                Put(care[i], l.CareButton(i)); Put(navigation[i], l.NavigationButton(i));
                care[i].GetComponentInChildren<Text>(true).text =
                    homePresentation && !l.CareLabels ? string.Empty : new[] { "Накормить", "Поиграть", "Умыться", "Отдых" }[i];
                Scale(care[i].GetComponentInChildren<Text>(true), homePresentation ? 14 : 18);
                Rect buttonRect = l.CareButton(i);
                Put(careIcons[i], new Rect(5f, (buttonRect.height - 20f) / 2f, 20f, 20f));
                Put(care[i].GetComponentInChildren<Text>(true), homePresentation ?
                    new Rect(2f, 42f, buttonRect.width - 4f, buttonRect.height - 52f) :
                    new Rect(27f, 2f, buttonRect.width - 31f, buttonRect.height - 4f));
            }
            LayoutNavigationLabels(l);
            for (int i = 0; i < 3; i++)
            {
                referenceNeeds[i].preserveAspect = true; referenceNeeds[i].raycastTarget = false;
                needIcons[i].enabled = false;
            }
            for (int i = 0; i < 4; i++)
            {
                Rect cell = l.CareButton(i);
                bool careLabels = homePresentation && l.CareLabels;
                float iconSize = homePresentation ? (textScale > 1.25f ? 44f : 42f) : careLabels ? 36f : 42f;
                Put(referenceCare[i], homePresentation ?
                    new Rect((cell.width - iconSize) / 2f, careLabels ? 4f : (cell.height - iconSize) / 2f, iconSize, iconSize) :
                    new Rect(4, 20, 24, 24)); careIcons[i].enabled = false;
                float navIcon = homePresentation ? 36f : 20f;
                Put(referenceNav[i], new Rect((l.NavigationButton(i).width - navIcon) / 2,
                    4f, navIcon, homePresentation ? 36f : navIcon));
            }
            Put(modalScrim!, new Rect(0f, 0f, l.Width, Mathf.Max(l.Height, logicalHeight)));
            Put(carePanel!, l.CareSheet); Put(morePanel!, l.MoreSheet);
            Put(careTitle!, homePresentation ? new Rect(8f, l.CareLauncher.y - l.HomeCareTitleHeight, l.Width - 16f, l.HomeCareTitleHeight) : l.SheetTitle(true));
            careTitle!.alignment = homePresentation ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            if (homePresentation) Scale(careTitle, 18);
            Put(moreTitle!, l.SheetTitle(false));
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

        private void ApplyReferenceSkin()
        {
            UiMvpVisual.Surface(profileFrame!);
            foreach (Image image in needCards) UiMvpVisual.Surface(image);
            UiMvpVisual.Surface(routes[0].GetComponent<Image>(), "skin-gold");
            routes[0].GetComponentInChildren<Text>().color = new Color32(66, 36, 0, 255);
            UiMvpVisual.Surface(routes[1].GetComponent<Image>(), "skin-arena");
            UiMvpVisual.Surface(routes[2].GetComponent<Image>(), "skin-orange");
            UiMvpVisual.Surface(routes[3].GetComponent<Image>(), "skin-purple");
            UiMvpVisual.Surface(moreLauncher!.GetComponent<Image>(), "skin-purple");
            UiMvpVisual.Surface(care[3].GetComponent<Image>(), "skin-purple");
            string[] needNames = { "need-food", "need-energy", "need-mood" };
            string[] careNames = { "care-food", "care-play", "care-wash", "care-rest" };
            string[] navNames = { "nav-home", "nav-adventures", "nav-games", "nav-friends" };
            for (int i = 0; i < 3; i++) referenceNeeds[i] = UiMvpVisual.Icon(canvas!.transform, needNames[i], new Vector2(16, 16));
            for (int i = 0; i < 4; i++)
            {
                referenceCare[i] = UiMvpVisual.Icon(care[i].transform, careNames[i], new Vector2(24, 24));
                referenceNav[i] = UiMvpVisual.Icon(navigation[i].transform, navNames[i], new Vector2(20, 20));
                UiMvpVisual.Surface(navigation[i].GetComponent<Image>(), "skin-nav");
            }
            // Needs belong below every modal's input-blocking scrim.
            foreach (Image image in referenceNeeds) image.transform.SetSiblingIndex(modalScrim!.transform.GetSiblingIndex());
        }

        private void CyclePanelFocus()
        {
            if (EventSystem.current == null) return;
            Button[] choices = openPanel == HeadquartersG3Panel.Profile ?
                new[] { profileClose!, profiles[0], profiles[1], normalText!, largeText! } :
                openPanel == HeadquartersG3Panel.More ? new[] { moreClose!, routes[2], routes[3] } :
                new[] { careClose!, care[0], care[1], care[2], care[3] };
            int index = Array.FindIndex(choices, x => x.gameObject == EventSystem.current.currentSelectedGameObject);
            int delta = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1;
            for (int count = 0; count < choices.Length; count++)
            {
                index = (index + delta + choices.Length) % choices.Length;
                if (!choices[index].IsInteractable()) continue;
                EventSystem.current.SetSelectedGameObject(choices[index].gameObject); break;
            }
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
            UiMvpVisual.Surface(child.GetComponent<Image>());
            Button button = child.GetComponent<Button>();
            Text text = Label("Label", child.transform, font, 18, TextAnchor.MiddleCenter);
            text.text = label; text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(4f, 0f); text.rectTransform.offsetMax = new Vector2(-4f, 0f);
            return button;
        }
        private void Put(Component target, Rect rect)
        {
            var transform = (RectTransform)target.transform;
            transform.anchorMin = new Vector2(0f, 1f); transform.anchorMax = new Vector2(0f, 1f);
            transform.pivot = new Vector2(0f, 1f);
            transform.anchoredPosition = new Vector2(rect.x + (target.transform.parent == canvas?.transform ? viewportLeft : 0), -rect.y);
            transform.sizeDelta = new Vector2(rect.width, rect.height);
        }

        private float RequiredRouteHeight33(HeadquartersG3Layout layout, int first, float safeFraction)
        {
            if (!homePresentation) return 0f;
            float height = 0f;
            for (int i = first; i < first + 2; i++)
            {
                Rect cell = i < 2 ? layout.Route(i) : layout.MoreButton(i - 2);
                Text caption = routes[i].GetComponentInChildren<Text>(true);
                float contentWidth = first == 0 && textScale > 1.25f ? cell.width - 8f : cell.width * .85f;
                height = Mathf.Max(height, Mathf.Ceil(MeasuredTextHeight(caption, contentWidth) / safeFraction) + 2f);
            }
            return height;
        }

        private void LayoutHomeRouteLabels(HeadquartersG3Layout layout)
        {
            if (!homePresentation) return;
            for (int i = 0; i < routes.Length; i++)
            {
                Text caption = routes[i].GetComponentInChildren<Text>(true);
                Rect cell = i < 2 ? layout.Route(i) : layout.MoreButton(i - 2);
                float inset = i < 2 && textScale > 1.25f ? 4f : cell.width * (i == 1 ? .06f : .075f); // Actual curved-face glyph guard remains authoritative.
                float iconReserve = i == 1 ? 28f : i == 0 ? 34f : 32f;
                float withIconWidth = cell.width - inset * 2f - iconReserve;
                bool fits = textScale <= 1.25f && HomeShape27TextTracking.PreferredWidth(caption) <= withIconWidth;
                homeRouteIconVisible[i] = fits;
                caption.horizontalOverflow = i == 1 && textScale <= 1.25f
                    ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap;
                HomeShape27TextTracking.PrepareLettering(caption, -.015f);
                Put(caption, new Rect(inset + (fits ? iconReserve : 0f), 0f,
                    fits ? withIconWidth : cell.width - inset * 2f, cell.height));
            }
        }

        private void LayoutNavigationLabels(HeadquartersG3Layout layout)
        {
            string[] words = { "Дом", "Приключения", "Игры", "Друзья" };
            for (int index = 0; index < navigation.Length; index++)
            {
                Text label = navigation[index].GetComponentInChildren<Text>(true);
                Rect cell = layout.NavigationButton(index);
                label.text = words[index];
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.verticalOverflow = VerticalWrapMode.Truncate;
                float inset = NavigationCaptionInset38;
                if (homePresentation && index == 1)
                    HomeShape27TextTracking.Prepare(label, cell.width - 2f * inset, false);
                else if (index == 1 && label.preferredWidth > cell.width - 4)
                    label.text = "Приклю\nчения";
                Put(label, new Rect(inset, NavigationCaptionTopInset, cell.width - 2f * inset,
                    cell.height - NavigationCaptionTopInset - NavigationCaptionBottomInset));
            }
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
                bool expectedCaption = label.text == expected[index] ||
                    (!homePresentation && index == 1 && label.text == "Приклю\nчения");
                if (!expectedCaption ||
                    label.fontSize != Mathf.RoundToInt((homePresentation ? 12f : 14f) * textScale) ||
                    HomeShape27TextTracking.PreferredWidth(label) > label.rectTransform.rect.width + 1f ||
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
            if (status == null || !status.gameObject.activeSelf || reviewWarning == null || !reviewWarning.gameObject.activeSelf) return true;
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

        private static float MeasuredTextHeight(Text text, float width)
        {
            var settings = text.GetGenerationSettings(new Vector2(Mathf.Max(1f, width), 0f));
            return text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / text.pixelsPerUnit;
        }

        private void PrepareHomeNeedTracking(HeadquartersG3Layout layout)
        {
            if (!homePresentation) return;
            for (int i = 0; i < needs.Length; i++)
            {
                HomeShape27TextTracking.PrepareLettering(needs[i], 0f);
                needs[i].horizontalOverflow = HorizontalWrapMode.Wrap;
            }
        }

        private bool HomeNeedSideBySide(HeadquartersG3Layout layout, int index)
        {
            if (!homePresentation) return false;
            // Keep a common row layout; whole words use the full card width when any label needs it.
            for (int i = 0; i < needs.Length; i++)
                if (needs[i].preferredWidth > layout.NeedPanel(i).width - HomeNeedTextLeft - 6f) return false;
            return true;
        }

        private float RequiredNeedHeight(HeadquartersG3Layout layout)
        {
            float height = layout.NeedPanel(0).height;
            for (int i = 0; i < needs.Length; i++)
            {
                bool side = homePresentation && HomeNeedSideBySide(layout, i);
                float width = layout.NeedPanel(i).width - (side ? HomeNeedTextLeft + 6f : homePresentation ? 8f : 16f);
                height = Mathf.Max(height, Mathf.Ceil(MeasuredTextHeight(needs[i], width)) + (side ? 22f : homePresentation ? HomeNeedIconSize + 16f : 32f));
            }
            return height;
        }

        private static Vector2 HomeProfileInk34(Text text, float width, float height)
        {
            var settings = text.GetGenerationSettings(new Vector2(width, height));
            settings.pivot = new Vector2(0f, 1f);
            settings.textAnchor = TextAnchor.MiddleLeft;
            TextGenerator generator = text.cachedTextGeneratorForLayout;
            if (!generator.Populate(text.text, settings) || text.pixelsPerUnit <= 0f)
                return new Vector2(0f, height);
            float top = float.PositiveInfinity, bottom = float.NegativeInfinity;
            var vertices = generator.verts;
            for (int quad = 0; quad + 3 < vertices.Count; quad += 4)
            {
                Vector3 a = vertices[quad].position, b = vertices[quad + 1].position, c = vertices[quad + 2].position;
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < .00000001f) continue;
                for (int corner = 0; corner < 4; corner++)
                {
                    float down = -vertices[quad + corner].position.y / text.pixelsPerUnit;
                    top = Mathf.Min(top, down); bottom = Mathf.Max(bottom, down);
                }
            }
            return float.IsInfinity(top) ? new Vector2(0f, height) : new Vector2(top, bottom);
        }

        private static float HeaderInkWidthScale02(string role)
        {
            switch (role)
            {
                case "name": return 99f / 96f;
                case "level": return 86f / 83f;
                case "team": return 94f / 92f;
                case "parents": return 114f / 108f;
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
        }
        private static Vector2 HeaderInkBearing02(string role)
        {
            switch (role)
            {
                case "name": return new Vector2(1f, -1f);
                case "level": return new Vector2(3f, -1f);
                case "team": return new Vector2(2f, -1f);
                case "parents": return new Vector2(1f, -2f);
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
        }

        private void ConfigureHeaderTypography02(HeadquartersG3Layout layout)
        {
            Font face = homeCompactTypeface ?? Resources.Load<Font>("UiPolish28Home/Fonts/RobotoCondensed-600");
            if (face == null) throw new InvalidOperationException("Header02 exact existing600 typeface is missing.");
            void Set(Text label, string role, int sourceFontTimes4, int sourceLineTimes4)
            {
                // A fixed reference-pixel unit preserves fractional base sizes at any safe width.
                // This scale never depends on whether a word fits;150% multiplies font size only.
                label.font = face; label.fontStyle = FontStyle.Normal;
                label.fontSize = Mathf.RoundToInt(sourceFontTimes4 * textScale);
                label.lineSpacing = face.lineHeight > 0 && face.fontSize > 0
                    ? sourceLineTimes4 * textScale / label.fontSize * face.fontSize / face.lineHeight : 1f;
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.color = new Color32(245, 247, 255, 255);
                float unit = layout.HeaderTextUnitScale02;
                label.rectTransform.localScale = new Vector3(unit * HeaderInkWidthScale02(role), unit, unit);
                Shadow? shadow = null;
                foreach (Shadow effect in label.GetComponents<Shadow>())
                    if (effect.GetType() == typeof(Shadow)) { shadow = effect; break; }
                if (shadow == null) shadow = label.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color32(0, 22, 51, 204);
                shadow.effectDistance = new Vector2(0f, -6f); shadow.useGraphicAlpha = true;
            }
            Set(profileTitle!, "name", 108, 136); Set(boundary!, "level", 72, 96);
            Set(team!, "team", 102, 132); Set(profileOptions!.GetComponentInChildren<Text>(true), "parents", 96, 128);
        }
        private Vector2 HeaderPreferredSize02(Text label, HeadquartersG3Layout layout, string role)
        {
            float unit = layout.HeaderTextUnitScale02;
            float horizontalUnit = unit * HeaderInkWidthScale02(role);
            Rect reference = layout.HeaderTextRect02(role);
            float width = reference.width;
            if (textScale > 1.25f || label.preferredWidth * horizontalUnit > width + .1f)
            {
                width = Mathf.Max(width, label.preferredWidth * horizontalUnit);
                if (role == "name") width = Mathf.Min(width, Mathf.Max(reference.width,
                    layout.Width * .58f - reference.x - 42f * layout.HeaderReferenceScale02));
            }
            return new Vector2(width, MeasuredTextHeight(label, width / horizontalUnit) * unit);
        }
        private void PutHeaderText02(Text label, string role, Rect absolute, Rect parent, HeadquartersG3Layout layout)
        {
            float unit = layout.HeaderTextUnitScale02;
            float horizontalUnit = unit * HeaderInkWidthScale02(role);
            Vector2 bearing = HeaderInkBearing02(role) * layout.HeaderReferenceScale02;
            bool canvasChild = label.transform.parent == canvas!.transform;
            // Fixed reference-ink calibration, independent of available width/text scale.
            // Keep the declared physical text rectangle width; preferred measurement uses
            // the same horizontal unit so calibrated glyphs cannot escape via stale bounds.
            Put(label, new Rect(absolute.x + bearing.x - (canvasChild ? 0f : parent.x),
                absolute.y + bearing.y - (canvasChild ? 0f : parent.y), absolute.width / horizontalUnit, absolute.height / unit));
            label.rectTransform.localScale = new Vector3(horizontalUnit, unit, unit);
            label.alignment = TextAnchor.MiddleLeft;
        }
        private void PutHeaderAsset02(Image image, Rect absolute, Rect parent)
        {
            Put(image, new Rect(absolute.position - parent.position, absolute.size));
            image.preserveAspect = true; image.raycastTarget = false;
        }
        public Rect HeaderPaintRect02(string role) => CurrentLayout.HeaderPaintRect02(role);
        public float HeaderInkHeight02(string role)
        {
            Text text = role == "name" ? profileTitle! : role == "level" ? boundary! :
                role == "team" ? team! : profileOptions!.GetComponentInChildren<Text>(true);
            Vector2 ink = HomeProfileInk34(text, text.rectTransform.rect.width, text.rectTransform.rect.height);
            return Mathf.Max(0f, ink.y - ink.x) * CurrentLayout.HeaderTextUnitScale02;
        }
        private float HomeHeaderContentBottom34(HeadquartersG3Layout layout) => layout.HeaderBottom02;
        private void LayoutHomeHeader02(HeadquartersG3Layout layout)
        {
            homeLogo!.gameObject.SetActive(homePresentation && headerReferenceAssets02Ready && homeLogo.sprite != null);
            if (homePresentation) Put(homeLogo, layout.HomeLogo);
            Put(teamButton!, layout.Team);
            if (!homePresentation) { Put(team!, layout.Team); return; }
            PutHeaderText02(team!, "team", layout.HeaderTextRect02("team"), layout.Team, layout);
            string[] roles = { "team-portrait-back", "team-portrait-middle", "team-portrait-front" };
            for (int i = 0; i < teamPortraits.Length; i++)
            {
                teamPortraits[i].gameObject.SetActive(headerReferenceAssets02Ready);
                PutHeaderAsset02(teamPortraits[i], layout.HeaderAssetRect02(roles[i]), layout.Team);
            }
            homeTeamPeople02!.gameObject.SetActive(headerReferenceAssets02Ready);
            homeParentsLock02!.gameObject.SetActive(headerReferenceAssets02Ready);
            homeNamePencil02!.gameObject.SetActive(headerReferenceAssets02Ready);
            PutHeaderAsset02(homeTeamPeople02, layout.HeaderAssetRect02("team-people"), layout.Team);
            PutHeaderAsset02(homeParentsLock02, layout.HeaderAssetRect02("parents-lock"), layout.ProfileOptions);
            PutHeaderAsset02(homeNamePencil02, layout.HeaderAssetRect02("pencil"), layout.Profile);
        }
        private float RequiredProfileHeight(HeadquartersG3Layout layout) => layout.Profile.height;

        private float RequiredCareHeight(HeadquartersG3Layout layout)
        {
            if (!homePresentation || !layout.CareLabels) return layout.CareLauncher.height;
            float height = 56f;
            string[] captions = { "Накормить", "Поиграть", "Умыться", "Отдых" };
            for (int i = 0; i < care.Length; i++)
            {
                Text caption = care[i].GetComponentInChildren<Text>(true);
                caption.text = captions[i];
                Scale(caption, 12);
                height = Mathf.Max(height, Mathf.Ceil(MeasuredTextHeight(caption, layout.CareButton(i).width - 4f)) + 54f);
            }
            return height;
        }

        private bool MeasuredRowsNeedLayout(HeadquartersG3Layout layout)
        {
            if (homePresentation)
                for (int i = 0; i < needs.Length; i++)
                {
                    if (Mathf.Abs(referenceNeeds[i].rectTransform.rect.width -
                        HomeNeedIconSize * (96f / 56f)) > .01f) return true;
                    float requiredWidth = layout.NeedPanel(i).width - (HomeNeedSideBySide(layout, i) ? HomeNeedTextLeft + 6f : 8f);
                    if (Mathf.Abs(needs[i].rectTransform.rect.width - requiredWidth) > .1f) return true;
                }
            if (homePresentation && !layout.MatchesHeaderText02(
                HeaderPreferredSize02(profileTitle!, layout, "name"), HeaderPreferredSize02(boundary!, layout, "level"),
                HeaderPreferredSize02(team!, layout, "team"),
                HeaderPreferredSize02(profileOptions!.GetComponentInChildren<Text>(true), layout, "parents"))) return true;
            return RequiredNeedHeight(layout) > layout.NeedPanel(0).height ||
                RequiredProfileHeight(layout) > layout.Profile.height ||
                RequiredCareHeight(layout) > layout.CareLauncher.height;
        }

        private void LayoutProfileText(HeadquartersG3Layout layout)
        {
            profileAvatar!.gameObject.SetActive(homePresentation && headerReferenceAssets02Ready);
            if (!homePresentation)
            {
                Put(profileTitle!, new Rect(6f, 0f, layout.Profile.width - 12f, textScale > 1.25f ? 52f : 32f));
                Put(boundary!, new Rect(6f, 32f, layout.Profile.width - 12f, 20f));
                return;
            }
            PutHeaderAsset02(profileAvatar!, layout.HeaderAssetRect02("portrait-main"), layout.Profile);
            if (profileAvatar.TryGetComponent(out Outline oldRing)) oldRing.enabled = !headerReferenceAssets02Ready;
            PutHeaderText02(profileTitle!, "name", layout.HeaderTextRect02("name"), layout.Profile, layout);
            PutHeaderText02(boundary!, "level", layout.HeaderTextRect02("level"), layout.Profile, layout);
        }

        private bool LayoutHomeFeedback(HeadquartersG3Layout layout)
        {
            bool visible = status!.gameObject.activeSelf || reaction!.gameObject.activeSelf;
            homeFeedbackPanel!.gameObject.SetActive(visible);
            if (!visible) { PlaceHeroPreview(layout.Silhouette); return true; }
            const float horizontalInset = 12f, verticalInset = 10f, lineGap = 2f;
            bool reactionOnly = !status.gameObject.activeSelf && reaction!.gameObject.activeSelf;
            float width = reactionOnly ? Mathf.Min(layout.Width - 32f, Mathf.Max(160f, reaction!.preferredWidth + horizontalInset * 2f)) : layout.Width - 16f;
            float textWidth = width - horizontalInset * 2f;
            float statusHeight = status.gameObject.activeSelf ? Mathf.Ceil(MeasuredTextHeight(status, textWidth)) : 0f;
            float reactionHeight = reaction!.gameObject.activeSelf ? Mathf.Ceil(MeasuredTextHeight(reaction, textWidth)) : 0f;
            float gap = statusHeight > 0f && reactionHeight > 0f ? lineGap : 0f;
            float wanted = Mathf.Max(textScale > 1.25f ? 48f : 34f,
                statusHeight + reactionHeight + gap + verticalInset * 2f);
            bool actionVisible = reveal!.gameObject.activeSelf || retry!.gameObject.activeSelf;
            float bottom = layout.Hero.yMax - (actionVisible ? 54f : 0f);
            float height = Mathf.Min(wanted, Mathf.Max(0f, bottom - layout.Hero.y));
            var panel = new Rect((layout.Width - width) * .5f, bottom - height, width, height);
            Put(homeFeedbackPanel, panel);
            float availableText = Mathf.Max(0f, height - verticalInset * 2f);
            float statusAllocated = Mathf.Min(statusHeight, availableText);
            Put(status, new Rect(panel.x + horizontalInset, panel.y + verticalInset, textWidth, statusAllocated));
            Put(reaction, new Rect(panel.x + horizontalInset, panel.y + verticalInset + statusAllocated + gap,
                textWidth, Mathf.Min(reactionHeight, Mathf.Max(0f, availableText - statusAllocated - gap))));
            // Oversized state copy still fails the existing readable-text guard; never elide or shrink it.
            float portraitHeight = Mathf.Max(8f, panel.y - layout.Hero.y - 6f);
            PlaceHeroPreview(new Rect(layout.Hero.x, layout.Hero.y, layout.Hero.width, portraitHeight));
            return wanted <= height;
        }

        private void PlaceHeroPreview(Rect available)
        {
            Rect heroPreview = available;
            if (homePresentation)
            {
                // Contain the actual accepted full-body mesh; the camera fit supplies its own margin.
                const float containedScale = 1f;
                heroPreview = new Rect(heroPreview.x + heroPreview.width * (1f - containedScale) * .5f,
                    heroPreview.y + heroPreview.height * (1f - containedScale) * .5f,
                    heroPreview.width * containedScale, heroPreview.height * containedScale);
            }
            Put(silhouette!, heroPreview);
            // R1 return can briefly show the fallback; its proportional footer must fit the same scaled font.
            Text temporaryDisclosure = silhouette!.GetComponentInChildren<Text>(true);
            RectTransform disclosureRect = temporaryDisclosure.rectTransform;
            float disclosureBaseHeight = heroPreview.height * (disclosureRect.anchorMax.y - disclosureRect.anchorMin.y);
            float disclosureTextHeight = MeasuredTextHeight(temporaryDisclosure, heroPreview.width);
            disclosureRect.offsetMax = new Vector2(disclosureRect.offsetMax.x,
                homePresentation && disclosureTextHeight > disclosureBaseHeight + 1f ?
                    Mathf.Ceil(disclosureTextHeight) + 2f - disclosureBaseHeight : 0f);
            // Keep the temporary disclosure below its geometric stand-in even in a short feedback-heavy slot.
            Transform temporaryBody = silhouette.transform.Find("TemporaryBody");
            if (temporaryBody != null)
            {
                var bodyRect = (RectTransform)temporaryBody;
                float footerTop = disclosureBaseHeight + disclosureRect.offsetMax.y;
                float shift = Mathf.Max(0f, footerTop + 2f - heroPreview.height * bodyRect.anchorMin.y);
                float maximumShift = Mathf.Max(0f, heroPreview.height * (bodyRect.anchorMax.y - bodyRect.anchorMin.y) - 1f);
                bodyRect.offsetMin = new Vector2(bodyRect.offsetMin.x, homePresentation ? Mathf.Min(shift, maximumShift) : 0f);
            }
            Put(neutralPreview!, heroPreview);
            neutralPreview.NotifyRectChanged();
        }

        private void PutMeasuredStatus(HeadquartersG3Layout layout, Rect preferred)
        {
            Put(status!, preferred);
            if (!status!.gameObject.activeSelf || string.IsNullOrEmpty(status.text)) return;
            Canvas.ForceUpdateCanvases();
            float required = Mathf.Ceil(status.preferredHeight) + 2f;
            if (required <= preferred.height) return;
            // Grow upwards inside the feedback area; keep its lower edge clear of reaction/retry.
            float available = Mathf.Max(preferred.height, preferred.yMax - (layout.Hero.y + 42f));
            float height = Mathf.Min(required, available);
            Put(status, new Rect(preferred.x, preferred.yMax - height, preferred.width, height));
            // VisibleTextFits remains authoritative when even the bounded area is insufficient.
        }

        private bool VisibleTextFits()
        {
            if (canvas == null) return false;
            Canvas.ForceUpdateCanvases();
            foreach (Text text in canvas.GetComponentsInChildren<Text>(false))
            {
                if (text == reviewWarning || string.IsNullOrEmpty(text.text)) continue;
                if (homePresentation && textScale <= 1.25f && text.transform.parent == routes[1].transform &&
                    HomeShape27TextTracking.PreferredWidth(text) > text.rectTransform.rect.width + 1f)
                { Debug.LogWarning("MVP_UI_HOME36_ARENA_WIDTH_OVERFLOW required=" + HomeShape27TextTracking.PreferredWidth(text) + " available=" + text.rectTransform.rect.width); return false; }
                HomeShape27TextTracking tracking = text.GetComponent<HomeShape27TextTracking>();
                if (tracking != null && !tracking.Fits)
                { Debug.LogWarning("MVP_UI_TEXT_WIDTH_OVERFLOW name=" + text.name + " required=" + HomeShape27TextTracking.PreferredWidth(text) + " available=" + text.rectTransform.rect.width); return false; }
                if (text.preferredHeight > text.rectTransform.rect.height + 1f)
                { Debug.LogWarning("MVP_UI_TEXT_OVERFLOW name=" + text.transform.parent.name + "/" + text.name + " height=" + text.preferredHeight + " available=" + text.rectTransform.rect.height); return false; }
            }
            return true;
        }

        private void FillNeed(int index, int value, int minimum, int maximum)
        {
            float ratio = maximum <= minimum ? 0f :
                Mathf.Clamp01((value - minimum) / (float)(maximum - minimum));
            float width = needTracks[index].rectTransform.sizeDelta.x;
            needFills[index].rectTransform.sizeDelta = new Vector2(width * ratio, 0f);
            homeNeedMeters[index].SetValue(ratio);
        }
    }

    /// <summary>Home36 presentation of the existing normalized need; no state or input ownership.</summary>
    public sealed class HeadquartersHome36Meter : MaskableGraphic
    {
        private float value;
        private Color accent = Color.white;
        public void SetValue(float next)
        {
            next = Mathf.Clamp01(next);
            if (value == next) return;
            value = next; SetVerticesDirty();
        }
        public void SetAccent(Color next)
        {
            if (accent == next) return;
            accent = next; SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); Rect bounds = rectTransform.rect;
            Pill(mesh, bounds, new Color32(6, 23, 47, 255));
            if (value <= 0f) return;
            Rect fill = new Rect(bounds.xMin, bounds.yMin, bounds.width * value, bounds.height);
            Pill(mesh, fill, accent);
            float radius = Mathf.Min(4f, fill.width * .5f);
            if (fill.width <= radius * 2f) return;
            Pill(mesh, new Rect(fill.xMin + radius, fill.yMax - 2f, fill.width - radius * 2f, 1f),
                new Color(1f, 1f, 1f, .20f));
            Pill(mesh, new Rect(fill.xMin + radius, fill.yMin + 1f, fill.width - radius * 2f, 1f),
                new Color(0f, 0f, 0f, .24f));
        }
        private void Pill(VertexHelper mesh, Rect rect, Color tint)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            float radius = Mathf.Min(rect.width, rect.height) * .5f;
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector3(rect.center.x, rect.center.y), tint * color, Vector2.zero);
            const int segments = 8;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 center = new Vector2(corner == 0 || corner == 3 ? rect.xMax - radius : rect.xMin + radius,
                    corner < 2 ? rect.yMax - radius : rect.yMin + radius);
                for (int segment = 0; segment <= segments; segment++)
                {
                    float angle = (corner * 90f + segment * 90f / segments) * Mathf.Deg2Rad;
                    mesh.AddVert(new Vector3(center.x + Mathf.Cos(angle) * radius,
                        center.y + Mathf.Sin(angle) * radius), tint * color, Vector2.zero);
                }
            }
            int count = 4 * (segments + 1);
            for (int i = 0; i < count; i++)
                mesh.AddTriangle(start, start + 1 + (i + 1) % count, start + 1 + i);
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
