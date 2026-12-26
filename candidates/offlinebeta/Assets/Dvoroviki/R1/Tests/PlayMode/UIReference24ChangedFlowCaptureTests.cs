#if UNITY_EDITOR
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    /// <summary>One current UI route in four capture configurations. No network, device or build runner.</summary>
    public sealed partial class UIReference24ChangedFlowCaptureTests
    {
        private const string Project = "X:/DvorovikiBuilds/dv-ui24-20261113/client24";
        private const string Output = "X:/DvorovikiBuilds/dv-ui24-20261113/native/device-polish38-home01";
        private const string Captures = "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/device-polish38/runtime01/home";
        private const string Session = "7ead49cef5d54a98b468b1063fc53801";
        private const string ScenePath = "Assets/Dvoroviki/HeadquartersDelivery/Scenes/C08Playable.unity";
        private const string HqType = "Dvoroviki.Headquarters.Client.HeadquartersB0View";
        private const string SkinType = "Dvoroviki.HeadquartersDelivery.Client.UIReference24Presentation";
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private Scene scene;
        private GameObject? root, cameraHost;
        private Component hq = null!;
        private Component? heroPreview;
        private CanvasGroup? hqInputGroup;
        private R1Panel panel = null!;
        private Camera camera = null!;
        private RenderTexture target = null!;
        private string folder = string.Empty, scratch = string.Empty;
        private int width, height, percent, frames;
        private int diagnosticFrames;
        private string fixtureSourceSha = string.Empty, presentationSourceSha = string.Empty;
        private readonly FixtureProtector protector = new FixtureProtector();
        private readonly List<string> diagnostics = new List<string>();

        // Same failure seam as AutomaticsFeedback21PanelTests; never touches a real user's records.
        private sealed class FixtureProtector : IPayloadProtector
        {
            public bool FailWrites;
            public int WriteAttempts;
            public byte[] Protect(byte[] value)
            {
                WriteAttempts++;
                if (FailWrites) throw new IOException("Synthetic local write refused.");
                return (byte[])value.Clone();
            }
            public byte[] Unprotect(byte[] value) => (byte[])value.Clone();
        }

        private static Type LoadedType(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name, false)).First(type => type != null)!;
        private static object Member(object value, string name) => value.GetType().GetProperty(name, Instance)?.GetValue(value)
            ?? value.GetType().GetField(name, Instance)?.GetValue(value)
            ?? throw new AssertionException("Missing current member " + value.GetType().Name + "." + name);
        private static object? Invoke(object value, string method, params object[] args) =>
            (value.GetType().GetMethod(method, Instance) ?? throw new AssertionException("Missing method " + method)).Invoke(value, args);
        private static FieldInfo Field(string name) => typeof(R1Panel).GetField(name, Instance)
            ?? throw new AssertionException("Missing current R1 field " + name);
        private static void Set(R1Panel value, string name, object data) => Field(name).SetValue(value, data);
        private R1LocalProfile Local() => new R1LocalProfile(scratch, "A", protector);
        private static string Canonical(string path) => Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');

        [OneTimeSetUp]
        public void ExactFreshBinding()
        {
            Assert.AreEqual(Project + "/Assets", Canonical(Application.dataPath));
            Assert.AreEqual(BuildTarget.StandaloneWindows64, EditorUserBuildSettings.activeBuildTarget);
            string[] args = Environment.GetCommandLineArgs();
            Assert.That(args, Does.Contain("--ui24-capture=device-polish38-home01"));
            Assert.That(args.Where(arg => arg.StartsWith("--mvp-proof-session=", StringComparison.Ordinal)).ToArray(),
                Is.EqualTo(new[] { "--mvp-proof-session=" + Session }));
            Assert.IsTrue(Directory.Exists(Output), "Assigned originalProcessrunner must claim native/device-polish38-home01 before Start.");
            Assert.IsFalse(Directory.Exists(Captures), "Fresh capture root only; retained results must never be overwritten.");
            foreach (string relative in new[] { "FirstPlayable-v1/proof-" + Session, "R1-v1/C08-local/proof-" + Session })
                Assert.IsFalse(Directory.Exists(Path.Combine(Application.persistentDataPath, relative)), "Fresh isolated local namespace required.");
            Assert.IsFalse(UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(component => component != null && component.GetType().FullName == HqType), "Do not run beside an already loaded HQ.");
            fixtureSourceSha = SourceSha("Assets/Dvoroviki/R1/Tests/PlayMode/UIReference24ChangedFlowCaptureTests.cs");
            presentationSourceSha = SourceSha("Assets/Dvoroviki/HeadquartersDelivery/Runtime/UIReference24Presentation.cs");
            Directory.CreateDirectory(Captures);
            WriteNew(Path.Combine(Output, "ui24-suite.claim.json"), new
            {
                project = Project, native_output = Output, capture_root = Captures, proof_session = Session,
                process_id = System.Diagnostics.Process.GetCurrentProcess().Id,
                fixture_source_sha256 = fixtureSourceSha, presentation_source_sha256 = presentationSourceSha,
                status = "STARTED_NOT_ACCEPTED", matrix_cases = 4, planned_after_png = 8, motion_png_timeline = "NOT_SELECTED_REUSE_UNCHANGED_FUNCTIONAL_EVIDENCE",
                actual_models = true, synthetic_local_storage = true, network = false, device = false
            });
        }

        [UnityTest, Order(0)]
        public IEnumerator SharedReducedMotionPolicyFollowsOwnerReplacementAndCleanup()
        {
            Func<bool>? originalPolicy = AutomaticsPressFeedback26.ReducedMotionRequested;
            bool externalReduce = false;
            Func<bool> baseline = () => externalReduce;
            var owners = new List<GameObject>();
            MethodInfo install = LoadedType(SkinType).GetMethod("Install", BindingFlags.Public | BindingFlags.Static)!;
            Component NewOwner(string name)
            {
                var node = new GameObject(name); owners.Add(node);
                return node.AddComponent(LoadedType(HqType));
            }
            try
            {
                AutomaticsPressFeedback26.ReducedMotionRequested = baseline;
                Component first = NewOwner("UI26PolicyFirst");
                install.Invoke(null, new object[] { first });
                Func<bool> firstPolicy = AutomaticsPressFeedback26.ReducedMotionRequested!;
                Assert.IsFalse(firstPolicy());
                Invoke(first, "ConfigureReducedEffects", true); Assert.IsTrue(firstPolicy());
                Invoke(first, "ConfigureReducedEffects", false); Assert.IsFalse(firstPolicy());
                var localNode = new GameObject("UI26LocalOverride"); owners.Add(localNode);
                var effect = localNode.AddComponent<AutomaticsPressFeedback26>();
                effect.ReduceMotion = true; Assert.IsTrue((bool)Member(effect, "Reduced"));
                effect.ReduceMotion = false; Assert.IsFalse((bool)Member(effect, "Reduced"));

                Component second = NewOwner("UI26PolicySecond");
                Behaviour secondSkin = (Behaviour)install.Invoke(null, new object[] { second })!;
                Func<bool> secondPolicy = AutomaticsPressFeedback26.ReducedMotionRequested!;
                Assert.AreNotSame(firstPolicy, secondPolicy);
                Invoke(first, "ConfigureReducedEffects", true);
                Assert.IsFalse(secondPolicy(), "Replacement must not inherit the old Home owner.");
                UnityEngine.Object.Destroy(first.gameObject); yield return null;
                Assert.AreSame(secondPolicy, AutomaticsPressFeedback26.ReducedMotionRequested);
                secondSkin.enabled = false; Assert.AreSame(baseline, AutomaticsPressFeedback26.ReducedMotionRequested);
                secondSkin.enabled = true;
                secondPolicy = AutomaticsPressFeedback26.ReducedMotionRequested!;
                Invoke(second, "ConfigureReducedEffects", true); Assert.IsTrue(secondPolicy());
                Invoke(second, "ConfigureReducedEffects", false);
                externalReduce = true; Assert.IsTrue(secondPolicy(), "Existing host reduction override is retained.");
                externalReduce = false; Assert.IsFalse(secondPolicy());
                UnityEngine.Object.Destroy(second); yield return null;
                Assert.IsFalse(secondPolicy(), "Destroyed Unity owner is never dereferenced by the retained delegate.");
                UnityEngine.Object.Destroy(secondSkin.gameObject); yield return null;
                Assert.AreSame(baseline, AutomaticsPressFeedback26.ReducedMotionRequested);

                Component third = NewOwner("UI26PolicyForeignReplacement");
                install.Invoke(null, new object[] { third });
                Func<bool> thirdPolicy = AutomaticsPressFeedback26.ReducedMotionRequested!;
                Func<bool> foreignPolicy = () => true;
                AutomaticsPressFeedback26.ReducedMotionRequested = foreignPolicy;
                install.Invoke(null, new object[] { third });
                Assert.AreSame(foreignPolicy, AutomaticsPressFeedback26.ReducedMotionRequested,
                    "Idempotent Install cannot reclaim a foreign replacement.");
                UnityEngine.Object.Destroy(third.gameObject); yield return null;
                Assert.AreSame(foreignPolicy, AutomaticsPressFeedback26.ReducedMotionRequested,
                    "Old cleanup must not clear another callback owner.");
                Assert.IsFalse(thirdPolicy());
            }
            finally
            {
                foreach (GameObject owner in owners) if (owner != null) UnityEngine.Object.Destroy(owner);
                AutomaticsPressFeedback26.ReducedMotionRequested = originalPolicy;
            }
            yield return null;
        }

        [UnityTest, Order(1)] public IEnumerator Capture360Text100() => Run(360, 780, 100, true, true);
        [UnityTest, Order(2)] public IEnumerator Capture360Text150() => Run(360, 780, 150, true, true);
        [UnityTest, Order(3)] public IEnumerator Capture412Text100() => Run(412, 915, 100);
        [UnityTest, Order(4)] public IEnumerator Capture412Text150() => Run(412, 915, 150);

        [UnityTest, Order(5)] public IEnumerator Home29Capture320Text100() => Run(320, 780, 100, true, true);
        [UnityTest, Order(6)] public IEnumerator Home29Capture320Text150() => Run(320, 780, 150, true, true);

        [UnityTest, Order(7)] public IEnumerator Header150Capture360Text150() => Run(360, 780, 150, true, true);

        private IEnumerator Run(int captureWidth, int captureHeight, int textPercent, bool homeOnly = false, bool headerOnly = false)
        {
            width = captureWidth; height = captureHeight; percent = textPercent; frames = 0;
            diagnosticFrames = 0; heroPreview = null; hqInputGroup = null;
            diagnostics.Clear(); protector.FailWrites = false; protector.WriteAttempts = 0;
            folder = Path.Combine(Captures, width + "x" + height + "-text" + percent);
            Assert.IsFalse(Directory.Exists(folder)); Directory.CreateDirectory(folder);
            scratch = Path.Combine(folder, "synthetic-local");
            Application.logMessageReceived += Log;
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
            scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            for (int i = 0; i < 300 && !scene.isLoaded; i++) yield return null;
            Assert.IsTrue(scene.isLoaded);
            root = scene.GetRootGameObjects().Single(value => value.name == "DvorovikiMvpRoot");
            hq = root.GetComponent(LoadedType(HqType));
            Assert.IsNotNull(hq);
            for (int i = 0; i < 300 && !(bool)Member(hq, "IsComposed"); i++) yield return null;
            Assert.IsTrue((bool)Member(hq, "IsComposed"));
            // Allow the real C08Navigation.Start coroutine to bind the existing Home routes.
            yield return Stable();
            CreateCamera();
            BindCanvas(root.transform.Find("HeadquartersB0Canvas").GetComponent<Canvas>(), 1);
            Invoke(hq, "ConfigurePrototypeViewport", width, height, new Rect(0, 32, width, height - 56), percent / 100f);
            Button reveal = HqButton("Reveal");
            if (reveal.gameObject.activeInHierarchy) Click(reveal);
            Component hero = root.GetComponentsInChildren<MonoBehaviour>(true)
                .Single(component => component.GetType().Name == "ImpulseNeutralPreviewBridge");
            heroPreview = hero;
            for (int i = 0; i < 3600 && !(bool)Member(hero, "IsReady"); i++) yield return null;
            bool readyAtWaitEnd = (bool)Member(hero, "IsReady");
            if (!readyAtWaitEnd) yield return CaptureDiagnostic("hero-readiness", readyAtWaitEnd);
            Assert.IsTrue(readyAtWaitEnd, "Actual accepted Impulse renderer must be ready.");
            Assert.IsTrue((bool)Member(hero, "HasOwnedRig")); Assert.IsTrue((bool)Member(hero, "HasOwnedCamera"));
            Assert.Greater((long)Member(hero, "LastModelTriangleCount"), 0);
            var currentBinding = (UnityEngine.Object)Member(hq, "neutralPreviewBinding");
            Assert.AreSame(currentBinding, Member(hero, "binding"));
            Assert.AreEqual("Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset", AssetDatabase.GetAssetPath(currentBinding));
            Assert.AreEqual("07a25097e39b70f4f88a12151a5236d1", AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(currentBinding)));
            Assert.AreEqual("e727fea223506682bc6ecfe3e6522467eb2a5dcda058338b4a387128ef9874eb", Member(currentBinding, "SourceFbxSha256"));
            Assert.AreEqual("animated_home33_calm_b", Member(hero, "PresentationMode"));
            WriteNew(Path.Combine(folder, "home33-hero-binding.json"), new {
                static_fallback_binding = AssetDatabase.GetAssetPath(currentBinding),
                actual_mode = Member(hero, "PresentationMode"),
                idle_package = Member(Member(hero, "IdlePreview"), "PackageSha256"), device = false });
            yield return Stable();
            Assert.IsTrue((bool)Member(hq, "LayoutFits"), "Current Home text/layout guard must remain true.");
            Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/CareLauncher").gameObject.activeSelf);
            Assert.IsTrue(HqButton("Route2").gameObject.activeInHierarchy);
            Assert.IsTrue(HqButton("Route3").gameObject.activeInHierarchy);
            Assert.AreSame(Resources.Load<Sprite>("UiHeader02/icons/logo-main-reference"), HqPart<Image>("HomeLogo29")!.sprite,
                "Real late Home activation must bind exact header assets before any fixture reinstall.");
            Assert.IsTrue(HqPart<Image>("ProfileCard/HomeHeaderPencil02")!.isActiveAndEnabled);
            yield return CheckHqInstallAndCare();
            yield return CheckC08HqBounds();
            if (headerOnly)
            {
                yield return Capture("header02-home", "HQ", HqButton("ProfileCard"), HqButton("ProfileOptions"), HqButton("TeamButton"));
                yield return CheckPolish38NavigationAndMaterials();
                long savedCare = CareCount();
                Click(HqButton("ProfileOptions")); yield return Stable();
                Assert.AreEqual("Profile", Member(hq, "OpenPanel").ToString(), "Parents appearance retains the existing local profile modal.");
                HqButton("Care1").onClick.Invoke();
                Assert.AreEqual(savedCare, CareCount(), "Existing modal guard still blocks background care.");
                Click(HqButton("ProfileClose")); yield return Stable();
                Assert.AreEqual(2, frames); Assert.IsEmpty(diagnostics);
                WriteNew(Path.Combine(folder, "case-pass.json"), new {
                    status = "PASS_POLISH38_NAV_READY_MATERIAL_EVIDENCE", width, height, percent, after_png = frames,
                    source_owner_finding = "DEVICE34_HOME_POLISH38_NAV", device = false, owner_art_acceptance = "PENDING" });
                yield break;
            }
            yield return CheckHome26PlateMotionAndPolicy();
            AssertPreview(hero.GetComponent<RawImage>());
            yield return Capture("01-hq-home", "HQ", HqButton("Route0"), HqButton("Route1"));
            // Framing changed in Reference34: reuse the existing real10second motion case once.
            if (width == 360 && percent == 100) yield return CaptureHome33MotionAndLifecycle();
            long careCount = CareCount();
            Click(HqButton("ProfileOptions")); yield return Stable();
            Assert.AreEqual("Profile", Member(hq, "OpenPanel").ToString());
            HqButton("Care1").onClick.Invoke(); // Direct old/background callback must still be blocked by modal state.
            Assert.AreEqual(careCount, CareCount());
            Assert.Less(HqButton("Care1").transform.GetSiblingIndex(), root.transform.Find("HeadquartersB0Canvas/ModalScrim").GetSiblingIndex());
            yield return Capture("02-hq-profile-modal", "HQ", HqButton("ProfileClose"), HqButton("Text150"));
            Click(HqButton("ProfileClose")); yield return Stable();
            yield return CheckC08LongNotice();

            if (homeOnly)
            {
                Assert.AreEqual(3, frames); Assert.IsEmpty(diagnostics);
                WriteNew(Path.Combine(folder, "case-pass.json"), new { status = "PASS_HOME_REFERENCE34_AFFECTED_ONLY", width, height, percent, after_png = frames });
                yield break;
            }
            Click(HqButton("Route1")); yield return Stable();
            panel = root.GetComponentsInChildren<R1Panel>(true).Single();
            Assert.AreEqual("games", panel.CurrentPage);
            yield return CheckC08InputGroup(false);
            AssertOffline();
            // Keep the actual launcher/navigation route, then use the existing feedback21 storage seam.
            Set(panel, "local", Local()); Set(panel, "slot", "A"); Set(panel, "storageRoot", scratch);
            BindCanvas(panel.GetComponentInChildren<Canvas>(true), width / 360f);
            Invoke(panel, "Layout"); yield return Stable();
            yield return Press("AutomaticsLocalDraft");
            Assert.AreEqual("auto-local-draft20", panel.CurrentPage);
            Assert.IsFalse(Find("Draft20Save").transform.IsChildOf(panel.GetComponentInChildren<ScrollRect>(true).content),
                "Actual Save stays in its safe-root footer after Auto28 layout.");
            AssertWorkshop();
            Arrange("AutomaticsBudget"); yield return Stable();
            yield return Capture("03-workshop-robot-budget", panel.CurrentPage, Find("AutomaticsBudget"), Find("AutomaticsLive3D"));
            yield return Press("Auto32Modules");
            Arrange("Draft20Module-move"); yield return Stable();
            if (percent == 150)
            {
                // Four full-size single-column rows belong to scroll content, not one viewport.
                yield return Capture("04-workshop-modules", panel.CurrentPage,
                    Find("Draft20Module-move"), Find("Draft20Module-impulse"));
                Arrange("Draft20Module-shield"); yield return Stable();
                yield return Capture("04b-workshop-modules-lower", panel.CurrentPage,
                    Find("Draft20Module-shield"), Find("Draft20Module-repair"));
            }
            else
                yield return Capture("04-workshop-modules", panel.CurrentPage, Find("Draft20Module-move"), Find("Draft20Module-impulse"),
                    Find("Draft20Module-shield"), Find("Draft20Module-repair"));
            yield return CheckModuleDecorations();
            yield return Press("Draft20Module-repair");
            yield return Press("Auto32Close"); yield return Press("Auto32Program");
            yield return Press("Draft20Card-0");
            yield return Press("Draft20Condition-energy_at_least");
            yield return Press("AutoThreshold-5");
            yield return Press("Draft20Action-impulse");
            yield return Press("Draft20CardDone");
            if (panel.GetComponentsInChildren<Button>(false).Any(x => x.name == "Auto32Close")) yield return Press("Auto32Close");
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"));
            Arrange("Draft20Save"); yield return Stable();
            int writes = protector.WriteAttempts;
            Click(PanelButton("Draft20Save"));
            Assert.AreEqual(writes + 1, protector.WriteAttempts);
            yield return Stable(); // Let the actual LateUpdate presentation consume the saved enum.
            Assert.AreEqual(writes + 1, protector.WriteAttempts);
            Assert.AreEqual("СОХРАНЕНО", Caption("Draft20Save"));
            Assert.AreEqual("Черновик сохранён", Find("AutoSaveState31").GetComponent<Text>().text);
            yield return Capture("05-explicit-save-success", panel.CurrentPage, Find("Draft20Save"));
            string record = Path.Combine(scratch, "slot-A", AutomaticsDraft20Store.RecordName + R1PlatformSecurity.ProtectedExtension);
            byte[] saved = File.ReadAllBytes(record);
            protector.FailWrites = true;
            yield return Press("Auto32Modules");
            yield return Press("Draft20Module-shield");
            yield return Press("Auto32Close");
            Assert.IsTrue((bool)Field("draft20Unsaved").GetValue(panel)!);
            Arrange("Draft20Save"); yield return Stable(); Click(PanelButton("Draft20Save"));
            yield return Stable(); // Same real presentation boundary for failure/retry copy.
            Assert.AreEqual("ПОВТОРИТЬ", Caption("Draft20Save"));
            Assert.AreEqual("Изменения не сохранены", Find("AutoSaveState31").GetComponent<Text>().text);
            Assert.AreEqual("Failed", Field("draft21ExplicitSaveResult").GetValue(panel)!.ToString());
            Assert.That(File.ReadAllBytes(record), Is.EqualTo(saved), "Synthetic failure must preserve previous exact record.");
            yield return Capture("06-explicit-save-failure", panel.CurrentPage, Find("Draft20Save"));
            protector.FailWrites = false;
            Click(PanelButton("Draft20Save")); yield return Stable();
            Assert.AreEqual("СОХРАНЕНО", Caption("Draft20Save"));
            Assert.AreEqual("Черновик сохранён", Find("AutoSaveState31").GetComponent<Text>().text);
            var stored = new AutomaticsDraft20Store(Local()).Load().Blueprint!;
            Assert.That(stored.modules, Does.Not.Contain("shield").And.Not.Contain("repair"));
            Assert.AreEqual("energy_at_least", stored.cards[0].condition); Assert.AreEqual(5, stored.cards[0].threshold);
            yield return Press("Auto32Program");
            yield return Press("Draft20Games"); yield return Press("AutomaticsLocalDraft");
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"));
            yield return Press("Auto32Modules");
            Arrange("Draft20Module-move"); yield return Stable();
            yield return CheckModuleDecorations();
            yield return Press("Auto32Close"); yield return Press("Auto32Program");
            Arrange("Draft20Card-0"); yield return Stable();
            yield return Capture("07-reopened-program", panel.CurrentPage, Find("Draft20Card-0"), Find("Draft20Card-1"));

            Invoke(panel, "ShowAutoReplay", SyntheticArenaReplay(), 0L, null!); // This synthetic replay does not claim the saved local draft as its blueprint.
            yield return Stable(); Assert.AreEqual("auto-replay", panel.CurrentPage); AssertOffline();
            Arrange("AutomaticsTeamHUD"); yield return Stable();
            yield return Capture("08-arena-hud", panel.CurrentPage, Find("AutomaticsTeamHUD"));
            Arrange("AutomaticsReplay3D"); yield return Stable();
            AssertPreview(Find("AutomaticsReplay3D").GetComponent<RawImage>());
            yield return Capture("09-arena-board", panel.CurrentPage, Find("AutomaticsReplay3D"));

            yield return Press("Back");
            Assert.IsFalse(panel.IsOpen); Assert.IsTrue((bool)Member(hq, "LayoutFits"));
            yield return CheckC08InputGroup(true);
            Click(HqButton("Route2")); yield return Stable();
            Assert.AreEqual("stories", panel.CurrentPage);
            yield return CheckC08InputGroup(false);
            yield return Capture("10-book-stories-catalogue", panel.CurrentPage);
            yield return Press("STORY-001"); yield return Press("STORY-001-0");
            Assert.AreEqual("story-page", panel.CurrentPage);
            Arrange("BookFrontispiece28"); yield return Stable();
            yield return Capture("11-book-first-chapter-art", panel.CurrentPage, Find("BookFrontispiece28"));
            Assert.IsFalse(Find("StoryNext").transform.IsChildOf(panel.GetComponentInChildren<ScrollRect>(true).content),
                "Book controls stay in the existing safe-root sticky footer.");
            Arrange("ReadingStoryBody20"); yield return Stable();
            yield return Capture("12-reader-body", panel.CurrentPage, Find("ReadingStoryBody20"));
            string originalBody = Find("ReadingStoryBody20").GetComponent<Text>().text;
            yield return Press("ReadingDecrease29");
            Arrange("ReadingStoryBody20"); yield return Stable();
            Assert.AreEqual(Mathf.RoundToInt(16 * percent / 100f), Find("ReadingStoryBody20").GetComponent<Text>().fontSize);
            Assert.AreEqual(originalBody, Find("ReadingStoryBody20").GetComponent<Text>().text);
            yield return Capture("12b-reader-decreased16", panel.CurrentPage, Find("ReadingStoryBody20"));
            yield return Press("ReadingDecrease29");
            Arrange("ReadingStoryBody20"); yield return Stable();
            Assert.AreEqual(Mathf.RoundToInt(14 * percent / 100f), Find("ReadingStoryBody20").GetComponent<Text>().fontSize);
            Assert.AreEqual(originalBody, Find("ReadingStoryBody20").GetComponent<Text>().text);
            yield return Capture("12c-reader-decreased14", panel.CurrentPage, Find("ReadingStoryBody20"));
            yield return Press("ReadingIncrease29"); yield return Press("ReadingIncrease29");
            yield return Press("StoryNext");
            Assert.That(Find("BookMode28").GetComponent<Text>().text, Does.StartWith("2 / "));
            Arrange("StoryNext"); yield return Stable();
            yield return Capture("13-reader-controls", panel.CurrentPage, Find("StoryNext"), Find("ReadingCatalogue"));
            yield return Press("Back");
            yield return CheckC08InputGroup(true);
            Click(HqButton("Route3")); yield return Stable();
            Assert.AreEqual("puzzles", panel.CurrentPage);
            yield return CheckC08InputGroup(false);
            yield return Capture("14-book-puzzles-catalogue", panel.CurrentPage);
            yield return Press("PuzzleType-route"); yield return Press("PuzzleDifficulty-intro"); yield return Press("PUZ-001");
            yield return Press("RouteR"); yield return Press("CheckPuzzle");
            Assert.AreEqual("puzzle", panel.CurrentPage);
            Assert.That(Local().SavedPuzzleAnswer("PUZ-001"), Does.Contain("\"R\""));
            Assert.IsFalse(string.IsNullOrWhiteSpace(Find("ContentOutcome").GetComponent<Text>().text));
            Arrange("CheckPuzzle"); yield return Stable();
            yield return Capture("15-puzzle-draft-feedback", panel.CurrentPage, Find("ContentOutcome"), Find("CheckPuzzle"));
            yield return Press("Back"); yield return Stable();
            Assert.IsFalse(panel.IsOpen); Assert.IsTrue((bool)Member(hq, "LayoutFits"));
            yield return CheckC08InputGroup(true);
            yield return CheckC08HqBounds();
            Assert.AreEqual(careCount, CareCount(), "Other routes must not replay the earlier care action.");
            for (int i = 0; i < 3600 && !(bool)Member(hero, "IsReady"); i++) yield return null;
            Assert.IsTrue((bool)Member(hero, "IsReady"));
            AssertPreview(hero.GetComponent<RawImage>());
            yield return Capture("16-hq-return", "HQ", HqButton("Route0"), HqButton("Route1"));
            Assert.AreEqual(percent == 150 ? 20 : 19, frames);
            Assert.IsEmpty(diagnostics, string.Join("\n", diagnostics));
            WriteNew(Path.Combine(folder, "case-pass.json"), new
            {
                status = "PASS_ACTUAL_BETA33_COMBINED_ROUTE", width, height, text_percent = percent, after_png = frames,
                source_packet = "Beta33-Home-Idle-Book-Auto", proof_session = Session,
                fixture_source_sha256 = fixtureSourceSha, presentation_source_sha256 = presentationSourceSha,
                hq_safe_area_simulation = new { top = 32, bottom = 24 },
                r1_safe_area = "actual Screen.safeArea of Editor GameView, recorded in each PNG receipt; no physical-notch claim",
                actual_models = true, synthetic_storage_failure = true, network = false, device = false,
                visual_acceptance = "PENDING", elapsed_limit = "bounded frame waits; no full unchanged gameplay replay"
            });
        }

        private static R1AutomaticsReplay SyntheticArenaReplay() => R1AutomaticsReplay.Read(new MatchReplay
        {
            match_id = "ui26-local-capture", state = "settled", rules_version = WireContractPin.AutomaticsRules,
            initial_state = new AutomaticsState
            {
                tick = 0, robots = new[] {
                    new RobotState { hp = 12, energy = 3, x = 0, y = 2 },
                    new RobotState { hp = 12, energy = 3, x = 6, y = 2 } }
            },
            ticks = new[] { new AutomaticsTick { tick = 1, robots = new[] {
                new RobotTick { hp_before = 12, hp_after = 12, refilled_energy = 4, energy_after = 3,
                    x = 1, y = 2, selected_card = 0, action = "move", reason = "selected" },
                new RobotTick { hp_before = 12, hp_after = 12, refilled_energy = 4, energy_after = 3,
                    x = 5, y = 2, selected_card = 0, action = "move", reason = "selected" } } } }
        }, "ui26-local-capture");

        private IEnumerator CheckHome26PlateMotionAndPolicy()
        {
            camera.Render();
            string[] names = { "Route0", "Route1", "Route2", "Route3", "ProfileOptions", "TeamButton" };
            for (int i = 0; i < names.Length; i++)
            {
                Button current = HqButton(names[i]);
                Image original = current.GetComponent<Image>();
                Graphic material = current.transform.Find("HomeShape27").GetComponent<Graphic>();
                Assert.AreSame(original, current.targetGraphic);
                Assert.IsTrue(original.enabled && original.raycastTarget);
                Assert.IsFalse(original.canvasRenderer.cullTransparentMesh);
                Assert.IsFalse(material.raycastTarget);
                string family = i == 0 ? "primary-walk" : i == 1 ? "primary-arena" : i < 4 ? "secondary" : i == 4 ? "header-parents" : "header-team";
                Assert.AreEqual(family, Member(material, "FamilyId"));
                Assert.Greater((int)Member(material, "ContourVertexCount"), 32, "Actual curved contour must have rendered.");
                // Actual post-effect glyph vertices are checked against the curved face in CheckC08HqBounds.
                // A conservative single-rectangle reservation is not an ink bound for multiline Rubik lettering.
                Assert.LessOrEqual(material.rectTransform.rect.width, ((RectTransform)current.transform).rect.width + .01f);
                Assert.LessOrEqual(material.rectTransform.rect.height, ((RectTransform)current.transform).rect.height + .01f);
            }
            Button button = HqButton("Route0");
            var buttonRect = (RectTransform)button.transform;
            Rect bounds = ScreenRect(buttonRect); Vector3 scale = buttonRect.localScale;
            Graphic plate = button.transform.Find("HomeShape27").GetComponent<Graphic>();
            Assert.IsNull(button.transform.Find("HomeSheen26"), "Shape owns the only contour-clipped sheen.");
            foreach (string control in new[] { "Care0", "Care1", "Care2", "Care3", "HomeCarePanel25", "HomeNavigationPanel25", "NeedCard0", "NeedCard1", "NeedCard2" })
            {
                Transform owner = root!.transform.Find("HeadquartersB0Canvas/" + control);
                Graphic shape = owner.Find("HomeShape27").GetComponent<Graphic>();
                Assert.IsFalse(shape.raycastTarget); Assert.Greater((int)Member(shape, "ContourVertexCount"), 32);
                string role = control == "HomeCarePanel25" ? "care-group" : control == "HomeNavigationPanel25" ? "navigation" :
                    control == "Care0" ? "care-green" : control == "Care1" ? "care-blue" :
                    control == "Care2" ? "care-cyan" : control == "Care3" ? "care-violet" : string.Empty;
                if (role.Length != 0)
                {
                    Assert.IsNull(shape.GetType().GetField("finish31Sprite", Instance)!.GetValue(shape),
                        "Home36 explicit procedural material must not be overwritten by a legacy sprite31 layer.");
                    Mesh painted = shape.canvasRenderer.GetMesh();
                    Assert.IsNotNull(painted); Assert.Greater(painted.vertexCount, 4);
                    Assert.Greater(painted.colors32.Select(c => ((uint)c.r << 24) | ((uint)c.g << 16) |
                        ((uint)c.b << 8) | c.a).Distinct().Count(), 3, "Actual rendered face must retain graded material color.");
                }
            }
            var events = EventSystem.current; Assert.IsNotNull(events);
            var pointer = new PointerEventData(events) { pointerId = 9001, button = PointerEventData.InputButton.Left,
                position = bounds.center };
            var hits = new List<RaycastResult>(); events.RaycastAll(pointer, hits);
            Assert.IsTrue(hits.Any(hit => hit.gameObject == button.gameObject), "Original transparent root must still receive the pointer.");
            bool priorReduced = (bool)Member(hq, "ReducedEffects");
            Component motion = button.GetComponent(LoadedType("Dvoroviki.Headquarters.Client.HeadquartersButtonMotion26"));
            bool priorFocus = Application.isFocused;
            try
            {
                Invoke(motion, "OnApplicationFocus", true); // Explicit synthetic focus for the batchmode pointer seam.
                Invoke(hq, "ConfigureReducedEffects", false);
                Assert.IsNotNull(AutomaticsPressFeedback26.ReducedMotionRequested);
                Assert.IsFalse(AutomaticsPressFeedback26.ReducedMotionRequested!());
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                yield return new WaitForSecondsRealtime(.12f);
                Assert.That(plate.rectTransform.localScale.x, Is.EqualTo(.975f).Within(.001f));
                Assert.AreEqual(bounds, ScreenRect(buttonRect)); Assert.AreEqual(scale, buttonRect.localScale);
                Invoke(hq, "ConfigureReducedEffects", true); yield return null; yield return null;
                Assert.IsTrue(AutomaticsPressFeedback26.ReducedMotionRequested!());
                Assert.AreEqual(Vector3.one, plate.rectTransform.localScale);
                Assert.AreEqual(bounds, ScreenRect(buttonRect));
                Assert.That(plate.canvasRenderer.GetColor(), Is.EqualTo(button.targetGraphic.canvasRenderer.GetColor()));
                ExecuteEvents.Execute(button.gameObject, new BaseEventData(events), ExecuteEvents.cancelHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            }
            finally
            {
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(button.gameObject, new BaseEventData(events), ExecuteEvents.cancelHandler);
                Invoke(hq, "ConfigureReducedEffects", priorReduced);
                Invoke(motion, "OnApplicationFocus", priorFocus);
            }
            yield return Stable();
        }

        private T? HqPart<T>(string path) where T : Component
        {
            Transform part = root!.transform.Find("HeadquartersB0Canvas/" + path);
            return part != null && part.TryGetComponent<T>(out T component) ? component : null;
        }

        private static bool ContainsBounds(Rect outer, Rect inner, float tolerance = 2) =>
            inner.xMin + tolerance >= outer.xMin && inner.xMax - tolerance <= outer.xMax &&
            inner.yMin + tolerance >= outer.yMin && inner.yMax - tolerance <= outer.yMax;

        private IEnumerator CheckC08InputGroup(bool expectedEnabled)
        {
            Transform? canvas = root!.transform.Find("HeadquartersB0Canvas");
            CanvasGroup[] groups = canvas == null ? Array.Empty<CanvasGroup>() : canvas.GetComponents<CanvasGroup>();
            CanvasGroup? current = groups.Length == 1 ? groups[0] : null;
            if (ReferenceEquals(hqInputGroup, null) && current != null) hqInputGroup = current;
            bool same = current != null && ReferenceEquals(hqInputGroup, current);
            bool state = current != null && current.interactable == expectedEnabled && current.blocksRaycasts == expectedEnabled;
            bool routeState = panel != null && panel.IsOpen == !expectedEnabled;
            if (groups.Length != 1 || !same || !state || !routeState)
                yield return CaptureDiagnostic("C08-input-group", null, new
                {
                    expected_enabled = expectedEnabled, group_count = groups.Length, same_group = same,
                    actual_interactable = current == null ? (bool?)null : current.interactable,
                    actual_blocks_raycasts = current == null ? (bool?)null : current.blocksRaycasts,
                    actual_R1_open = panel != null && panel.IsOpen
                });
            Assert.AreEqual(1, groups.Length, "One actual HQ input CanvasGroup is required.");
            Assert.AreSame(hqInputGroup, current, "R1 reentry/Back must reuse the same HQ input group.");
            Assert.AreEqual(expectedEnabled, current!.interactable);
            Assert.AreEqual(expectedEnabled, current.blocksRaycasts);
            Assert.AreEqual(!expectedEnabled, panel.IsOpen);
        }

        private IEnumerator CheckC08HqBounds()
        {
            camera.Render();
            var failures = new List<string>(); var observed = new List<object>();
            void Need(bool condition, string message) { if (!condition) failures.Add(message); }
            Need((bool)Member(hq, "LayoutFits"), "HQ LayoutFits is false.");
            Need((bool)Invoke(hq, "NavigationLabelsReadable")!, "Navigation labels must keep actual font and fit.");
            float actualScale = (float)Member(hq, "TextScale");
            Text adventure = HqButton("Nav1").GetComponentInChildren<Text>(true);
            Need(adventure.text == "Приключения", "Adventures stays a whole word without shrinking its font.");
            Need(adventure.fontSize == Mathf.RoundToInt(12 * actualScale), "Navigation follows the exact Home31 font role.");
            Need(adventure.font == Resources.Load<Font>("UiPolish28Home/Fonts/RobotoCondensed-600") && adventure.fontStyle == FontStyle.Normal, "Navigation uses exactcondensed600 at Home33 12/18 role.");
            Need(TryCaptionGlyphBounds(adventure, out Rect adventureGlyphs, out int adventureCount) && adventureCount > 4 &&
                ContainsBounds(ScreenRect((RectTransform)HqButton("Nav1").transform), adventureGlyphs), "Post-tracking navigation glyphs stay inside original hit root.");
            Image? profile = HqPart<Image>("ProfileCard");
            Text? name = HqPart<Text>("ProfileCard/Profile"), level = HqPart<Text>("ProfileCard/SyntheticBoundary");
            object model = hq.GetType().GetField("last", Instance)!.GetValue(hq)!;
            long currentLevel = Convert.ToInt64(Member(Member(Member(model, "State"), "Snapshot"), "Level"));
            Need(profile != null && name != null && level != null, "Actual profile name/level controls are missing.");
            if (profile != null && name != null && level != null)
            {
                Rect card = ScreenRect(profile.rectTransform);
                Need(name.text == "Импульс", "Actual selected hero name must remain visible.");
                Need(name.cachedTextGenerator.lineCount == 1, "The current Impulse fixture name must remain one whole line.");
                Need(level.text == "Уровень " + currentLevel, "Actual snapshot level must be visible; never bake fixture12.");
                Need(name.fontSize == Mathf.RoundToInt(108 * actualScale) && level.fontSize == Mathf.RoundToInt(72 * actualScale),
                    "Header02 uses four-source-pixel text units, not font shrinking to fit.");
                foreach (Text text in new[] { name, level })
                {
                    string paintName = text == name ? "HomeShape27" : "HomeHeaderLevelShape02";
                    Graphic face = profile.transform.Find(paintName).GetComponent<Graphic>();
                    Need((string)Member(face, "FamilyId") == (text == name ? "header-name" : "header-level"), "Independent name/level face role missing.");
                    bool generated = TryCaptionGlyphBounds(text, out Rect glyphs, out int count);
                    Need(text.isActiveAndEnabled && generated && count > 4, text.name + " must render its actual glyphs.");
                    Need(text.preferredHeight <= text.rectTransform.rect.height + 2, text.name + " profile text clips.");
                    Need(ContainsBounds(card, ScreenRect(text.rectTransform)) && generated &&
                        ContainsBounds(ScreenRect(face.rectTransform), glyphs), text.name + " crosses its own reference face.");
                    Need(text.font == Resources.Load<Font>("UiPolish28Home/Fonts/RobotoCondensed-600") &&
                        !text.resizeTextForBestFit &&
                        Mathf.Abs(text.rectTransform.localScale.x - width / 853f / 4f * (text == name ? 99f / 96f : 86f / 83f)) < .0001f &&
                        Mathf.Abs(text.rectTransform.localScale.y - width / 853f / 4f) < .0001f,
                        "Header02 fixed ink calibration/source-unit scaling/real600font must stay exact.");
                    observed.Add(new { control = text.name, text.text, text.fontSize, preferred_height = text.preferredHeight,
                        actual_height = text.rectTransform.rect.height, glyph_bounds = RectangleReceipt(glyphs), face = RectangleReceipt(ScreenRect(face.rectTransform)) });
                }
            }
            var headerRoots = new[] { HqButton("ProfileCard"), HqButton("ProfileOptions"), HqButton("TeamButton") };
            for (int i = 0; i < headerRoots.Length; i++)
            {
                var hitRoot = (RectTransform)headerRoots[i].transform;
                Rect logicalBox = hitRoot.rect;
                Rect box = ScreenRect(hitRoot);
                Need(logicalBox.width >= 48f && logicalBox.height >= 48f && hitRoot.localScale == Vector3.one,
                    "Home29 native header hit root below48 UI units or scaled.");
                for (int j = i + 1; j < headerRoots.Length; j++)
                    Need(!box.Overlaps(ScreenRect((RectTransform)headerRoots[j].transform)), "Home29 header action roots overlap.");
                observed.Add(new { header = headerRoots[i].name, bounds = RectangleReceipt(box), logical_bounds = RectangleReceipt(logicalBox), canvas_scale = hitRoot.GetComponentInParent<Canvas>().scaleFactor });
            }
            Image? logo = HqPart<Image>("HomeLogo29");
            Need(logo != null && logo.isActiveAndEnabled && !logo.raycastTarget && logo.preserveAspect &&
                logo.sprite == Resources.Load<Sprite>("UiHeader02/icons/logo-main-reference"), "Exact main_screen logo asset missing.");
            if (logo != null && name != null && level != null)
            {
                Rect logoBounds = ScreenRect(logo.rectTransform);
                Graphic nameFace = HqPart<Graphic>("ProfileCard/HomeShape27")!;
                Need(!ScreenRect(nameFace.rectTransform).Overlaps(logoBounds), "Grown name face must not cover the reference logo.");
                foreach (Text headerText in new[] { name, level })
                {
                    bool generated = TryCaptionGlyphBounds(headerText, out Rect inkBounds, out int inkCount);
                    Need(generated && inkCount > 4 && !logoBounds.Overlaps(inkBounds),
                        "Header150 " + headerText.name + " actual glyphs intersect logo.");
                    observed.Add(new { header_text = headerText.name, glyph_bounds = RectangleReceipt(inkBounds),
                        logo_bounds = RectangleReceipt(logoBounds), no_overlap = !logoBounds.Overlaps(inkBounds) });
                }
            }
            string[] headerRoles = { "name", "level", "team", "parents" };
            string[] headerFaces = { "ProfileCard/HomeShape27", "ProfileCard/HomeHeaderLevelShape02", "TeamButton/HomeShape27", "ProfileOptions/HomeShape27" };
            Rect[] sourcePaints = { new Rect(112, 110, 195, 44), new Rect(143, 151, 117, 30),
                new Rect(311, 131, 303, 63), new Rect(626, 96, 216, 67) };
            for (int i = 0; i < headerRoles.Length; i++)
            {
                Graphic? shape = HqPart<Graphic>(headerFaces[i]);
                Need(shape != null && !shape.raycastTarget && (string)Member(shape, "FamilyId") == "header-" + headerRoles[i], "Header02 separate paint role " + headerRoles[i]);
                if (shape == null) continue;
                Need((bool)Member(shape, "FaceCapacityFits"), "Header02 actual ink height exceeds its explicit paint face.");
                if (percent == 100)
                {
                    float referenceScale = width / 853f; Rect sourceBox = sourcePaints[i];
                    Rect expectedBox = new Rect(sourceBox.x * referenceScale, height - 32f - sourceBox.yMax * referenceScale,
                        sourceBox.width * referenceScale, sourceBox.height * referenceScale);
                    Rect actualBox = ScreenRect(shape.rectTransform);
                    Need(Mathf.Abs(actualBox.x - expectedBox.x) <= .5f && Mathf.Abs(actualBox.y - expectedBox.y) <= .5f &&
                        Mathf.Abs(actualBox.width - expectedBox.width) <= .5f && Mathf.Abs(actualBox.height - expectedBox.height) <= .5f,
                        "Exact100 paint anchor moved away from main_screen: " + headerRoles[i]);
                }
            }
            string[] assetPaths = { "ProfileCard/Reference-avatar", "HomeLogo29", "ProfileCard/HomeHeaderPencil02", "ProfileOptions/HomeHeaderLock02",
                "TeamButton/HomeHeaderPeople02", "TeamButton/TeamDecoration29-0", "TeamButton/TeamDecoration29-1", "TeamButton/TeamDecoration29-2" };
            string[] assetRoles = { "portrait-main", "logo-main-reference", "pencil", "parents-lock", "team-people",
                "team-portrait-back", "team-portrait-middle", "team-portrait-front" };
            for (int i = 0; i < assetPaths.Length; i++)
            {
                Image? image = HqPart<Image>(assetPaths[i]);
                Need(image != null && image.isActiveAndEnabled && image.preserveAspect && !image.raycastTarget &&
                    image.sprite == Resources.Load<Sprite>("UiHeader02/icons/" + assetRoles[i]), "Exact independent header asset missing: " + assetRoles[i]);
            }
            Text parentsCaption = HqButton("ProfileOptions").GetComponentInChildren<Text>(true);
            Text teamCaption = HqPart<Text>("Team")!;
            Need(parentsCaption.text == "Родителям" && teamCaption.text == "Команда", "Reference action captions must remain full.");
            Need(parentsCaption.fontSize == Mathf.RoundToInt(96 * actualScale) && teamCaption.fontSize == Mathf.RoundToInt(102 * actualScale),
                "Reference action source font bases must not shrink.");
            foreach (Text caption in new[] { parentsCaption, teamCaption })
            {
                Graphic face = HqButton(caption == parentsCaption ? "ProfileOptions" : "TeamButton").transform.Find("HomeShape27").GetComponent<Graphic>();
                float fixedInkScale = caption == parentsCaption ? 114f / 108f : 94f / 92f;
                Need(Mathf.Abs(caption.rectTransform.localScale.x - width / 853f / 4f * fixedInkScale) < .0001f &&
                    Mathf.Abs(caption.rectTransform.localScale.y - width / 853f / 4f) < .0001f && !caption.resizeTextForBestFit,
                    "Action reference ink scale must stay fixed and never fit by font shrinking.");
                bool generated = TryCaptionGlyphBounds(caption, out Rect ink, out int count);
                Need(generated && count > 4 && ContainsBounds(ScreenRect(face.rectTransform), ink) &&
                    caption.preferredHeight <= caption.rectTransform.rect.height + 2, "Reference action full caption clips or leaves paint.");
            }
            Text? careTitle = HqPart<Text>("CareTitle");
            Need(careTitle != null && careTitle.font == Resources.Load<Font>("UiRevision29Home/Fonts/Caveat-600") &&
                careTitle.fontSize == Mathf.RoundToInt(18 * actualScale), "Actual handwritten care role must match Home29.");
            for (int i = 0; i < 4; i++)
            {
                string navName = new[] { "nav-home", "nav-adventures", "nav-games", "nav-friends" }[i];
                Image? nav = HqPart<Image>("Nav" + i + "/Reference-" + navName);
                Need(nav != null && nav.sprite == Resources.Load<Sprite>("UiFinish31Home/icons/" + navName) &&
                    nav.rectTransform.rect.size == new Vector2(36, 36) && !nav.raycastTarget, "Actual Home31 trimmed nav icon missing.");
            }
            Need(heroPreview != null && (string)Member(heroPreview, "PresentationMode") == "animated_home33_calm_b", "Actual renderer must use fullbody framing.");
            object homeLayout = Member(hq, "CurrentLayout");
            float headerBottom34 = (float)Invoke(hq, "HomeHeaderContentBottom34", homeLayout)!;
            Rect firstNeed34 = (Rect)Invoke(homeLayout, "NeedPanel", 0)!;
            Need(Mathf.Abs(firstNeed34.yMin - headerBottom34 - 6f) <= .1f,
                "Header02 needs follow actual header hit/content reserve by6 logical units.");
            Component idle34 = (Component)Member(heroPreview!, "IdlePreview");
            var idleCamera34 = (Camera)Member(idle34, "camera33");
            var idleStage34 = (GameObject)Member(idle34, "stage");
            Bounds union34 = (Bounds)Member(Member(idle34, "Binding"), "framingBounds");
            Vector3 low34 = new Vector3(float.PositiveInfinity, float.PositiveInfinity, 0f);
            Vector3 high34 = new Vector3(float.NegativeInfinity, float.NegativeInfinity, 0f);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = union34.center + Vector3.Scale(union34.extents,
                    new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                Vector3 viewport = idleCamera34.WorldToViewportPoint(idleStage34.transform.TransformPoint(point));
                low34 = Vector3.Min(low34, viewport); high34 = Vector3.Max(high34, viewport);
            }
            Need(low34.x >= .059f && high34.x <= .941f && low34.y >= .034f && high34.y <= .966f,
                "Real CalmB union must stay fully within framing reserves.");
            float expectedFraction34 = Mathf.Min(.9f, union34.size.y * idleCamera34.aspect * .88f / union34.size.x);
            Need(Mathf.Abs(high34.y - low34.y - expectedFraction34) <= .002f,
                "Reference34 projected union height must match actual aspect-limited90percent fit.");
            observed.Add(new { reference34_header_bottom = headerBottom34, needs_top = firstNeed34.y,
                hero_union_fraction = high34.y - low34.y, expected_fraction = expectedFraction34,
                camera_size = idleCamera34.orthographicSize,
                union_min = new { x = union34.min.x, y = union34.min.y, z = union34.min.z },
                union_max = new { x = union34.max.x, y = union34.max.y, z = union34.max.z } });
            string[] icons = { "need-food", "need-energy", "need-mood" };
            for (int i = 0; i < 3; i++)
            {
                Image? card = HqPart<Image>("NeedCard" + i), icon = HqPart<Image>("Reference-" + icons[i]), meter = HqPart<Image>("NeedTrack" + i);
                Text? title = HqPart<Text>("Need" + i);
                Need(card != null && icon != null && meter != null && title != null, "Need row" + i + " controls missing.");
                if (card == null || icon == null || meter == null || title == null) continue;
                Rect panelBounds = ScreenRect(card.rectTransform), titleBounds = ScreenRect(title.rectTransform),
                    iconBounds = ScreenRect(icon.rectTransform), meterBounds = ScreenRect(meter.rectTransform);
                // Pinned96x96 source alpha>=128 bounds: food/energy[23,20..73,76], mood[20,25..76,73].
                // Transparent sprite padding is not painted ink and may surround the reserved22/24 optical box.
                Rect iconInk = i < 2 ? new Rect(iconBounds.x + iconBounds.width * 23f / 96f,
                    iconBounds.y + iconBounds.height * 20f / 96f, iconBounds.width * 50f / 96f, iconBounds.height * 56f / 96f) :
                    new Rect(iconBounds.x + iconBounds.width * 20f / 96f, iconBounds.y + iconBounds.height * 23f / 96f,
                        iconBounds.width * 56f / 96f, iconBounds.height * 48f / 96f);
                Need(icon.sprite == Resources.Load<Sprite>("UiFinish25Home/icons/" + icons[i]) && !icon.raycastTarget,
                    "Optical bounds apply only to the exact existing need sprite and noninteractive image.");
                Need(title.isActiveAndEnabled && icon.isActiveAndEnabled && meter.isActiveAndEnabled, "Need row" + i + " must be visible.");
                Need(title.fontSize == Mathf.RoundToInt(11 * actualScale), "Need size must match the Beta33 11/16.5 rounded16 designer role.");
                Need(title.font == Resources.Load<Font>("UiPolish28Home/Fonts/RobotoCondensed-600") && title.fontStyle == FontStyle.Normal,
                    "Need must use exact naturally condensed600 face without synthetic weight.");
                Need(!title.text.Contains("\n"), "Need word must remain whole at its existing font size.");
                Need(TryCaptionGlyphBounds(title, out Rect actualTitleGlyphs, out int actualTitleCount) && actualTitleCount > 4 &&
                    ContainsBounds(panelBounds, actualTitleGlyphs), "Actual post-tracking need glyphs must remain inside the original card.");
                Need(title.preferredHeight <= title.rectTransform.rect.height + 2, "Need title" + i + " clips.");
                Need(ContainsBounds(panelBounds, titleBounds) && ContainsBounds(panelBounds, iconInk) && ContainsBounds(panelBounds, meterBounds),
                    "Need row" + i + " leaves its panel.");
                Need(!actualTitleGlyphs.Overlaps(iconInk) && !titleBounds.Overlaps(meterBounds) && !iconInk.Overlaps(meterBounds),
                    "Need title/icon/meter intersect in row" + i);
                float declaredIcon = (actualScale > 1.25f ? 28f : 26f) * (96f / 56f);
                Need(icon.preserveAspect && Mathf.Abs(icon.rectTransform.rect.width - declaredIcon) <= .1f &&
                    Mathf.Abs(icon.rectTransform.rect.height - declaredIcon) <= .1f && Mathf.Abs(meter.rectTransform.rect.height - 8) <= .1f,
                    "Need icon/meter declared dimensions or aspect changed.");
                observed.Add(new { row = i, title = RectangleReceipt(titleBounds), icon = RectangleReceipt(iconBounds), optical_ink = RectangleReceipt(iconInk), meter = RectangleReceipt(meterBounds), panel = RectangleReceipt(panelBounds) });
            }
            string[] routeFonts = { "RubikItalic-900", "Rubik-800", "Rubik-700", "Rubik-700" };
            int[] routeSizes = { 22, 20, 18, 18 };
            string[] routeCopy = { "Гулять", "На арену", "Истории", "Задачи" };
            for (int i = 0; i < 4; i++)
            {
                Button route = HqButton("Route" + i); Text caption = route.GetComponentInChildren<Text>(true);
                Need(caption.text == routeCopy[i], "Route actual accessible copy must remain unchanged.");
                Need(caption.font == Resources.Load<Font>("UiPolish28Home/Fonts/" + routeFonts[i]) && caption.fontStyle == FontStyle.Normal,
                    "Route must use its exact static face; no syntheticBold/Italic.");
                Need(caption.fontSize == Mathf.RoundToInt(routeSizes[i] * actualScale) && !caption.resizeTextForBestFit,
                    "Route must retain declared designer role at actual textscale.");
                Need(caption.transform.localScale == Vector3.one, "At rest route glyphs are not geometrically squeezed.");
                Need(caption.preferredHeight <= caption.rectTransform.rect.height,
                    "Route" + i + " must allocate the full generated text height, including every wrapped line.");
                bool generated = TryCaptionGlyphBounds(caption, out Rect glyphBounds, out int glyphCount);
                Need(generated && glyphCount > 4 && ContainsBounds(ScreenRect((RectTransform)route.transform), glyphBounds),
                    "Route" + i + " actual post-outline glyphs must remain inside unchanged Buttonroot.");
                Graphic shape = route.transform.Find("HomeShape27").GetComponent<Graphic>();
                Mesh ink = caption.canvasRenderer.GetMesh(); bool insidePaint = ink != null;
                bool recordNarrowWalk = i == 0 && width == 320 && percent == 150;
                var actualInkVertices = new List<object>();
                var recordedVertexIndices = new HashSet<int>();
                int outsideInkVertices = 0;
                if (ink != null)
                {
                    Vector3[] points = ink.vertices; int[] indices = ink.triangles;
                    for (int index = 0; index + 2 < indices.Length; index += 3)
                    {
                        Vector3 a = points[indices[index]], b = points[indices[index + 1]], c = points[indices[index + 2]];
                        if (Vector3.Cross(b - a, c - a).sqrMagnitude < .00000001f) continue;
                        for (int corner = 0; corner < 3; corner++)
                        {
                            int vertexIndex = indices[index + corner];
                            Vector3 world = caption.rectTransform.TransformPoint(points[vertexIndex]);
                            Vector3 local = shape.rectTransform.InverseTransformPoint(world);
                            bool inside = (bool)Invoke(shape, "ContainsLocalPoint", (Vector2)local, 2f)!;
                            insidePaint &= inside;
                            if (recordNarrowWalk && recordedVertexIndices.Add(vertexIndex))
                            {
                                Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, world);
                                if (!inside) outsideInkVertices++;
                                actualInkVertices.Add(new { vertex = vertexIndex, first_triangle = index / 3,
                                    x = local.x, y = local.y,
                                    x_R = local.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                                    y_R = local.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                                    screen_x = screen.x, screen_y = screen.y, inside_painted_face = inside });
                            }
                        }
                    }
                }
                if (recordNarrowWalk)
                {
                    Component skin = root!.GetComponent(LoadedType(SkinType));
                    var originalInk = (IEnumerable<Vector2>)Member(skin, "narrowWalkOriginalInk");
                    Vector2 placement = (Vector2)Member(skin, "narrowWalkPlacementDelta");
                    var paintedContour = (IEnumerable<Vector2>)Member(shape, "contour");
                    WriteNew(Path.Combine(folder, "narrow-walk-actual-vertices.json"), new {
                        source = "actual CanvasRenderer mesh after tracking/Shadow/Outline; nondegenerate referenced vertices",
                        control = route.name, caption.text, caption.fontSize, caption.lineSpacing,
                        root_rect = RectangleReceipt(ScreenRect((RectTransform)route.transform)),
                        shape_rect = RectangleReceipt(ScreenRect(shape.rectTransform)),
                        shape_local_rect = RectangleReceipt(shape.rectTransform.rect),
                        source_character_map = (IEnumerable<int>)Member(caption.GetComponent(LoadedType("Dvoroviki.Headquarters.Client.HomeShape27TextTracking")), "characterMap"),
                        source_glyph_quad_count = caption.cachedTextGenerator.verts.Count / 4,
                        declared_tolerance = 2f, vertices = actualInkVertices, outside_vertices = outsideInkVertices,
                        original_post_effect_vertices = originalInk.Select(point => new { x = point.x, y = point.y,
                            inside_painted_face = (bool)Invoke(shape, "ContainsLocalPoint", point, 2f)! }).ToArray(),
                        contour_top_left_coordinates = paintedContour.Select(point => new { x = point.x, y = point.y }).ToArray(),
                        placement = new { x = placement.x, y = placement.y,
                            found = (bool)Member(skin, "narrowWalkPlacementFound") },
                        inside_painted_face = insidePaint, accepted = false });
                    TestContext.WriteLine("Narrow Walk actual vertices=" + actualInkVertices.Count + " outside=" + outsideInkVertices);
                    Need(actualInkVertices.Count > 4, "Narrow Walk actual post-effect geometry must be recorded.");
                }
                Need(insidePaint, "Route" + i + " actual lettering including depth must fit its unchanged curvedface.");
                observed.Add(new { control = route.name, caption.text, font = caption.font == null ? null : caption.font.name,
                    caption.fontSize, caption.lineSpacing, preferred_height = caption.preferredHeight,
                    caption_rect = RectangleReceipt(ScreenRect(caption.rectTransform)),
                    root_rect = RectangleReceipt(ScreenRect((RectTransform)route.transform)),
                    shape_rect = RectangleReceipt(ScreenRect(shape.rectTransform)),
                    glyph_bounds = RectangleReceipt(glyphBounds), inside_painted_face = insidePaint,
                    effects = caption.GetComponents<Shadow>().Select(effect => new {
                        type = effect.GetType().Name, effect.enabled,
                        offset = new { x = effect.effectDistance.x, y = effect.effectDistance.y,
                            x_R = effect.effectDistance.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                            y_R = effect.effectDistance.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) },
                        color = new { r = effect.effectColor.r, g = effect.effectColor.g, b = effect.effectColor.b, a = effect.effectColor.a },
                        effect.useGraphicAlpha }).ToArray() });
            }
            if (failures.Count > 0)
            {
                TestContext.WriteLine("C08 actual bounds failures: " + string.Join("\n", failures));
                yield return CaptureDiagnostic("C08-profile-needs-nav", null, new { failures, observed });
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        private IEnumerator CheckC08LongNotice()
        {
            const string notice = "Новый раздел пока не открылся. Старый прогресс доступен.";
            long count = CareCount();
            Invoke(hq, "ReportLocalNotice", notice); yield return Stable(); camera.Render();
            Text? status = HqPart<Text>("Status");
            bool active = status != null && status.isActiveAndEnabled && status.text.Contains(notice);
            bool fits = status != null && status.preferredHeight <= status.rectTransform.rect.height + 2 &&
                ContainsBounds(new Rect(0, 24, width, height - 56), ScreenRect(status.rectTransform));
            bool zones = (bool)Invoke(hq, "FeedbackZonesDoNotOverlap")!;
            bool layout = (bool)Member(hq, "LayoutFits");
            if (!active || !fits || !zones || !layout || CareCount() != count)
                yield return CaptureDiagnostic("C08-long-notice", null, new
                {
                    notice, actual_status = status == null ? null : status.text, active, fits, zones, layout,
                    preferred_height = status == null ? (float?)null : status.preferredHeight,
                    actual_height = status == null ? (float?)null : status.rectTransform.rect.height
                });
            Assert.IsTrue(active, "Known safe long notice must be the actual visible Status.");
            Assert.IsTrue(fits, "Known long Status must fit the safe rectangle at actual font size.");
            Assert.IsTrue(zones, "Status/feedback zones must not overlap.");
            Assert.IsTrue(layout); Assert.AreEqual(count, CareCount());
            Invoke(hq, "SetActivityPresentation", false); yield return Stable();
            bool cleared = status != null && !status.text.Contains(notice);
            bool restoredLayout = (bool)Member(hq, "LayoutFits");
            if (!cleared || !restoredLayout || CareCount() != count)
                yield return CaptureDiagnostic("C08-clear-notice", null, new { cleared, restoredLayout, care_count = CareCount(), expected_care_count = count });
            Assert.IsTrue(cleared, "Existing HQ return must clear the in-memory notice.");
            Assert.AreEqual(count, CareCount(), "Notice/clear must not repeat care or mutate its count.");
            Assert.IsTrue(restoredLayout);
        }

        private IEnumerator CheckHqInstallAndCare()
        {
            Type skin = LoadedType(SkinType);
            Assert.AreEqual(1, root!.GetComponents(skin).Length, "Actual sceneLoaded must install the game skin before fixture calls.");
            MethodInfo install = skin.GetMethod("Install", BindingFlags.Public | BindingFlags.Static)!;
            Button[] buttons = root!.GetComponentsInChildren<Button>(true);
            var listeners = buttons.Select(button => button.onClick).ToArray();
            var captions = buttons.Select(button => button.GetComponentInChildren<Text>(true)).ToArray();
            var rects = captions.Select(text => text == null ? Vector2.zero : text.rectTransform.sizeDelta).ToArray();
            install.Invoke(null, new object[] { hq }); install.Invoke(null, new object[] { hq });
            yield return Stable();
            Assert.AreEqual(1, root.GetComponents(skin).Length);
            foreach (string name in new[] { "Route0", "Route1", "Route2", "Route3" })
                Assert.AreEqual(1, HqButton(name).GetComponentsInChildren<Image>(true).Count(image => image.name == "UI24RouteIcon"));
            for (int i = 0; i < buttons.Length; i++)
            {
                Assert.AreSame(listeners[i], buttons[i].onClick);
                if (captions[i] != null) Assert.AreEqual(rects[i], captions[i].rectTransform.sizeDelta);
            }
            int careIndex = (width == 360 ? 0 : 2) + (percent == 150 ? 1 : 0);
            Text idleStatus = HqPart<Text>("Status")!;
            Text reaction = HqPart<Text>("Reaction")!;
            GameObject feedback = root.transform.Find("HeadquartersB0Canvas/HomeFeedbackPanel25").gameObject;
            Assert.IsFalse(idleStatus.gameObject.activeSelf);
            Assert.IsFalse(feedback.activeSelf, "Saved idle does not reserve a slab over the hero.");
            float idleHeroHeight = heroPreview!.GetComponent<RectTransform>().rect.height;
            long count = CareCount(); Click(HqButton("Care" + careIndex)); yield return Stable();
            Assert.AreEqual(count + 1, CareCount(), "Repeated Install must not grow care callbacks.");
            Assert.IsFalse(idleStatus.gameObject.activeSelf); Assert.IsTrue(reaction.gameObject.activeSelf);
            Assert.IsTrue(feedback.activeSelf);
            yield return Capture("00-care-feedback", "HQ", reaction);
            yield return new WaitForSecondsRealtime(6.1f); yield return Stable();
            Assert.IsFalse(reaction.gameObject.activeSelf); Assert.IsFalse(feedback.activeSelf);
            Assert.AreEqual(idleHeroHeight, heroPreview.GetComponent<RectTransform>().rect.height, .01f);
            Assert.AreEqual(count + 1, CareCount());
            camera.Render();
            foreach (Image icon in root.GetComponentsInChildren<Image>(true).Where(image => image.name == "UI24RouteIcon"))
            {
                Assert.IsFalse(icon.raycastTarget);
                if (percent == 150) Assert.IsFalse(icon.gameObject.activeSelf);
                if (icon.isActiveAndEnabled)
                {
                    Text caption = icon.transform.parent.GetComponentInChildren<Text>(true);
                    bool generated = TryCaptionGlyphBounds(caption, out Rect glyphs, out int vertexCount);
                    bool overlapAtGuard = generated && ScreenRect(icon.rectTransform).Overlaps(glyphs);
                    if (!generated || overlapAtGuard)
                        yield return CaptureDiagnostic("route-icon-" + icon.transform.parent.name, null, new
                        {
                            caption = caption.text, caption.fontSize, caption.pixelsPerUnit, vertex_count = vertexCount,
                            preferred_width = caption.preferredWidth, icon_bounds = RectangleReceipt(ScreenRect(icon.rectTransform)),
                            glyph_bounds = RectangleReceipt(glyphs), caption_bounds = RectangleReceipt(ScreenRect(caption.rectTransform))
                        });
                    Assert.Greater(vertexCount, 4, "The current visible caption must have generated glyph geometry.");
                    Assert.IsFalse(overlapAtGuard, icon.name + " covers generated caption glyphs.");
                }
            }
        }

        private IEnumerator CheckModuleDecorations()
        {
            camera.Render();
            foreach (string module in new[] { "move", "impulse", "shield", "repair", "dash" })
            {
                Button button = PanelButton("Draft20Module-" + module);
                if (percent == 150)
                {
                    Arrange(button.name); yield return Stable();
                    camera.Render();
                    AssertVisible(button, panel.CurrentPage);
                }
                Text text = button.GetComponentInChildren<Text>(true);
                Vector2 originalSize = text.rectTransform.sizeDelta, originalPosition = text.rectTransform.anchoredPosition;
                int fontSize = text.fontSize; string caption = text.text; var callback = button.onClick;
                UIReference24ModuleIcon.Attach(button, module); UIReference24ModuleIcon.Attach(button, module);
                yield return null;
                Assert.AreEqual(1, button.GetComponents<UIReference24ModuleIcon>().Length);
                Image icon = button.GetComponentsInChildren<Image>(true).Single(image => image.name == "UI24ModuleIcon");
                Assert.IsFalse(icon.raycastTarget); Assert.IsTrue(icon.preserveAspect);
                Assert.AreEqual(originalSize, text.rectTransform.sizeDelta); Assert.AreEqual(originalPosition, text.rectTransform.anchoredPosition);
                Assert.AreEqual(fontSize, text.fontSize); Assert.AreEqual(caption, text.text); Assert.AreSame(callback, button.onClick);
                if (icon.isActiveAndEnabled)
                {
                    if (percent == 150) { Canvas.ForceUpdateCanvases(); camera.Render(); }
                    AssertNoCaptionOverlap(icon, text);
                }
            }
            Assert.AreEqual(1, PanelButton("Draft20Module-dash").GetComponents<UIReference24ModuleIcon>().Length);
            string[] installed = ((AutomaticsBlueprint)Field("draft20Blueprint").GetValue(panel)!).modules;
            foreach (string module in new[] { "move", "impulse", "shield", "repair", "dash" })
            {
                Image surface = PanelButton("Draft20Module-" + module).GetComponent<Image>();
                Assert.AreSame(Resources.Load<Sprite>("UiAutomaticsFinish26/skins/" +
                    (installed.Contains(module) ? "ivory-selected" : "ivory-button")), surface.sprite);
                Assert.AreSame(surface, surface.GetComponent<Button>().targetGraphic);
                Assert.IsTrue(surface.raycastTarget);
                Transform expandedPlate = surface.transform.Find("Auto26MaterialPlate");
                Assert.IsTrue(expandedPlate == null || !expandedPlate.gameObject.activeSelf);
                Image moduleIcon = surface.GetComponentsInChildren<Image>(true).Single(value => value.name == "UI24ModuleIcon");
                Assert.AreSame(Resources.Load<Sprite>("UiFinish31/modules/" + module), moduleIcon.sprite);
                Assert.AreEqual(new Vector2(percent == 150 ? 56 : 43, percent == 150 ? 56 : 45), moduleIcon.rectTransform.rect.size);
            }
        }

        private long CareCount()
        {
            object model = hq.GetType().GetField("last", Instance)!.GetValue(hq)!;
            return Convert.ToInt64(Member(Member(Member(model, "State"), "Snapshot"), "CareEventCount"));
        }

        private Button HqButton(string name) => root!.transform.Find("HeadquartersB0Canvas/" + name).GetComponent<Button>();
        private Button PanelButton(string name) => panel.GetComponentsInChildren<Button>(false).Single(button => button.name == name);
        private Component Find(string name) => panel.GetComponentsInChildren<RectTransform>(false).Single(value => value.name == name);
        private string Caption(string name) => PanelButton(name).GetComponentInChildren<Text>(true).text;
        private static void Click(Button button)
        {
            Assert.IsTrue(button.gameObject.activeInHierarchy && button.IsInteractable(), button.name + " must be an available current control.");
            button.onClick.Invoke();
        }
        private IEnumerator Press(string name)
        {
            Arrange(name); yield return null; Click(PanelButton(name)); yield return Stable();
        }
        private IEnumerator Stable()
        {
            for (int i = 0; i < 300 && panel != null && panel.Busy; i++) yield return null;
            Assert.IsTrue(panel == null || !panel.Busy, "Current operation must finish.");
            for (int i = 0; i < 5; i++) yield return null;
        }

        // Copied from feedback21/Draft20 pre-interaction navigation. Capture never invokes it.
        private void Arrange(string name)
        {
            Transform selected = Find(name).transform;
            ScrollRect scroll = selected.GetComponentInParent<ScrollRect>();
            if (scroll == null || !selected.IsChildOf(scroll.content)) return;
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4]; ((RectTransform)selected).GetWorldCorners(corners);
            float top = -scroll.content.InverseTransformPoint(corners[1]).y;
            scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(top - 12, 0,
                Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
        }

        private void CreateCamera()
        {
            cameraHost = new GameObject("UI24FullCanvasCamera"); camera = cameraHost.AddComponent<Camera>();
            camera.orthographic = true; camera.orthographicSize = height / 2f; camera.aspect = width / (float)height;
            camera.nearClipPlane = .01f; camera.farClipPlane = 10; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(12, 33, 63, 255);
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            target.Create(); camera.targetTexture = target;
        }
        private void BindCanvas(Canvas canvas, float scaleFactor)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = scaleFactor;
            Canvas.ForceUpdateCanvases();
        }
        private void AssertOffline()
        {
            Assert.IsFalse(panel.Busy); Assert.AreEqual(string.Empty, panel.LastErrorCode);
            foreach (string field in new[] { "api", "credentials", "match" }) Assert.IsNull(Field(field).GetValue(panel), field);
        }
        private void AssertWorkshop()
        {
            AssertOffline(); Assert.IsNotNull(panel.GetComponent<AutomaticsWorkshopView>());
            AssertPreview((RawImage)Find("AutomaticsLive3D").GetComponent<RawImage>());
            var workshop = panel.GetComponent<AutomaticsWorkshopView>();
            var world = (GameObject)typeof(AutomaticsWorkshopView).GetField("world", Instance)!.GetValue(workshop)!;
            Assert.Greater(world.GetComponentsInChildren<Renderer>(false).Length, 0, "Actual procedural robot/scene must be present.");
        }
        private static void AssertPreview(RawImage image)
        {
            Assert.IsTrue(image.isActiveAndEnabled); Assert.IsFalse(image.raycastTarget);
            Assert.IsInstanceOf<RenderTexture>(image.texture); Assert.IsTrue(((RenderTexture)image.texture).IsCreated());
        }

        private Rect ScreenRect(RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Vector2 lower = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 upper = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
        }
        private void AssertVisible(Component component, string page)
        {
            Rect bounds = ScreenRect((RectTransform)component.transform);
            ScrollRect? ownerScroll = component.GetComponentInParent<ScrollRect>();
            Rect allowed = page == "HQ" ? new Rect(0, 24, width, height - 56) :
                ownerScroll != null && component.transform.IsChildOf(ownerScroll.content) ?
                ScreenRect(ownerScroll.viewport) : new Rect(0, 0, width, height);
            Assert.Greater(bounds.width, 0); Assert.Greater(bounds.height, 0);
            Assert.GreaterOrEqual(bounds.xMin + 2, allowed.xMin, component.name);
            Assert.LessOrEqual(bounds.xMax - 2, allowed.xMax, component.name);
            if (component.name == "ReadingStoryBody20" && bounds.height > allowed.height)
            {
                // A scroll body may exceed the viewport; its width and visible leading portion must fit.
                Assert.LessOrEqual(bounds.yMax - 2, allowed.yMax, component.name);
                Assert.GreaterOrEqual(Mathf.Min(bounds.yMax, allowed.yMax) - Mathf.Max(bounds.yMin, allowed.yMin), 80);
                return;
            }
            Assert.GreaterOrEqual(bounds.yMin + 2, allowed.yMin, component.name);
            Assert.LessOrEqual(bounds.yMax - 2, allowed.yMax, component.name);
            Text? text = component.GetComponent<Text>() ?? component.GetComponentInChildren<Text>();
            if (text != null) Assert.LessOrEqual(text.preferredHeight, text.rectTransform.rect.height + 2, component.name + " text clips.");
        }
        private void AssertNoCaptionOverlap(Image icon, Text text)
        {
            // Check actual generated glyph bounds, not the full-width transparent Text hit rectangle.
            TryCaptionGlyphBounds(text, out Rect glyphs, out int vertexCount);
            Assert.Greater(vertexCount, 4, "The current visible caption must have generated glyph geometry.");
            Assert.IsFalse(ScreenRect(icon.rectTransform).Overlaps(glyphs), icon.name + " covers generated caption glyphs.");
        }

        private bool TryCaptionGlyphBounds(Text text, out Rect bounds, out int vertexCount)
        {
            // Read the renderer mesh after tracking/Shadow effects. Cached TextGenerator vertices are pre-effect.
            Mesh mesh = text.canvasRenderer.GetMesh();
            bounds = Rect.zero; vertexCount = mesh == null ? 0 : mesh.vertexCount;
            if (mesh == null || vertexCount <= 4) return false;
            Vector3[] vertices = mesh.vertices; int[] triangles = mesh.triangles;
            var lower = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var upper = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            bool hasGeometry = false;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < .00000001f) continue;
                for (int corner = 0; corner < 3; corner++)
                {
                    Vector3 world = text.rectTransform.TransformPoint(vertices[triangles[i + corner]]);
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, world);
                    lower = Vector2.Min(lower, point); upper = Vector2.Max(upper, point); hasGeometry = true;
                }
            }
            if (!hasGeometry) return false;
            bounds = Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
            return true;
        }

        private IEnumerator Capture(string name, string page, params Component[] visible)
        {
            // Same full production Canvas camera/RenderTexture/ReadPixels as feedback21.
            // No Arrange, Reveal, scroll reset or layout correction: preserve actual Save callback viewport.
            yield return Stable();
            if (panel != null && panel.IsOpen) AssertOffline();
            float requestedScale = percent / 100f;
            float actualHqScale = (float)Member(hq, "TextScale");
            float? actualR1Scale = panel != null ? (float)Field("scale").GetValue(panel)! : (float?)null;
            Text? readerBackLabel = page == "story-page" ? PanelButton("Back").transform.Find("Label").GetComponent<Text>() : null;
            RectTransform? readerToolbar = page == "story-page" ? (RectTransform)Find("ReadingSizeControls29").transform : null;
            RenderTexture? previous = RenderTexture.active;
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            int distinctColors = 0;
            try
            {
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                distinctColors = pixels.GetPixels32().Select(color => ((int)color.r << 16) | ((int)color.g << 8) | color.b).Distinct().Take(65).Count();
                byte[] bytes = pixels.EncodeToPNG();
                using var sha = SHA256.Create();
                string pngSha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                using (var stream = new FileStream(Path.Combine(folder, name + ".png"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(bytes, 0, bytes.Length);
                WriteNew(Path.Combine(folder, name + ".json"), new
                {
                    width, height, requested_text_percent = percent, requested_font_scale = requestedScale,
                    actual_hq_text_scale = actualHqScale, actual_r1_text_scale = actualR1Scale,
                    actual_hq_profile = Member(hq, "selectedLayout").ToString(), shape_contract = "home36-r5-header02-8df175bb", typography_contract = "header02-reference-sourcepixel-fonts",
                    actual_font_scale = page == "HQ" ? actualHqScale : actualR1Scale,
                    hq_canvas_scale = 1, r1_canvas_scale = width / 360f,
                    page, visible = visible.Select(value => value.name).ToArray(),
                    reader_header = readerBackLabel == null ? null : new {
                        caption = readerBackLabel.text, font_size = readerBackLabel.fontSize,
                        preferred_width = readerBackLabel.preferredWidth, preferred_height = readerBackLabel.preferredHeight,
                        back_bounds = RectangleReceipt(ScreenRect((RectTransform)PanelButton("Back").transform)),
                        label_bounds = RectangleReceipt(ScreenRect(readerBackLabel.rectTransform)),
                        padding = new { left = readerBackLabel.rectTransform.offsetMin.x, right = -readerBackLabel.rectTransform.offsetMax.x,
                            bottom = readerBackLabel.rectTransform.offsetMin.y, top = -readerBackLabel.rectTransform.offsetMax.y },
                        title_bounds = RectangleReceipt(ScreenRect(((Text)Field("heading").GetValue(panel)!).rectTransform)),
                        toolbar_bounds = RectangleReceipt(ScreenRect(readerToolbar!)) },
                    input_seam = "synthetic EventSystem pointer/focus; not physical input",
                    synthetic_replay = page == "auto-replay",
                    source = "actual production Canvas/camera/RenderTexture/ReadPixels", bytes = bytes.Length,
                    sha256 = pngSha256,
                    distinct_colors_capped_at65 = distinctColors, layout_checks = "evaluated after writing; see NUnit and case diagnostics",
                    source_packet = "Beta33-Home-Idle-Book-Auto", proof_session = Session,
                    fixture_source_sha256 = fixtureSourceSha, presentation_source_sha256 = presentationSourceSha,
                    viewport_moved_by_capture = false, synthetic_local_storage = true, network = false, device = false,
                    screen = new { width = Screen.width, height = Screen.height, safe_area = new
                        { x = Screen.safeArea.x, y = Screen.safeArea.y, width = Screen.safeArea.width, height = Screen.safeArea.height } },
                    scroll_body_may_extend_below_viewport = visible.Any(value => value.name == "ReadingStoryBody20"),
                    hq_simulated_insets = new { top = 32, bottom = 24 }, actual_models = true, visual_acceptance = "PENDING"
                });
                frames++;
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
            // Preserve the actual failing frame too; validation never fixes or overwrites it.
            Assert.That(actualHqScale, Is.EqualTo(requestedScale).Within(.0001f), "Actual HQ text scale must match the requested matrix case.");
            if (actualR1Scale.HasValue)
                Assert.That(actualR1Scale.Value, Is.EqualTo(requestedScale).Within(.0001f), "Actual R1 text scale must match the requested matrix case.");
            Assert.Greater(distinctColors, 64, name + " must contain a rendered full UI frame.");
            if (panel != null && panel.IsOpen)
            {
                AssertVisible(PanelButton("Back"), panel.CurrentPage);
                if (readerBackLabel != null)
                {
                    Assert.AreEqual("←", readerBackLabel.text);
                    Assert.AreEqual(Mathf.RoundToInt(20 * requestedScale), readerBackLabel.fontSize, "Reader Back keeps its actual font size.");
                }
                if (panel.CurrentPage == "auto-local-draft20")
                {
                    AssertVisible(PanelButton("Draft20Save"), panel.CurrentPage);
                    AssertVisible(Find("AutoSaveState31"), panel.CurrentPage);
                }
                var heading = (Text)Field("heading").GetValue(panel)!;
                AssertVisible(heading, panel.CurrentPage);
                foreach (Text visibleHeading in panel.GetComponentsInChildren<Text>(false))
                    if (visibleHeading.name == "BookChapterHeading28" || visibleHeading.name == "BookMode28" || visibleHeading.name == "AutoChapterTitle28")
                    {
                        bool stageTitle = visibleHeading.name == "AutoChapterTitle28" && panel.CurrentPage == "auto-local-draft20";
                        ScrollRect? titleOwner = visibleHeading.GetComponentsInParent<ScrollRect>(true)
                            .FirstOrDefault(owner => visibleHeading.transform.IsChildOf(owner.content));
                        bool scrollingStageTitle = stageTitle && titleOwner != null;
                        if (stageTitle && titleOwner == null)
                        {
                            // Current Auto32 deliberately owns this header in SafeArea, outside every scroller.
                            var actualSafe = (RectTransform)Field("safeRoot").GetValue(panel)!;
                            Assert.AreSame(actualSafe, visibleHeading.transform.parent.parent);
                            Assert.AreEqual("AutoHeadingPlate28", visibleHeading.transform.parent.name);
                            if (name == "03-workshop-robot-budget")
                            {
                                var actualScroll = (ScrollRect)Field("scroll").GetValue(panel)!;
                                Assert.IsTrue(actualScroll.viewport.GetComponent<RectMask2D>() != null ||
                                    actualScroll.viewport.GetComponent<Mask>() != null);
                                Transform actualStage = Find("AutomaticsLive3DFrame").transform;
                                Assert.IsTrue(actualStage.IsChildOf(actualScroll.content));
                                Rect viewport = ScreenRect(actualScroll.viewport), stageRect = ScreenRect((RectTransform)actualStage);
                                Assert.Greater(Mathf.Min(stageRect.xMax, viewport.xMax) - Mathf.Max(stageRect.xMin, viewport.xMin), 0f);
                                Assert.Greater(Mathf.Min(stageRect.yMax, viewport.yMax) - Mathf.Max(stageRect.yMin, viewport.yMin), 0f);
                                WriteNew(Path.Combine(folder, name + "-stage-clip.json"), new {
                                    stage = RectangleReceipt(stageRect), viewport = RectangleReceipt(viewport),
                                    title = RectangleReceipt(ScreenRect(visibleHeading.rectTransform)),
                                    title_fixed_in_safe_root = true, capture_moves_viewport = false });
                            }
                        }
                        if (scrollingStageTitle)
                        {
                            // Arrange(AutomaticsBudget) legitimately scrolls the stage title above the mask.
                            // Check painted/clipped space, not its unmasked rectangle behind the fixed toolbar.
                            ScrollRect stageScroll = titleOwner!;
                            Assert.IsTrue(visibleHeading.transform.IsChildOf(stageScroll.content));
                            Assert.IsTrue(stageScroll.viewport.GetComponent<RectMask2D>() != null ||
                                stageScroll.viewport.GetComponent<Mask>() != null, "Scrolling title requires the actual viewport mask.");
                            if (name != "03-workshop-robot-budget") continue;
                            Rect viewportBounds = ScreenRect(stageScroll.viewport);
                            Rect stageBounds = ScreenRect((RectTransform)Find("AutomaticsLive3DFrame").transform);
                            Assert.Greater(Mathf.Min(stageBounds.xMax, viewportBounds.xMax) - Mathf.Max(stageBounds.xMin, viewportBounds.xMin), 0f);
                            Assert.Greater(Mathf.Min(stageBounds.yMax, viewportBounds.yMax) - Mathf.Max(stageBounds.yMin, viewportBounds.yMin), 0f);
                            Rect titleBounds = ScreenRect(visibleHeading.rectTransform);
                            float left = Mathf.Max(titleBounds.xMin, viewportBounds.xMin), right = Mathf.Min(titleBounds.xMax, viewportBounds.xMax);
                            float bottom = Mathf.Max(titleBounds.yMin, viewportBounds.yMin), top = Mathf.Min(titleBounds.yMax, viewportBounds.yMax);
                            bool titlePaintVisible = right > left && top > bottom;
                            if (titlePaintVisible)
                                Assert.IsFalse(Rect.MinMaxRect(left, bottom, right, top).Overlaps(ScreenRect((RectTransform)PanelButton("Back").transform)),
                                    "Visible clipped stage title must not overlap the fixed Back control.");
                            Assert.LessOrEqual(visibleHeading.preferredHeight, visibleHeading.rectTransform.rect.height + 2,
                                "Stage title must retain enough local height even while scrolled out.");
                            WriteNew(Path.Combine(folder, name + "-stage-clip.json"), new {
                                stage = RectangleReceipt(stageBounds), viewport = RectangleReceipt(viewportBounds), title = RectangleReceipt(titleBounds),
                                title_paint_visible = titlePaintVisible, scroll = new { x = stageScroll.content.anchoredPosition.x, y = stageScroll.content.anchoredPosition.y },
                                clipped_title_may_leave_viewport = true, fixed_toolbar_checked_separately = true });
                            continue;
                        }
                        AssertVisible(visibleHeading, panel.CurrentPage);
                        Assert.IsFalse(ScreenRect(visibleHeading.rectTransform).Overlaps(ScreenRect((RectTransform)PanelButton("Back").transform)),
                            "Actual Book/Auto heading must not overlap Back.");
                    }
                Assert.IsFalse(ScreenRect(heading.rectTransform).Overlaps(ScreenRect((RectTransform)PanelButton("Back").transform)),
                    "Page title and Back must not overlap.");
            }
            foreach (Component component in visible) AssertVisible(component, page);
        }

        private static object RectangleReceipt(Rect value) => new { x = value.x, y = value.y, width = value.width, height = value.height };

        private IEnumerator CaptureDiagnostic(string reason, bool? readinessAtGuard = null, object? observation = null)
        {
            // Same owned camera/ReadPixels; no geometry correction and no accepted-model claim.
            bool ready = heroPreview != null && (bool)Member(heroPreview, "IsReady");
            bool rig = heroPreview != null && (bool)Member(heroPreview, "HasOwnedRig");
            bool heroCamera = heroPreview != null && (bool)Member(heroPreview, "HasOwnedCamera");
            long triangles = heroPreview == null ? 0 : (long)Member(heroPreview, "LastModelTriangleCount");
            RenderTexture? previous = RenderTexture.active;
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            string name = "NOT_ACCEPTED-" + (diagnosticFrames + 1) + "-" + reason;
            try
            {
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                byte[] bytes = pixels.EncodeToPNG();
                using var sha = SHA256.Create();
                string digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                using (var stream = new FileStream(Path.Combine(folder, name + ".png"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(bytes, 0, bytes.Length);
                WriteNew(Path.Combine(folder, name + ".json"), new
                {
                    classification = "NOT_ACCEPTED_DIAGNOSTIC", reason, captured_before_assert = true,
                    width, height, requested_text_percent = percent, normal_after_frames_written = frames,
                    actual_hq_text_scale = (float)Member(hq, "TextScale"),
                    actual_r1_text_scale = panel == null ? (float?)null : (float)Field("scale").GetValue(panel)!,
                    readiness_at_guard = readinessAtGuard, actual_hero_ready_at_capture = ready,
                    actual_hero_rig = rig, actual_hero_camera = heroCamera, actual_hero_triangles = triangles,
                    actual_hq_layout_fits = (bool)Member(hq, "LayoutFits"),
                    hero_failure_code = heroPreview == null ? "missing_component" : (string)Member(heroPreview, "FailureCode"),
                    hero_failure_details = heroPreview == null ? string.Empty : (string)Member(heroPreview, "LastFailureDetailsForTests"),
                    actual_models_confirmed = ready && rig && heroCamera && triangles > 0,
                    bytes = bytes.Length, sha256 = digest, observation,
                    viewport_moved_by_capture = false, synthetic_local_storage = true,
                    visual_acceptance = "NOT_ACCEPTED", network = false, device = false
                });
                diagnosticFrames++;
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
            yield break;
        }

        private void Log(string message, string stack, LogType kind)
        {
            if (kind == LogType.Warning || kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)
                diagnostics.Add(kind + ": " + message + "\n" + stack);
        }
        private static string SourceSha(string relative)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Project, relative))))
                .Replace("-", "").ToLowerInvariant();
        }

        private static void WriteNew(string path, object data)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
            writer.Write(JsonConvert.SerializeObject(data, Formatting.Indented));
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            root = null; panel = null!; hq = null!; heroPreview = null;
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
            if (cameraHost != null) UnityEngine.Object.Destroy(cameraHost);
            yield return null;
            Application.logMessageReceived -= Log;
            if (!string.IsNullOrEmpty(folder)) WriteNew(Path.Combine(folder, "case-diagnostics.json"), new
                { after_png_written = frames, NOT_ACCEPTED_diagnostic_png = diagnosticFrames,
                    diagnostics = diagnostics.ToArray(), retained_fixture = scratch, device = false });
            cameraHost = null; camera = null!; target = null!; folder = string.Empty;
            Assert.IsEmpty(diagnostics, string.Join("\n", diagnostics));
            // Retain every fixture, PNG and failed receipt. No recursive deletion or retry.
        }
    }
}
#endif
