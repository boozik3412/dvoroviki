#nullable enable
#if UNITY_EDITOR || DV_OFFLINE_MVP
using System;
using System.IO;
using System.Security;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using Dvoroviki.ActivityDelivery.Client;
using Dvoroviki.Headquarters.Client;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.WalkConsumer.Client
{
    /// <summary>Editor-only visible fixture. It never binds Android permission or real HTTP.</summary>
    [DisallowMultipleComponent]
    public sealed class WalkConsumerDemoRoot : MonoBehaviour
    {
        private Guid fixtureNonce;
        private bool reuseExisting;
        private bool online = true;
        private bool offlineMvp;
        private bool panelOpen;
        private bool paused;
        private bool permissionRequestIssued;
        private bool capabilityProbeFailed;
        private string ownedRoot = string.Empty;
        private string error = string.Empty;
        private float textScale = 1f;
        private HeadquartersB0View? headquarters;
        private WalkConsumerController? controller;
        private WalkFixtureCounterSource? source;
        private WalkFixtureTransport? transport;
        private Canvas? technicalCanvas;
        private RectTransform? panelRect;
        private CanvasScaler? scaler;
        private Text? heading;
        private Text? status;
        private readonly Button[] actions = new Button[6];

        public bool IsReady => controller != null && headquarters != null && technicalCanvas != null;
        public bool PanelOpen => panelOpen;
        public string OwnedRoot => ownedRoot;
        public string VisibleStatus => status == null ? string.Empty : status.text;
        public WalkConsumerController Controller => controller ??
            throw new InvalidOperationException("Synthetic walk composition is unavailable.");
        public WalkFixtureCounterSource Source => source ??
            throw new InvalidOperationException("Synthetic counter is unavailable.");
        public WalkFixtureTransport Transport => transport ??
            throw new InvalidOperationException("Synthetic transport is unavailable.");

        /// <summary>PlayMode fixture only, on an inactive new scene root before Awake.</summary>
        public void SetOwnedFixture(Guid nonce, bool reopen = false)
        {
            if (!Application.isPlaying || gameObject.activeInHierarchy || fixtureNonce != Guid.Empty ||
                nonce == Guid.Empty)
                throw new InvalidOperationException("A fresh inactive Editor fixture root is required.");
            fixtureNonce = nonce;
            reuseExisting = reopen;
        }

        private void Start()
        {
            if (IsReady) return; // The combined route may have composed this exact adapter in Awake.
            try { Compose(); }
            catch (Exception exception)
            {
                error = "Технический маршрут недоступен: " + exception.GetType().Name;
                Debug.LogError("WALK_CONSUMER_INTERNAL_COMPOSITION_FAIL " + exception);
            }
        }

        private void Compose()
        {
            HeadquartersB0View target = GetComponent<HeadquartersB0View>();
            if (target == null || !target.IsComposed)
                throw new InvalidOperationException("Accepted G3 headquarters is not composed.");
            PrepareOwnedComposition();
            BindToHeadquarters(target);
        }

        /// <summary>Reusable ownership/composition seam. No start, finish, sync or permission side effect.</summary>
        public void PrepareOwnedComposition(bool interactiveLocalRoute = false, bool persistentMvp = false)
        {
            if (!Application.isPlaying || (!Application.isEditor && !persistentMvp) || controller != null)
                throw new InvalidOperationException("A fresh Editor walk composition is required.");
            offlineMvp = persistentMvp;
            if (persistentMvp)
            {
                ownedRoot = MvpLocalState.ResolveRoot();
                Directory.CreateDirectory(ownedRoot);
            }
            if (fixtureNonce == Guid.Empty && interactiveLocalRoute && !persistentMvp)
            {
                fixtureNonce = Guid.Parse("00000000-0000-4000-8000-000000004731");
                reuseExisting = Directory.Exists(Path.Combine(Application.temporaryCachePath,
                    "DV-WALK-CONSUMER001-" + fixtureNonce.ToString("N")));
            }
            if (fixtureNonce == Guid.Empty && !persistentMvp)
                throw new InvalidOperationException("Editor fixture nonce was not supplied.");
            if (!persistentMvp) ownedRoot = OwnedRootFor(fixtureNonce, reuseExisting);
            source = new WalkFixtureCounterSource();
            transport = new WalkFixtureTransport();
            var recorder = new MeasuredActivityRecorder(source,
                new MeasuredActivityStore(Path.Combine(ownedRoot, "Measured")));
            controller = new WalkConsumerController(recorder,
                new ActivityDeliveryJournalStore(Path.Combine(ownedRoot,
                    ActivityDeliveryJournalStore.DirectoryName)), transport,
                () => online, 1, () => WalkFixtureData.EventId);
        }

        public void BindToHeadquarters(HeadquartersB0View target)
        {
            if (controller == null || technicalCanvas != null || target == null ||
                target.gameObject != gameObject || !target.IsComposed || target.CurrentProfileSlot != controller.Slot)
                throw new InvalidOperationException("One composed HQ with the persisted walk owner is required.");
            headquarters = target;
            BuildTechnicalCanvas();
            headquarters.BindSyntheticWalkRoute(CanOpen, Open,
                CanSwitchProfile, SelectProfile);
            Refresh();
        }

        private static string OwnedRootFor(Guid nonce, bool reopen)
        {
            string candidate = ValidateOwnedRoot(Path.Combine(Application.temporaryCachePath,
                "DV-WALK-CONSUMER001-" + nonce.ToString("N")));
            if (reopen != Directory.Exists(candidate))
                throw new IOException("The requested synthetic walk fixture root is not fresh/reopenable.");
            Directory.CreateDirectory(candidate);
            return candidate;
        }

        public static string ValidateOwnedRoot(string absoluteRoot)
        {
            if (MvpLocalState.IsMvpRoot(absoluteRoot)) return MvpLocalState.ValidateRoot(absoluteRoot);
            string temporary = Path.GetFullPath(Application.temporaryCachePath);
            if (!Path.IsPathFullyQualified(absoluteRoot)) throw new SecurityException("Absolute fixture root required.");
            string candidate = Path.GetFullPath(absoluteRoot);
            string name = Path.GetFileName(candidate);
            const string prefix = "DV-WALK-CONSUMER001-";
            if (!string.Equals(Path.GetDirectoryName(candidate), temporary, StringComparison.OrdinalIgnoreCase) ||
                !name.StartsWith(prefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(name.Substring(prefix.Length), "N", out Guid nonce) || nonce == Guid.Empty)
                throw new SecurityException("Owned walk fixture escaped temporary cache.");
            DirectoryInfo? cursor = new DirectoryInfo(candidate);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new SecurityException("Walk fixture crosses a reparse point.");
                if (string.Equals(cursor.FullName, temporary,
                    StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Fixture temporary ancestor is missing.");
            return candidate;
        }

        private bool CanSwitchProfile()
        {
            if (panelOpen || controller == null) return false;
            try { return controller.CanSwitchProfile(); }
            catch { return false; } // Corrupt journal never enables a profile switch.
        }

        private bool CanOpen(SyntheticProfileSlot slot)
        {
            if (panelOpen || controller == null || controller.IsBusy) return false;
            try { return controller.Slot == slot || controller.CanSwitchProfile(); }
            catch { return false; }
        }

        private void SelectProfile(SyntheticProfileSlot slot)
        {
            if (controller == null) return;
            try { if (slot != controller.Slot) controller.SelectProfile(slot); error = string.Empty; }
            catch (Exception exception) { error = "Смена профиля заблокирована: " + exception.GetType().Name; }
            Refresh();
        }

        private void Open(SyntheticProfileSlot slot)
        {
            if (controller == null || technicalCanvas == null || panelOpen) return;
            if (slot != controller.Slot)
            {
                if (!CanSwitchProfile()) return;
                controller.SelectProfile(slot);
            }
            panelOpen = true;
            technicalCanvas.gameObject.SetActive(true);
            Refresh(); // Route0 never starts a lease or asks for permission.
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(actions[5].gameObject);
        }

        public void Close()
        {
            panelOpen = false;
            if (technicalCanvas != null) technicalCanvas.gameObject.SetActive(false);
            Refresh();
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        }

        public void SetOnlineForFixture(bool value)
        {
            online = value;
            Refresh();
        }

        public void SetTextScaleForFixture(float value)
        {
            if (value < 1f || value > 1.5f) throw new ArgumentOutOfRangeException(nameof(value));
            textScale = value;
            headquarters?.ConfigureTextScale(value);
            if (heading != null) heading.fontSize = Mathf.RoundToInt(22f * value);
            if (status != null) status.fontSize = Mathf.RoundToInt(18f * value);
            foreach (Button button in actions)
                if (button != null)
                    button.GetComponentInChildren<Text>(true).fontSize = Mathf.RoundToInt(18f * value);
            Refresh();
        }

        public async Task<WalkConsumerState> BeginForFixtureAsync()
        {
            WalkConsumerState result = await Controller.BeginAsync();
            Refresh();
            return result;
        }

        public WalkConsumerState FinishForFixture()
        {
            WalkConsumerState result = Controller.FinishToPending();
            Refresh();
            return result;
        }

        public async Task<WalkConsumerState> SyncForFixtureAsync()
        {
            WalkConsumerState result = await Controller.SyncAsync();
            Refresh();
            return result;
        }

        public void Refresh()
        {
            if (controller == null || status == null) return;
            try
            {
                WalkConsumerState state = controller.Snapshot();
                status.text = state.Boundary + "\n" + state.Text + "\nТЕСТ " + state.Slot +
                    " · " + state.Phase + (online ? " · СВЯЗЬ" : " · ОФЛАЙН") +
                    (permissionRequestIssued && state.Phase == ActivityDeliveryPhase.Empty &&
                     state.Capability == CounterAvailability.PermissionRequired ?
                        "\nРазрешение запрошено · проверьте ещё раз" : string.Empty) +
                    (paused ? "\nФоновая непрерывность ещё не доказана" : string.Empty) +
                    (error.Length == 0 ? string.Empty : "\n" + error);
                actions[0].interactable = state.Phase == ActivityDeliveryPhase.Empty && !state.Busy &&
                    ((state.Capability != CounterAvailability.Ready &&
                      state.Capability != CounterAvailability.UnsupportedPlatform) ||
                     capabilityProbeFailed);
                actions[1].interactable = state.CanStart && !capabilityProbeFailed;
                actions[2].interactable = state.Phase == ActivityDeliveryPhase.Capturing && !state.Busy;
                actions[3].interactable = state.CanFinish;
                actions[4].interactable = state.CanSync;
                actions[5].interactable = true;
            }
            catch (Exception exception)
            {
                status.text = "INTERNAL / SYNTHETIC\nСохранение нельзя прочитать: " +
                    exception.GetType().Name + "\nНаграда не начислена";
                for (int i = 0; i < actions.Length - 1; i++) actions[i].interactable = false;
                actions[5].interactable = true;
            }
            headquarters?.RefreshSyntheticWalkRoute();
        }

        private async void BeginFromButton()
        {
            try
            {
                Task<WalkConsumerState> pending = Controller.BeginAsync();
                Refresh();
                await pending;
                if (offlineMvp && Controller.Snapshot().Phase == ActivityDeliveryPhase.Capturing)
                    Source.EnqueueMeasuredWalk();
                error = string.Empty;
            }
            catch (Exception exception) { error = "Старт не выполнен: " + exception.GetType().Name; }
            finally { Refresh(); }
        }

        private async void SyncFromButton()
        {
            try { await Controller.SyncAsync(); error = string.Empty; }
            catch (Exception exception) { error = "Итог не отправлен: " + exception.GetType().Name; }
            finally { Refresh(); }
        }

        private void ProbeOrRequestPermissionFromButton()
        {
            try
            {
                WalkConsumerState state = Controller.Snapshot();
                if (!actions[0].interactable || state.Phase != ActivityDeliveryPhase.Empty || state.Busy)
                    return;
                CounterAvailability current = Controller.ProbeCapability();
                capabilityProbeFailed = false;
                if (current == CounterAvailability.PermissionRequired && !permissionRequestIssued)
                {
                    permissionRequestIssued = true;
                    Controller.RequestPermission();
                }
                error = string.Empty;
            }
            catch (Exception exception)
            {
                capabilityProbeFailed = true;
                error = "Проверка датчика недоступна: " + exception.GetType().Name;
            }
            finally { Refresh(); }
        }

        private void ReadFromButton()
        {
            try { Controller.ReadSensor(); error = string.Empty; }
            catch (Exception exception) { error = "Показание недоступно: " + exception.GetType().Name; }
            finally { Refresh(); }
        }

        private void FinishFromButton()
        {
            try { Controller.FinishToPending(); error = string.Empty; }
            catch (Exception exception) { error = "Завершение недоступно: " + exception.GetType().Name; }
            finally { Refresh(); }
        }

        private void OnApplicationPause(bool value)
        {
            paused = value;
            Refresh(); // No automatic finish or invented background sample.
        }

        private void BuildTechnicalCanvas()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) throw new InvalidOperationException("Technical fixture font is unavailable.");
            var root = new GameObject("WalkTechnicalCanvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            technicalCanvas = root.GetComponent<Canvas>();
            technicalCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            technicalCanvas.sortingOrder = 30;
            scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(412f, 893f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            var sheet = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            sheet.transform.SetParent(root.transform, false);
            panelRect = sheet.GetComponent<RectTransform>();
            Image background = sheet.GetComponent<Image>();
            background.color = new Color(.02f, .08f, .13f, .98f);
            background.raycastTarget = true;
            heading = Label("Heading", sheet.transform, font, 22, "ГУЛЯТЬ · ТЕХНИЧЕСКИЙ МАРШРУТ",
                new Vector2(.05f, .79f), new Vector2(.95f, .97f));
            if (offlineMvp) heading.text = "ДЕМО-ПРОГУЛКА\nЭто пример, не реальные шаги";
            status = Label("Status", sheet.transform, font, 18, string.Empty,
                new Vector2(.05f, .56f), new Vector2(.95f, .78f));
            string[] labels = { "Разрешить / проверить", "Начать", "Обновить датчик",
                "Завершить", "Повторить синхронизацию", "Назад" };
            for (int i = 0; i < actions.Length; i++)
            {
                float bottom = .47f - i * .075f;
                actions[i] = ActionButton("Action" + i, sheet.transform, font, labels[i],
                    new Vector2(.08f, bottom), new Vector2(.92f, bottom + .068f));
            }
            actions[0].onClick.AddListener(ProbeOrRequestPermissionFromButton);
            actions[1].onClick.AddListener(BeginFromButton);
            actions[2].onClick.AddListener(ReadFromButton);
            actions[3].onClick.AddListener(FinishFromButton);
            actions[4].onClick.AddListener(SyncFromButton);
            actions[5].onClick.AddListener(Close);
            ApplySafeArea();
            root.SetActive(false);
        }

        private void Update()
        {
            if (technicalCanvas != null && panelOpen) ApplySafeArea();
        }

        private void ApplySafeArea()
        {
            if (panelRect == null || Screen.width <= 0 || Screen.height <= 0) return;
            Rect safe = Screen.safeArea;
            panelRect.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            panelRect.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
        }

        private static Text Label(string name, Transform parent, Font font, int size,
            string value, Vector2 minimum, Vector2 maximum)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Text));
            child.transform.SetParent(parent, false);
            RectTransform rect = child.GetComponent<RectTransform>();
            rect.anchorMin = minimum; rect.anchorMax = maximum;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            Text text = child.GetComponent<Text>();
            text.font = font; text.fontSize = size; text.text = value;
            text.alignment = TextAnchor.MiddleCenter; text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private static Button ActionButton(string name, Transform parent, Font font,
            string label, Vector2 minimum, Vector2 maximum)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            child.transform.SetParent(parent, false);
            RectTransform rect = child.GetComponent<RectTransform>();
            rect.anchorMin = minimum; rect.anchorMax = maximum;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            Image image = child.GetComponent<Image>();
            image.color = new Color(.08f, .23f, .34f, 1f);
            var button = child.GetComponent<Button>();
            _ = Label("Label", child.transform, font, 18, label, Vector2.zero, Vector2.one);
            child.AddComponent<HeadquartersAccessibleName>().Name = label;
            return button;
        }
    }
}
#endif
