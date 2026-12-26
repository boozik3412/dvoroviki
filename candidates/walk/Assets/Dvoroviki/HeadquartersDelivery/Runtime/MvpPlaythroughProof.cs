#nullable enable
#if UNITY_EDITOR || DV_OFFLINE_MVP
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.Arenas.ChalkDuel;
using Dvoroviki.ChalkDuel;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime;
using Dvoroviki.StoriesPuzzles.Client;
using Dvoroviki.WalkConsumer.Client;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    /// <summary>Explicit opt-in proof in the real player. Default launch never auto-plays or exits.</summary>
    public sealed class MvpPlaythroughProof : MonoBehaviour
    {
        private readonly List<string> checks = new List<string>();
        private string output = string.Empty;
        public bool Completed { get; private set; }
        public string Failure { get; private set; } = string.Empty;
        private HeadquartersB0View Hq => GetComponent<HeadquartersB0View>();
        private HeadquartersDeliveryRoot Delivery => GetComponent<HeadquartersDeliveryRoot>();

        private void Start()
        {
            Application.targetFrameRate = 30; Application.runInBackground = true;
            if (Application.isEditor) return;
            string mode = Option("--mvp-proof=");
            if (mode != "first" && mode != "reopen") return;
            if (Option("--mvp-proof-session=").Length == 0) throw new InvalidOperationException("Proof must use an isolated save session.");
            string label = Option("--mvp-proof-label=");
            if (label.Length == 0) label = mode;
            if (label.Length > 32 || label.Any(c => !char.IsLetterOrDigit(c) && c != '-')) throw new IOException("Invalid proof label.");
            string directory = Path.Combine(Path.GetDirectoryName(Application.dataPath)!, "proof-" + label);
            // HQ is deactivated by the accepted additive duel bridge. Keep only this proof coroutine alive.
            var driver = new GameObject("MvpProofDriver", typeof(MvpProofCoroutineHost));
            driver.GetComponent<MvpProofCoroutineHost>().StartCoroutine(Run(mode == "reopen", directory, true));
        }

        public IEnumerator Run(bool reopen, string directory, bool quit)
        {
            if (Directory.Exists(directory)) throw new IOException("Fresh proof output required.");
            output = directory; Directory.CreateDirectory(output);
            var stack = new Stack<IEnumerator>(); stack.Push(Sequence(reopen));
            while (stack.Count > 0)
            {
                object? value = null; bool next;
                try
                {
                    next = stack.Peek().MoveNext();
                    if (next) value = stack.Peek().Current;
                }
                catch (Exception error) { Failure = error.ToString(); break; }
                if (!next) { stack.Pop(); continue; }
                if (value is IEnumerator nested) stack.Push(nested);
                else yield return value;
            }
            Completed = Failure.Length == 0;
            var result = new Proof { state = Completed ? "PASS_ACTUAL_UI_PLAYER_FLOW" : "FAIL",
                mode = reopen ? "reopen" : "first", engine = Application.unityVersion, player = !Application.isEditor,
                profile = Hq.CurrentProfileSlot.ToString(), save_root = Delivery.SaveRoot ?? "",
                checks = checks.ToArray(), failure = Failure, frame = Time.frameCount,
                width = Screen.width, height = Screen.height, layout_fits = Hq.LayoutFits };
            File.WriteAllText(Path.Combine(output, "proof.json"), JsonUtility.ToJson(result, true));
            Debug.Log("MVP_ACTUAL_PROOF " + result.state + " checks=" + checks.Count + " output=" + output);
            if (quit) Application.Quit(Completed ? 0 : 1);
        }

        private IEnumerator Sequence(bool reopen)
        {
            if (!Application.isEditor)
            {
                // A hidden Windows launch may not present its first swapchain until resize.
                // Force a real presentation before evidence; never accept a black screenshot.
                Screen.SetResolution(413, 915, FullScreenMode.Windowed);
                for (int frame = 0; frame < 8; frame++) yield return null;
                Screen.SetResolution(412, 915, FullScreenMode.Windowed);
                for (int frame = 0; frame < 8; frame++) yield return null;
            }
            for (int i = 0; i < 180 && !Delivery.IsConfigured; i++) yield return null;
            Need(Delivery.IsConfigured && Delivery.IsOfflineMvp, "runtime_offline_root_composed");
            yield return null; yield return null;
            Canvas.ForceUpdateCanvases(); Hq.RefreshHeroAfterRouteReturn();
            Need(Hq.LayoutFits, "hq_layout_fits");
            if (reopen)
            {
                Need(Hq.CurrentProfileSlot == SyntheticProfileSlot.B, "selected_profile_B_survived_process_restart");
                Need(Snapshot(SyntheticProfileSlot.B).CareEventCount == 0, "profile_B_has_no_A_care");
                Click(gameObject, "HeadquartersB0Canvas/ProfileCard");
                Click(gameObject, "HeadquartersB0Canvas/Profile0");
            }
            Reveal();
            ImpulseNeutralPreviewBridge preview = GetComponentInChildren<ImpulseNeutralPreviewBridge>(true);
            for (int i = 0; i < 180 && !preview.IsReady; i++) yield return null;
            Need(preview.IsReady, "accepted_hero_rendered");
            yield return Capture(reopen ? "01-reopened-hq" : "01-hero-hq");
            if (!reopen)
            {
                Need(Snapshot(SyntheticProfileSlot.A).CareEventCount == 0, "fresh_care_count_zero");
                for (int action = 0; action < 4; action++)
                {
                    Click(gameObject, "HeadquartersB0Canvas/CareLauncher");
                    if (action == 0) yield return Capture("02-care-actions");
                    Click(gameObject, "HeadquartersB0Canvas/Care" + action);
                }
            }
            Need(Snapshot(SyntheticProfileSlot.A).CareEventCount == 4, "four_care_results_persisted_exactly_once");
            Need(Snapshot(SyntheticProfileSlot.A).TotalXp == 0 && Snapshot(SyntheticProfileSlot.A).WalletSparks == 0, "no_duplicate_or_synthetic_wallet_award");
            yield return Capture("02-care-result");
            Hq.OpenMore(); Hq.OpenStory();
            StoriesPuzzlesPanel panel = GetComponentInChildren<StoriesPuzzlesPanel>(true);
            Need(panel.Session.Stories.Count == 3, "three_existing_stories_available");
            foreach (StoryFixture story in panel.Session.Stories)
            {
                if (reopen) Need(panel.Session.ProgressForStory(story.story_id).completed, story.story_id + "_survived_restart");
                else
                {
                    Click(panel.gameObject, "Catalog" + story.story_id);
                    if (story.story_id == "STORY-001") yield return Capture("03-story");
                    for (int i = 0; i < panel.Session.PageCount; i++) Click(panel.gameObject, "StoryNext");
                    string wrong = panel.Session.FactualOptions.First(x => !x.is_correct).id;
                    Click(panel.gameObject, "Factual" + wrong);
                    Need(!Find(panel.gameObject, "FactualContinue").interactable, story.story_id + "_wrong_answer_cannot_continue");
                    string answer = panel.Session.FactualOptions.First(x => x.is_correct).id;
                    Click(panel.gameObject, "Factual" + answer);
                    Click(panel.gameObject, "FactualContinue");
                    Click(panel.gameObject, "SkipPersonal");
                    Need(panel.Session.StoryCompleted && panel.Screen == StoriesPuzzlesScreen.StoryResult, story.story_id + "_completed_via_actual_UI");
                    Click(panel.gameObject, "StoryResultBack");
                }
            }
            panel.Close(); Hq.OpenMore(); Hq.OpenPuzzle();
            Need(panel.Session.Puzzles.Count == 6, "six_existing_puzzles_available");
            foreach (PuzzleMap puzzle in panel.Session.Puzzles)
            {
                Click(panel.gameObject, "Catalog" + puzzle.Id);
                if (puzzle.Id == "PUZ-001") yield return Capture("04-puzzle-grid");
                if (!reopen)
                {
                    foreach (char command in puzzle.AuthorSolution) Click(panel.gameObject, "Command" + command);
                    Click(panel.gameObject, "RunPuzzle");
                }
                Need(panel.Session.PuzzleSolved, puzzle.Id + "_solved_and_persisted");
                if (puzzle.Id == "PUZ-001")
                {
                    panel.GetComponentsInChildren<ScrollRect>(false).First(x => x.name == "BodyViewport").verticalNormalizedPosition = 0;
                    yield return Capture("04-puzzle-result");
                }
                Click(panel.gameObject, "PuzzleBackToCatalog");
            }
            panel.Close();
            Hq.OpenTechnicalArena();
            StoriesPuzzlesDuelBridge bridge = UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();
            for (int i = 0; i < 240 && !bridge.InDuel; i++) yield return null;
            Need(bridge.InDuel, "duel_scene_entered");
            Scene arena = SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath);
            ChalkDuelPresenter duel = arena.GetRootGameObjects().Single(x => x.name == "ChalkDuelTechnicalRoot").GetComponent<ChalkDuelPresenter>();
            for (int i = 0; i < 90 && !duel.IsInitialized; i++) yield return null;
            Need(duel.IsInitialized, "duel_uses_bound_local_store");
            if (reopen) Need(duel.Host.Session.Game.Outcome != GameOutcome.InProgress, "completed_duel_survived_restart");
            else
            {
                foreach (GameMode gameMode in new[] { GameMode.Tutorial, GameMode.Main })
                {
                if (gameMode == GameMode.Main) duel.View.MainModeButton.onClick.Invoke();
                Need(duel.Host.Session.Game.Size == (gameMode == GameMode.Main ? 5 : 3), "real_board_" + gameMode);
                Need(duel.View.CurrentLayout.Fits, "duel_layout_" + gameMode);
                yield return Capture("05-board-" + gameMode);
                for (int turn = 0; turn < 40 && duel.Host.Session.Game.Outcome == GameOutcome.InProgress; turn++)
                {
                    for (int wait = 0; wait < 90 && duel.BotScheduled; wait++) yield return null;
                    if (duel.Host.Session.Game.Outcome != GameOutcome.InProgress) break;
                    var cell = duel.View.Cells.FirstOrDefault(x => x.Button.interactable && duel.Host.Session.Game.GetCell(x.Row, x.Column) == Mark.Empty);
                    Need(cell != null, "legal_player_cell_available_" + turn);
                    cell!.Button.onClick.Invoke();
                    Need(duel.View.ConfirmButton.interactable, "duel_move_confirmable_" + turn);
                    duel.View.ConfirmButton.onClick.Invoke(); yield return null; yield return null;
                }
                Need(duel.Host.Session.Game.Outcome != GameOutcome.InProgress, "duel_completed_via_actual_UI_" + gameMode);
                duel.View.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 0;
                yield return Capture("05-duel-" + gameMode);
                }
            }
            yield return Capture("05-duel-result");
            duel.View.ExitButton.onClick.Invoke();
            for (int i = 0; i < 240 && bridge.InDuel; i++) yield return null;
            Need(!bridge.InDuel && gameObject.activeInHierarchy, "return_to_same_hq");
            yield return null; yield return null;
            Need(Snapshot(SyntheticProfileSlot.A).CareEventCount == 4, "return_did_not_repeat_care_or_reward");
            if (!reopen)
            {
                foreach (int width in new[] { 320, 360, 412 })
                    foreach (float scale in new[] { 1f, 1.5f })
                    {
                        if (!Application.isEditor) Screen.SetResolution(width, width == 320 ? 740 : width == 360 ? 780 : 915, FullScreenMode.Windowed);
                        else Hq.ConfigurePrototypeViewport(width, width == 320 ? 740 : width == 360 ? 780 : 915,
                            new Rect(0, 32, width, (width == 320 ? 740 : width == 360 ? 780 : 915) - 56), scale);
                        yield return null; yield return null;
                        Hq.ConfigureTextScale(scale); yield return null;
                        Need(Hq.LayoutFits, "hq_layout_" + width + "_" + scale);
                        Need(Hq.NavigationLabelsReadable(), "hq_navigation_readable_" + width + "_" + scale);
                        yield return Capture("layout-" + width + "-" + (scale == 1 ? "100" : "150"));
                    }
                Hq.ConfigureTextScale(1);
            }
            Click(gameObject, "HeadquartersB0Canvas/ProfileCard"); Reveal();
            yield return Capture("06-profile-choice");
            Click(gameObject, "HeadquartersB0Canvas/Profile1"); Reveal();
            Need(Hq.CurrentProfileSlot == SyntheticProfileSlot.B, "profile_B_selected");
            Need(MvpLocalState.LoadProfile(Delivery.SaveRoot!) == SyntheticProfileSlot.B, "selected_profile_saved");
            yield return Capture("06-profile-B");
        }

        private HeadquartersSnapshot Snapshot(SyntheticProfileSlot slot)
        {
            TextAsset baseline = Delivery.BaselineAsset ?? throw new IOException("Scene baseline missing.");
            if (!HeadquartersB0Composition.TryBuildRules(baseline.bytes, out HeadquartersRules? rules, out _)) throw new IOException("Rules missing.");
            var provider = new SyntheticProfileProvider();
            var store = new HeadquartersLocalStore(Delivery.SaveRoot!, provider, new HeadquartersLocalCodec(provider, rules!));
            var read = store.Load(provider.Get(slot).ProfileId);
            if (read.Status != StoreLoadStatus.Found || read.Snapshot == null) throw new IOException("Expected persisted HQ snapshot.");
            return read.Snapshot;
        }
        private void Reveal()
        { Button button = Find(gameObject, "HeadquartersB0Canvas/Reveal"); if (button.gameObject.activeSelf) button.onClick.Invoke(); }
        private void Need(bool condition, string name)
        { if (!condition) throw new InvalidOperationException(name); checks.Add(name); Debug.Log("MVP_CHECK_PASS " + name); }
        private static Button Find(GameObject root, string path) => root.GetComponentsInChildren<Button>(true).Single(x => x.name == path.Split('/').Last());
        private static void Click(GameObject root, string path)
        {
            var button = Find(root, path);
            if (!button.interactable || !button.gameObject.activeInHierarchy) throw new InvalidOperationException("UI not available: " + path);
            ScrollRect scroll = button.GetComponentInParent<ScrollRect>();
            if (scroll != null)
            {
                Canvas.ForceUpdateCanvases();
                Vector3[] corners = new Vector3[4]; ((RectTransform)button.transform).GetWorldCorners(corners);
                float top = -scroll.content.InverseTransformPoint(corners[1]).y;
                scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(top - 8, 0, Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
            }
            button.onClick.Invoke();
        }
        private IEnumerator Capture(string name)
        {
            yield return null;
            if (Application.isEditor) yield break; // No batch-Editor screenshots passed off as player captures.
            yield return new WaitForEndOfFrame();
            var pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); pixels.Apply();
            Color32[] colors = pixels.GetPixels32();
            Need(colors.Any(c => c.r > 16 || c.g > 16 || c.b > 16), "nonblack_capture_" + name);
            File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG()); Destroy(pixels);
        }
        private static string Option(string prefix) => Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length) ?? string.Empty;
        [Serializable] private sealed class Proof
        {
            public string state = "", mode = "", engine = "", profile = "", save_root = "", failure = "";
            public bool player, layout_fits; public int frame, width, height; public string[] checks = Array.Empty<string>();
        }
    }
}
#endif
