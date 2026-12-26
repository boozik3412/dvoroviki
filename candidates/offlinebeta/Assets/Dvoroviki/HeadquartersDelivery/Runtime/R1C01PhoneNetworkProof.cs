#nullable enable
#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DV_C08_QA)
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    /// <summary>Explicitly armed internal Android UI driver. It reads only this
    /// phone recipient's projection, uses normal uGUI callbacks, and never reads
    /// the peer's private view, creates a profile, grants permission or emits steps.</summary>
    public sealed class R1C01PhoneNetworkProof : MonoBehaviour
    {
        [Serializable] private sealed class Arm
        { public int schema; public string request_id = "", mode = "", room_code = ""; }
        [Serializable] private sealed class Result
        { public string state = "", mode = "", failure_type = "", phase = "", outcome = "", reward_state = "", input_method = "own Android Unity uGUI callbacks, not manual taps"; public int own_private_views, actions; public string[] checks = Array.Empty<string>(); }
        private string lastRequest = "", output = "", phase = "awaiting_arm";
        private bool running;
        private R1Panel? panel;
        private readonly List<string> checks = new List<string>();
        private int privateViews, actions;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AttachOnlyToInternalAndroid()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && DV_R1_INTERNAL_FIXTURE
            var root = new GameObject("R1C01PhoneNetworkProof", typeof(R1C01PhoneNetworkProof)); DontDestroyOnLoad(root);
#endif
        }
        private void Update()
        {
            if (running) return;
            string path = Path.Combine(Application.persistentDataPath, "R1-v1", "interactive", "c01-driver", "arm.json");
            if (!File.Exists(path) || new FileInfo(path).Length > 1024) return;
            Arm? arm;
            try { arm = JsonUtility.FromJson<Arm>(File.ReadAllText(path)); }
            catch { return; }
            if (arm == null || arm.schema != 1 || !Guid.TryParseExact(arm.request_id, "N", out _) || arm.request_id == lastRequest ||
                (arm.mode != "chalk" && arm.mode != "coop") || !System.Text.RegularExpressions.Regex.IsMatch(arm.room_code, "^[A-Za-z0-9_-]{4,16}$")) return;
            lastRequest = arm.request_id;
            output = Path.Combine(Application.persistentDataPath, "R1-v1", "interactive", "public-c01-proof", "phone-" + arm.request_id);
            // A saved run can never be overwritten or rearmed after process restart.
            if (Directory.Exists(output)) return;
            Directory.CreateDirectory(output); running = true; checks.Clear(); privateViews = actions = 0;
            StartCoroutine(Guarded(arm));
        }
        private IEnumerator Guarded(Arm arm)
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Sequence(arm)); string failure = "";
            while (stack.Count > 0)
            {
                object? value = null; bool next;
                try { next = stack.Peek().MoveNext(); if (next) value = stack.Peek().Current; }
                catch (Exception error) { failure = error.GetType().Name; break; }
                if (!next) { stack.Pop(); continue; }
                if (value is IEnumerator nested) stack.Push(nested); else yield return value;
            }
            MatchResult? result = panel?.Match?.Projection.Current?.result;
            File.WriteAllText(Path.Combine(output, "proof.json"), JsonUtility.ToJson(new Result
            { state = failure.Length == 0 ? "ACTUAL_ANDROID_UI_NETWORK_PASS" : "FAIL", mode = arm.mode, failure_type = failure,
                phase = phase, outcome = result?.outcome ?? "", reward_state = result?.reward_state ?? "",
                own_private_views = privateViews, actions = actions, checks = checks.ToArray() }, true));
            Debug.Log("R1_C01_ANDROID_NETWORK state=" + (failure.Length == 0 ? "PASS" : "FAIL") + " checks=" + checks.Count);
            running = false; // Leave the real terminal screen open; no app quit or automatic next match.
        }
        private IEnumerator Sequence(Arm arm)
        {
            phase = "bind_existing_phone_match";
            panel = FindFirstObjectByType<R1Launcher>()?.Panel;
            Need(panel != null && panel.IsOpen && panel.CurrentPage == "match" && panel.Match != null && panel.RoomCode == arm.room_code, "explicit_arm_bound_to_existing_own_room");
            yield return Until(() => panel!.Match!.Projection.Current?.seats.Count(seat => seat.connected) == 2, 90);
            Need(panel!.Match!.Projection.Current!.mode == (arm.mode == "coop" ? "varezhka" : "chalk"), "canonical_mode_matches_arm");
            phase = "ready_two_actual_clients";
            if (!panel.Match.Projection.Current!.seats.Single(seat => seat.seat == panel.Match.Projection.Current.self_seat).ready)
            { yield return Until(() => !panel.Busy, 15); Click("Ready"); }
            yield return Until(() => panel.Match.Projection.Current?.state == "running", 30);
            Need(true, "two_actual_clients_running"); yield return Capture("01-own-running-view");
            phase = "normal_recipient_ui_actions";
            float deadline = Time.realtimeSinceStartup + 150, nextSignal = 0; long actedRevision = -1;
            while (!panel.Match.Projection.IsTerminal)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Bounded phone network scenario.");
                MatchSnapshot? state = panel.Match.Projection.Current;
                if (state == null || state.state != "running" || panel.Busy || panel.Match.CommandPending || state.revision <= actedRevision)
                { yield return null; continue; }
                if (state.chalk != null && state.chalk.current_seat == state.self_seat)
                {
                    int cell = Array.FindIndex(state.chalk.board, value => value == "empty");
                    if (cell < 0) throw new InvalidDataException("No authoritative legal cell.");
                    Click("Cell" + cell); yield return null; actedRevision = state.revision; Click("ConfirmNetworkMove"); actions++;
                }
                else if (state.varezhka != null)
                {
                    VarezhkaView game = state.varezhka;
                    Need(state.private_clue == null || game.observer_seat == state.self_seat, "no_other_role_private_clue");
                    if (game.observer_seat == state.self_seat && game.last_message == null && state.private_clue != null && Time.realtimeSinceStartup >= nextSignal)
                    {
                        privateViews++; actedRevision = state.revision; nextSignal = Time.realtimeSinceStartup + 3.5f;
                        Click("Direction-" + state.private_clue.direction); actions++;
                    }
                    else if (game.executor_seat == state.self_seat && game.last_message != null)
                    { actedRevision = state.revision; Click("Direction-" + game.last_message); actions++; }
                }
                yield return null;
            }
            phase = "authoritative_terminal";
            yield return Until(() => panel.GetComponentsInChildren<Text>(false).Any(text => text.name == "TerminalResult"), 15);
            MatchSnapshot terminal = panel.Match.Projection.Current!;
            Need(terminal.result != null && actions > 0, "server_result_after_actual_phone_actions");
            if (arm.mode == "coop") Need(terminal.result!.outcome == "success" && terminal.varezhka?.completed_crossings == 3, "all_three_crossings_success");
            Need(!panel.GetComponentsInChildren<Button>(false).Any(button => button.name.StartsWith("Direction-", StringComparison.Ordinal) ||
                button.name.StartsWith("Support-", StringComparison.Ordinal) || button.name == "ConfirmNetworkMove" || button.name == "Ready"), "terminal_has_no_stale_action_callbacks");
            Need(panel.GetComponentsInChildren<Button>(false).Any(button => button.name == "NetworkAgain"), "terminal_return_available");
            yield return Capture("02-own-terminal");
        }
        private void Click(string name)
        {
            Button button = panel!.GetComponentsInChildren<Button>(false).Single(item => item.name == name);
            if (!button.IsInteractable()) throw new InvalidOperationException("Own Android control disabled.");
            button.onClick.Invoke();
        }
        private static IEnumerator Until(Func<bool> condition, float seconds)
        { float deadline = Time.realtimeSinceStartup + seconds; while (!condition()) { if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Phone UI wait."); yield return null; } }
        private void Need(bool condition, string name)
        { if (!condition) throw new InvalidOperationException(name); if (!checks.Contains(name)) checks.Add(name); }
        private IEnumerator Capture(string name)
        {
            yield return null; yield return new WaitForEndOfFrame();
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); image.Apply();
                Color32[] pixels = image.GetPixels32(); Color32 first = pixels[0];
                Need(pixels.Any(pixel => pixel.r != first.r || pixel.g != first.g || pixel.b != first.b), "rendered_nonuniform_" + name);
                File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            }
            finally { Destroy(image); }
        }
    }
}

#endif
