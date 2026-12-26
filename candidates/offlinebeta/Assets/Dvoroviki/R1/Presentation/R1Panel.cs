#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>Native Unity routes. All network state comes from canonical typed replies.</summary>
    public sealed partial class R1Panel : MonoBehaviour
    {
        private Canvas? canvas;
        private RectTransform? safeRoot, content;
        private ScrollRect? scroll;
        private Text? heading, notice;
        private Button? back;
        private Font? font;
        private Action? closed;
        private string legacyRoot = string.Empty, storageRoot = string.Empty, slot = "A";
        private float scale = 1;
        private R1LocalProfile? local;
        private R1Catalogue? catalogue;
        private WireCodec? codec;
        private R1HttpApi? api;
        private R1Credentials? credentials;
        private IDeviceProof? signer;
        private ProfileState? profile;
        private Capabilities? capabilities;
        private CancellationTokenSource lifetime = new CancellationTokenSource();
        private R1MatchConnection? match;
        private bool busy;
        private long socialViewGeneration;
        private string page = "menu";
        private readonly R1OperationFeedback feedbackState = new R1OperationFeedback();
        private string feedback { get => feedbackState.ForPage(page); set => feedbackState.Information(page, value); }
        private Rect previousSafe;
        private Vector2Int previousSize;
        private readonly List<Button> visibleButtons = new List<Button>();
        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;
        public bool Busy => busy;
        public string CurrentPage => page;
        public ProfileState? ServerProfile => profile;
        public R1MatchConnection? Match => match;
        public R1Catalogue Catalogue => catalogue ?? throw new InvalidOperationException("Catalogue not loaded.");
        public void Configure(string oldMvpRoot, string r1Root, Action onClosed)
        {
            legacyRoot = oldMvpRoot; storageRoot = r1Root; closed = onClosed;
            catalogue = R1Catalogue.Load(relative =>
            {
                string path = relative == "README.md" ? "R1ContentRaw/README" : "R1Content/" + relative.Substring(0, relative.Length - 5);
                TextAsset asset = Resources.Load<TextAsset>(path) ?? throw new InvalidDataException("Pinned content asset missing.");
                return asset.bytes;
            });
            codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            BuildCanvas(); canvas!.gameObject.SetActive(false);
        }
        public void Open(string destination, string profileSlot, float textScale)
        {
            if (busy || match != null && slot != profileSlot) return;
            if (walk?.IsRecording == true && slot != profileSlot) throw new InvalidOperationException("Finish the current carrier's measured interval first.");
            scale = Mathf.Clamp(textScale, 1f, 1.5f);
            if (local == null || slot != profileSlot)
            {
                if(local!=null && slot!=profileSlot)StopInternalChannel();
                walk?.Dispose(); walk = null; e02 = null; join = null; gearHero = string.Empty;
                story = null; presentation = null; puzzle = null; ticket = null; presented.Clear(); route.Clear(); edges.Clear(); sequence.Clear();
                feedbackState.ResetContext(); LastErrorCode = string.Empty; // Never carry another local profile's operation notice.
                credentials?.Dispose(); credentials = null; signer?.Dispose(); signer = null; profile = null;
                slot = profileSlot; local = new R1LocalProfile(storageRoot, slot);
                if (LocalServerAvailable && codec != null)
                {
                    api ??= CreateCurrentApi();
                    credentials = local.RestoreSession(api.Endpoint);
                    if (credentials != null) profile = local.CachedProfile;
                }
            }
            canvas!.gameObject.SetActive(true); Layout(); Show(destination);
            if (profile == null && local?.CachedProfileRequiresRefresh == true)
            {
                feedback = "Сетевая копия профиля требует обновления. Обнови вход в «Профиль и сохранения». Локальные занятия и ожидающие результаты сохранены.";
                PublishFeedback();
            }
        }
        public void Close()
        {
            if (busy) return;
            if (match != null && !match.Projection.IsTerminal)
            {
                Begin("Выйти из сетевой игры?");
                Paragraph("Матч и часы продолжаются на сервере. Можно остаться или подтвердить выход.");
                ActionButton("StayInMatch", "Продолжить игру", () => Show("match"));
                ActionButton("ConfirmLeaveMatch", "Подтвердить выход", () => Run(async () =>
                { await SendMatchAction("cancel", new Empty()); await match.DisconnectAsync(); match.Dispose(); match = null; Hide(); })); return;
            }
            if (match != null) { Run(async () => { await match.DisconnectAsync(); match.Dispose(); match = null; Hide(); }); return; }
            Hide();
        }
        private void Hide() { socialViewGeneration++; canvas!.gameObject.SetActive(false); personalAnswer = string.Empty; closed?.Invoke(); }
        private void Update()
        {
            TickInternalChannel();
            TickMeasuredWalk();
            if (!IsOpen) return;
            if (Screen.safeArea != previousSafe || Screen.width != previousSize.x || Screen.height != previousSize.y) Layout();
            if (!busy && UnityEngine.Input.GetKeyDown(KeyCode.Escape)) BackFromContent();
            if (UnityEngine.Input.GetKeyDown(KeyCode.Tab) && EventSystem.current != null && visibleButtons.Count > 0)
            {
                int index = visibleButtons.FindIndex(x => x.gameObject == EventSystem.current.currentSelectedGameObject);
                for (int i = 0; i < visibleButtons.Count; i++)
                {
                    index = (index + (UnityEngine.Input.GetKey(KeyCode.LeftShift) ? -1 : 1) + visibleButtons.Count) % visibleButtons.Count;
                    Button target = visibleButtons[index]; if (!target.IsInteractable()) continue;
                    EventSystem.current.SetSelectedGameObject(target.gameObject); Reveal(target.transform); break;
                }
            }
            if (match != null)
            {
                bool changed = false;
                while (match.TryTake(out MatchUpdate? update))
                {
                    changed = true;
                    RouteMatchUpdate(update!);
                }
                if (changed && page == "match")
                {
                    MatchSnapshot? state = match.Projection.Current;
                    string structure = state == null ? "" : state.revision + ":" + state.state + ":" + match.Connected + ":" + match.CommandPending + ":" + feedback;
                    if (structure != matchStructure) { ShowMatch(); matchStructure = structure; }
                    else if (state?.chalk != null && matchClock != null) matchClock.text = "Часы сервера: " + string.Join(" / ", state.chalk.clocks_ms.Select(x => x / 1000 + " с"));
                }
            }
        }
        private async void Run(Func<Task> action)
        {
            if (busy) return;
            LastErrorCode = string.Empty;
            long runGeneration = channelFlow.Generation;
            string operationPage = page; long operation = feedbackState.Begin(operationPage);
            activeUiOperation = operation; activeRunMatchScope = null;
            busy = true; PublishPending(); SetInteractable(false);
            try { await action(); if (!channelFlow.IsCurrent(runGeneration)) return; feedbackState.Confirmed(operation, operationPage, R1OperationFeedback.RelevantPending(operationPage, e02?.HasPending == true, join?.HasPending == true, match?.CommandPending == true)); }
            catch (Exception) when (!channelFlow.IsCurrent(runGeneration)) { /* Old completion cannot replace the current profile/notice. */ }
            catch (SocialContextExpiredException) { /* Stale social continuation: no notice on the replacement view. */ }
            catch (OperationCanceledException) { feedbackState.Error(page, "Действие остановлено. Сохранения не удалены."); }
            catch (ChannelFault error)
            {
                if(internalChannel!=null)ContinueLocalAfterChannelLoss37(ConnectionFailure(error).Code);
                else { LastErrorCode=error.Code;feedbackState.Error(page,R1ApiException.UserMessage(error.Code));if(IsOpen)PublishFeedback(); }
            }
            catch (R1ApiException error)
            {
                if (internalChannel!=null && (error.Code=="session_expired" || error.Code=="session_revoked" || error.Code=="reauthentication_required" || IsOfflineChannelFailure37(error.Code)))
                {
                    ContinueLocalAfterChannelLoss37(error.Code);
                }
                else if (activeRunMatchScope != null)
                { if (CurrentNotice(activeRunMatchScope) && feedbackState.ErrorForOperation(activeRunMatchScope.Operation, activeRunMatchScope.Page, error.Message) && page == activeRunMatchScope.Page) LastErrorCode = error.Code; }
                else { LastErrorCode = error.Code; feedbackState.Error(page, error.Message); }
            }
            catch (ArgumentException error) when (error.ParamName == "automatics_threshold") { LastErrorCode = "program_threshold_invalid"; feedbackState.Error(page, R1AutomaticsProgram.ThresholdMessage); }
            catch (Exception error)
            {
                feedbackState.Error(page, error is PlatformNotSupportedException ? "Защищённый вход этой платформы ещё не подключён. Локальная игра сохранена." :
                    "Не удалось завершить действие. Исходные данные сохранены. Попробуй повторить.");
                Debug.LogWarning("R1_ACTION_REFUSED type=" + error.GetType().Name); // Never exception text/payload/credentials.
                LastErrorCode = error.GetType().Name;
            }
            finally { if (channelFlow.IsCurrent(runGeneration) && activeUiOperation==operation) { activeUiOperation = 0; activeRunMatchScope = null; busy = false; if (IsOpen) { if (join != null && page == "network") ShowNetwork(); PublishFeedback(); SetInteractable(true); } } }
        }
        private void SetInteractable(bool value)
        { if (back != null) back.interactable = value; foreach (Button button in visibleButtons) if (button != null) button.interactable = value; if (internalCancel != null) internalCancel.interactable = true; }
        private void Show(string destination)
        {
#if DV_OFFLINE_NARROW_BETA
            if (destination != "stories" && destination != "puzzles" && destination != "games") destination = "menu";
#endif
            personalAnswer = string.Empty; page = destination;
            switch (destination)
            {
                case "stories": ShowStories(); break;
                case "puzzles": ShowPuzzles(); break;
                case "team": ShowTeam(); break;
                case "network": ShowNetwork(); break;
                case "games": ShowC08Games(); break;
                case "walk-gate": ShowC08WalkGate(); break;
                case "match": ShowMatch(); break;
                case "nearby": ShowNearbyStart(); break;
                case "expeditions": ShowExpeditions(); break;
                case "social": ShowSocial(); break;
                case "account": ShowAccount(); break;
                default: ShowMenu(); break;
            }
        }
        private void ShowMenu()
        {
            page = "menu"; Begin("Дворовики · профиль " + (slot == "A" ? "А" : "Б"));
#if DV_OFFLINE_NARROW_BETA
            Paragraph("Это отдельная закрытая бета без сети. Профиль и прогресс сохраняются на этом устройстве.", 14);
            ActionButton("Stories", "История: Мост, который попросил помощи", () => ShowStoryChoices(Catalogue.Stories.Single(x => x.Id == "STORY-001")));
            ActionButton("Puzzles", "Задачи: Маршрут 1", () => { puzzleTypeFilter = "route"; puzzleDifficultyFilter = "intro"; ShowPuzzles(); });
            ActionButton("Network", "Меловая дуэль против бота", () => Show("games"));
            Paragraph("Добровольная запись только игры, без звука: до 20 минут, 9600 кадров и 384 МБ. Она может остановиться раньше конца прохождения. Читай и решай в своём темпе — игра продолжится независимо от записи. После одного обычного выхода запись возобновится при открытии; личный ввод и обсуждение пропускаются.", 14);
            Paragraph(localRecordStatus?.Invoke() ?? "Запись недоступна.", 14);
            ActionButton("OfflineRecordStart", "Начать запись игры", () => { if (!busy) { if (localRecordStart?.Invoke() == true) Close(); else ShowMenu(); } });
            ActionButton("OfflineRecordStop", "Остановить запись", () => { localRecordStop?.Invoke(); ShowMenu(); });
            Paragraph("Файлы записи остаются в отдельном каталоге экспорта этой игры. Передачи в сеть нет. Частичная запись не подтверждает полное прохождение.", 14);
            ActionButton("OfflineBetaQuit", "Закрыть игру", () =>
            {
                if (busy || localExit == null) return;
                if (localExitReady == null || !localExitReady())
                { feedback = "Дождись завершения текущего действия в штабе."; PublishFeedback(); return; }
                Close();
                if (!IsOpen) localExit();
            });
#else
            Paragraph(LocalServerAvailable ? "Локальная тестовая версия. Сетевой режим использует только сервер на этом компьютере; это не публичный аккаунт." : "Локальная версия. Забота, чтение, задачи и тренировка работают без подключения.",14);
            Paragraph(credentials == null ? "Локальный прогресс доступен без сети. Сетевые результаты появляются только после подтверждения сервера." : "Сетевой профиль подключён. Старые локальные сохранения остаются отдельно и доступны через «В штаб».");
            ActionButton("Network", "Игры и тренировка", () => Show("games"));
            ActionButton("Stories", "Истории · 12", () => Show("stories"));
            ActionButton("Puzzles", "Задачи · 3 вида", () => Show("puzzles"));
            ActionButton("Team", "Команда героев", () => Show("team"));
            ActionButton("Expeditions", "Экспедиции и находки", () => Show("expeditions"));
            ActionButton("Inventory", "Журнал и экипировка", ShowE02Inventory);
            ActionButton("Decor", "Обстановка штаба", ShowE02Decor);
            ActionButton("Nearby", "Игра рядом · 2–6 гостей", () => Show("nearby"));
            ActionButton("Social", "Сообщества и друзья", () => Show("social"));
            ActionButton("Account", "Профиль и сохранения", () => Show("account"));
#endif
        }
        private bool FixtureEnabled
        {
            get
            {
#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DV_C08_QA)
                return Environment.GetCommandLineArgs().Contains("--c08-proof-network");
#else
                return false;
#endif
            }
        }
        private async Task ConnectProfile()
        {
            if (!LocalServerAvailable) throw new R1ApiException("channel_inactive", 503);
            if (local == null || codec == null) throw new InvalidOperationException();
            R1LocalProfile selectedLocal = local;
            InternalChannelLease? lease = internalChannel;
            R1HttpApi selectedApi = api ??= CreateCurrentApi();
            long generation = channelFlow.Generation;
            CancellationToken cancel = lifetime.Token;
            void Current()
            {
                cancel.ThrowIfCancellationRequested();
                if (!channelFlow.IsCurrent(generation) || !ReferenceEquals(local,selectedLocal) ||
                    !ReferenceEquals(api,selectedApi) || !ReferenceEquals(internalChannel,lease))
                    throw new OperationCanceledException();
                lease?.CheckOperator();
            }
            ConnectionStage stage = ConnectionStage.Health;
            try
            {
                if (lease != null)
                {
                    MutationResult health = await selectedApi.GetAsync<MutationResult>("/health/live",null,cancel);
                    Current();
                    if (health.status != "alive") throw new R1ApiException("network_unavailable",503);
                }
                stage = ConnectionStage.Capabilities;
                Capabilities nextCapabilities = await selectedApi.GetAsync<Capabilities>("/v1/capabilities",null,cancel);
                Current();
                if (nextCapabilities.contract_version != WireContractPin.Version || !nextCapabilities.fixture_only)
                    throw new R1ApiException("upgrade_required",503);
                lease?.AcceptCapabilities(nextCapabilities);
                stage = ConnectionStage.DeviceProof;
                signer ??= R1PlatformSecurity.DeviceProof(selectedLocal.DeviceRoot,selectedLocal.ProfileKey==null);
                stage = ConnectionStage.Authentication; // Challenge + session remain inside the existing typed API.
                R1Credentials next = await selectedApi.AuthenticateAsync(signer,selectedLocal.ProfileKey,"profile_login",cancel);
                try
                {
                    Current();
                    stage = ConnectionStage.Profile;
                    ProfileState state = await selectedApi.GetProfileAsync(next,cancel);
                    Current(); // No stale response may bind, save a session, or publish UI state.
                    stage = ConnectionStage.Binding;
                    lease?.BindBeforePersistence(selectedLocal,next,state);
                    selectedLocal.Bind(state,selectedApi.Endpoint);
                    stage = ConnectionStage.SessionPersistence;
                    selectedLocal.SaveSession(next,selectedApi.Endpoint);
                    stage = ConnectionStage.Confirmation;
                    if (lease != null && channelFlow.Phase == InternalChannelPhase.Connecting)
                        channelFlow.Confirm(generation,slot);
                    credentials?.Dispose(); credentials=next; profile=state; capabilities=nextCapabilities;
                }
                catch { next.Dispose(); throw; }
                feedback="Внутренний тестовый вход подтверждён. Возраст остаётся неизвестным; реальные аккаунтные права не добавлены.";
            }
            catch (Exception error)
            {
                RefuseCurrentConnection(error,stage,generation,selectedLocal,selectedApi,lease);
                throw;
            }
        }
        private async Task RefreshProfile()
        {
            R1HttpApi selectedApi = api ?? throw new R1ApiException("session_expired",401);
            R1Credentials selectedCredentials = credentials ?? throw new R1ApiException("session_expired",401);
            R1LocalProfile selectedLocal = local ?? throw new InvalidOperationException();
            long generation = channelFlow.Generation; CancellationToken cancel = lifetime.Token;
            ProfileState state = await selectedApi.GetProfileAsync(selectedCredentials,cancel);
            cancel.ThrowIfCancellationRequested();
            if(!channelFlow.IsCurrent(generation) || !ReferenceEquals(local,selectedLocal) ||
                !ReferenceEquals(api,selectedApi) || !ReferenceEquals(credentials,selectedCredentials))
                throw new OperationCanceledException();
            selectedApi.ValidateChannelMutation(selectedCredentials);
            selectedLocal.SaveSnapshot(state); profile=state;
        }
        private static string StateCaption(string state) => state switch { "waiting" => "ожидание участников", "ready" => "готовность", "running" => "игра идёт", "settled" => "игра завершена", "interrupted" => "игра прервана", "cancelled" => "игра отменена", _ => "подготовка" };
        private static string OutcomeCaption(string result) => result switch { "win" => "Победа", "loss" => "Хорошая попытка", "draw" => "Ничья", "success" => "Справились вместе", "incomplete" => "Попробуем ещё раз", "cancelled" => "Отменено", _ => "Прервано без выдуманного результата" };
        private static string DirectionCaption(string? value) => value switch { "left" => "Слева", "center" => "Центр", "right" => "Справа", "thanks" => "Спасибо!", "good_luck" => "Удачи!", "well_done" => "Здорово!", _ => "Пока нет" };
        private void BuildCanvas()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("R1Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 3000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(360, 780); scaler.matchWidthOrHeight = 0;
            Image background = Image("Background", root.transform, new Color32(12, 33, 63, 255)); Stretch(background.rectTransform);
            safeRoot = Rect("SafeArea", root.transform);
            heading = Label("Heading", safeRoot, "", 22); heading.alignment = TextAnchor.MiddleLeft;
            back = MakeButton("Back", safeRoot, "В штаб", Close);
            notice = Label("Notice", safeRoot, "", 14);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect)); viewport.transform.SetParent(safeRoot, false);
            viewport.GetComponent<Image>().color = new Color(0, 0, 0, .01f);
            content = Rect("Content", viewport.transform); content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(.5f, 1); content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>(); layout.padding = new RectOffset(8, 8, 8, 8); layout.spacing = 8; layout.childControlWidth = true; layout.childControlHeight = true; layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = viewport.GetComponent<ScrollRect>(); scroll.viewport = viewport.GetComponent<RectTransform>(); scroll.content = content; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 35;
            Layout();
            QueueReference24Presentation();
        }
        private void Layout()
        {
            if (safeRoot == null) return;
            previousSafe = Screen.safeArea; previousSize = new Vector2Int(Screen.width, Screen.height);
            safeRoot.anchorMin = new Vector2(previousSafe.xMin / Screen.width, previousSafe.yMin / Screen.height); safeRoot.anchorMax = new Vector2(previousSafe.xMax / Screen.width, previousSafe.yMax / Screen.height); safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
            heading!.fontSize = Mathf.RoundToInt((ContentPage25 ? 23 : 22) * scale); notice!.fontSize = Mathf.RoundToInt(14 * scale);
            float headerHeight = scale > 1.25f ? 116 : 80;
            float noticeHeight = contentNotice != null ? 0 : Mathf.Clamp(Measure(notice!.text, Mathf.RoundToInt(14 * scale)) + 12, 48, 180);
            Top(heading.rectTransform, 8, 8, -120, headerHeight - 16);
            headerHeight = Mathf.Max(headerHeight, Mathf.Ceil(heading.preferredHeight) + 20);
            Top(heading!.rectTransform, 8, 8, -120, headerHeight - 16); Top((RectTransform)back!.transform, -108, 8, 100, 56, true);
            RectTransform view = scroll!.viewport; view.anchorMin = Vector2.zero; view.anchorMax = Vector2.one; view.offsetMin = new Vector2(0, noticeHeight + 8); view.offsetMax = new Vector2(0, -headerHeight);
            notice!.rectTransform.anchorMin = Vector2.zero; notice.rectTransform.anchorMax = new Vector2(1, 0); notice.rectTransform.pivot = new Vector2(.5f, 0); notice.rectTransform.anchoredPosition = new Vector2(0, 4); notice.rectTransform.sizeDelta = new Vector2(-16, noticeHeight);
            if (ContentPage25) LayoutBookHeader28();
            else if (autoStyle) LayoutAutoHeader28();
            RefreshContentMeasurements();
            FitReference24PresentationText();
        }
        private void Begin(string title, bool reset = true)
        {
            socialViewGeneration++;
            if (autoWorkshop != null) autoWorkshop.SetVisible(false); SetAutomaticsStyle(false);
            ResetContentFinish25();
            contentNotice = null;
            heading!.text = title; notice!.text = InlineContentNotice ? string.Empty : feedback; visibleButtons.Clear(); visibleButtons.Add(back!);
            foreach (Transform child in content!) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            if (reset) scroll!.verticalNormalizedPosition = 1;
            Layout();
            QueueReference24Presentation();
        }
        private Text Paragraph(string text, int size = 18)
        {
            Text label = Label("Paragraph", content!, text, Mathf.RoundToInt(size * scale));
            var le = label.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 32 * scale; le.preferredHeight = Measure(text, label.fontSize) + 12;
            return label;
        }
        private Button ActionButton(string name, string caption, Action action, bool allowWhileBusy = false)
        {
            Button button = MakeButton(name, content!, caption, action, allowWhileBusy); visibleButtons.Add(button);
            var le = button.gameObject.AddComponent<LayoutElement>(); le.minHeight = 56; le.preferredHeight = Mathf.Max(56, Measure(caption, Mathf.RoundToInt(16 * scale)) + 24);
            return button;
        }
        private InputField Input(string name, string placeholder, string value)
        {
            Image image = Image(name, content!, new Color32(25, 55, 85, 255)); var field = image.gameObject.AddComponent<InputField>();
            Text label = Label("Value", image.transform, value, Mathf.RoundToInt(16 * scale)); Stretch(label.rectTransform, 10);
            Text hint = Label("Placeholder", image.transform, placeholder, Mathf.RoundToInt(16 * scale)); hint.color = new Color32(185, 204, 224, 255); Stretch(hint.rectTransform, 10);
            field.textComponent = label; field.placeholder = hint; field.characterLimit = 128; field.text = value;
            var le = image.gameObject.AddComponent<LayoutElement>(); le.preferredHeight = 72 * scale; return field;
        }
        private void Grid(int columns, Func<int, string> caption, Action<int> selected)
        {
            RectTransform group = Rect("Grid", content!); var grid = group.gameObject.AddComponent<GridLayoutGroup>();
            float cell = 52;
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.cellSize = new Vector2(cell, Mathf.Max(48, cell)); grid.spacing = new Vector2(4, 4); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = columns;
            group.gameObject.AddComponent<LayoutElement>().preferredHeight = columns * Mathf.Max(48, cell) + (columns - 1) * 4;
            for (int index = 0; index < columns * columns; index++) { int chosen = index; Button button = MakeButton("Cell" + index, group, caption(index), () => selected(chosen)); visibleButtons.Add(button); }
        }
        private float Measure(string value, int size)
        {
            var settings = heading!.GetGenerationSettings(new Vector2(Mathf.Max(32, safeRoot!.rect.width - 40), 0)); settings.fontSize = size; settings.fontStyle = FontStyle.Normal; settings.verticalOverflow = VerticalWrapMode.Overflow; settings.horizontalOverflow = HorizontalWrapMode.Wrap;
            return new TextGenerator().GetPreferredHeight(value, settings) / canvas!.scaleFactor;
        }
        private Button MakeButton(string name, Transform parent, string caption, Action action, bool allowWhileBusy = false)
        {
            Image image = Image(name, parent, autoStyle ? autoPaper : new Color32(25, 66, 112, 255)); Button button = image.gameObject.AddComponent<Button>();
            Text label = Label("Label", image.transform, caption, Mathf.RoundToInt(16 * scale)); label.alignment = TextAnchor.MiddleCenter; Stretch(label.rectTransform, 6);
            button.onClick.AddListener(() => { if (!busy || allowWhileBusy) action(); }); return button;
        }
        private Text Label(string name, Transform parent, string value, int size)
        {
            RectTransform rect = Rect(name, parent); Text label = rect.gameObject.AddComponent<Text>(); label.font = font; label.fontSize = size; label.text = value;
            label.color = autoStyle ? autoInk : new Color32(244, 248, 255, 255); label.raycastTarget = false; label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Overflow; return label;
        }
        private static RectTransform Rect(string name, Transform parent)
        { var child = new GameObject(name, typeof(RectTransform)); child.transform.SetParent(parent, false); return child.GetComponent<RectTransform>(); }
        private static Image Image(string name, Transform parent, Color color)
        { RectTransform rect = Rect(name, parent); Image image = rect.gameObject.AddComponent<Image>(); image.color = color; return image; }
        private static void Stretch(RectTransform rect, float inset = 0)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = new Vector2(inset, inset); rect.offsetMax = new Vector2(-inset, -inset); }
        private static void Top(RectTransform rect, float x, float y, float width, float height, bool right = false)
        { rect.anchorMin = new Vector2(right ? 1 : 0, 1); rect.anchorMax = new Vector2(right || width < 0 ? 1 : 0, 1); rect.pivot = new Vector2(0, 1); rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height); }
        private void Reveal(Transform target)
        {
            if (!(target is RectTransform rect) || !target.IsChildOf(content)) return;
            Canvas.ForceUpdateCanvases();
            if (FitReference24PresentationText()) Canvas.ForceUpdateCanvases();
            RectTransform view = scroll!.viewport;
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            float top = float.NegativeInfinity, bottom = float.PositiveInfinity;
            foreach (Vector3 corner in corners)
            {
                float y = view.InverseTransformPoint(corner).y;
                top = Mathf.Max(top, y); bottom = Mathf.Min(bottom, y);
            }
            float height = top - bottom, shift = 0;
            float inset = Mathf.Min(16, Mathf.Max(0, (view.rect.height - height) / 2));
            // Keep visible focus stable. For an oversized target, expose its top deterministically.
            if (height > view.rect.height) shift = view.rect.yMax - top;
            else if (top > view.rect.yMax) shift = view.rect.yMax - inset - top;
            else if (bottom < view.rect.yMin) shift = view.rect.yMin + inset - bottom;
            float limit = Mathf.Max(0, content!.rect.height - view.rect.height);
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y + shift, 0, limit));
        }
        private void OnDestroy() { channelFlow.Leave(); internalChannel?.Dispose(); walk?.Dispose(); DisposeAccountQa(); lifetime.Cancel(); match?.Dispose(); credentials?.Dispose(); signer?.Dispose(); api?.Dispose(); }
    }
}
