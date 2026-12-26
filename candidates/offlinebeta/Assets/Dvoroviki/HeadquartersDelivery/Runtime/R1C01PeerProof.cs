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
    /// <summary>Separate real Windows Unity peer for the C01 Android/PC route.
    /// Drives its own uGUI callbacks and recipient-only snapshots, not another seat.</summary>
    public sealed class R1C01PeerProof : MonoBehaviour
    {
        private string shared = string.Empty, output = string.Empty, mode = string.Empty;
        private readonly List<string> checks = new List<string>();
        private string outcome = string.Empty, rewardState = string.Empty;
        private int privateViews;
        private R1Launcher? launcher;
        private R1Panel Panel => launcher?.Panel ?? throw new InvalidOperationException("Own peer panel not ready.");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequestedPeer()
        {
#if !UNITY_ANDROID && !UNITY_EDITOR
            if (Option("--r1-c01-peer=").Length > 0)
            { var root = new GameObject("R1C01WindowsPeer", typeof(R1C01PeerProof)); DontDestroyOnLoad(root); }
#endif
        }
        private IEnumerator Start()
        {
            mode = Option("--r1-c01-peer="); if (mode != "chalk" && mode != "coop") yield break;
            if (!Guid.TryParseExact(Option("--mvp-proof-session="), "N", out _)) throw new InvalidOperationException("Fresh isolated peer session required.");
            shared = Path.GetFullPath(Option("--r1-c01-root="));
            const string allowed = "X:/Workspace/BuildTools/builds/dv-r1-android-20261020-c01/builds/DV-R1-ANDROID/";
            if (!shared.Replace('\\', '/').StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new IOException("Own C01 peer output required.");
            output = Path.Combine(shared, "windows-peer"); if (Directory.Exists(output)) throw new IOException("Fresh own peer proof required.");
            Directory.CreateDirectory(output); Application.runInBackground = true;
            var stack = new Stack<IEnumerator>(); stack.Push(Sequence()); string failure = string.Empty;
            while (stack.Count > 0)
            {
                object? value = null; bool next;
                try { next = stack.Peek().MoveNext(); if (next) value = stack.Peek().Current; }
                catch (Exception error) { failure = error.GetType().Name; break; }
                if (!next) { stack.Pop(); continue; }
                if (value is IEnumerator nested) stack.Push(nested); else yield return value;
            }
            File.WriteAllText(Path.Combine(output, "proof.json"), JsonUtility.ToJson(new Result { state = failure.Length == 0 ? "ACTUAL_UNITY_PC_PEER_PASS" : "FAIL",
                mode = mode, checks = checks.ToArray(), failure_type = failure, outcome = outcome, reward_state = rewardState,
                own_private_views = privateViews, source = "b2a+owned-C01-overlays", input_method = "own Unity uGUI callbacks, not OS desktop taps" }, true));
            Debug.Log("R1_C01_PC_PEER state=" + (failure.Length == 0 ? "PASS" : "FAIL") + " checks=" + checks.Count);
            Application.Quit(failure.Length == 0 ? 0 : 1);
        }
        private IEnumerator Sequence()
        {
            Screen.SetResolution(413, 915, FullScreenMode.Windowed); for (int i = 0; i < 8; i++) yield return null;
            Screen.SetResolution(412, 915, FullScreenMode.Windowed); for (int i = 0; i < 8; i++) yield return null;
            HeadquartersDeliveryRoot? owner = null;
            yield return Until(() => { owner = FindFirstObjectByType<HeadquartersDeliveryRoot>(); launcher = owner?.GetComponent<R1Launcher>(); return owner?.IsConfigured == true && launcher != null; }, 30);
            Button? reveal = owner!.GetComponentsInChildren<Button>(true).SingleOrDefault(button => button.name == "Reveal");
            if (reveal != null && reveal.gameObject.activeInHierarchy) reveal.onClick.Invoke();
            yield return null; launcher!.Open("network"); yield return null;
            Click("Connect"); yield return Until(() => !Panel.Busy && Panel.ServerProfile != null, 30);
            Need(Panel.ServerProfile != null, "own_signed_profile_connected_to_CF06");
            string roomPath = Path.Combine(shared, "room.txt"); yield return Until(() => File.Exists(roomPath), 120);
            string room = File.ReadAllText(roomPath).Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(room, "^[A-Za-z0-9_-]{4,16}$")) throw new InvalidDataException("Bounded own room code required.");
            Need(true, "observed_canonical_base64url_room_code_validated");
            Panel.GetComponentsInChildren<InputField>(false).Single(field => field.name == "RoomCode").text = room;
            Click(mode == "chalk" ? "JoinChalk" : "JoinVarezhka2");
            yield return Until(() => !Panel.Busy && Panel.Match?.Projection.Current != null, 30);
            Need(Panel.Match!.Projection.Current!.mode == (mode == "chalk" ? "chalk" : "varezhka"), "actual_room_and_mode_bound");
            yield return Capture("01-joined");
            yield return Until(() => Buttons().Any(button => button.name == "Ready" && button.IsInteractable()), 20);
            Click("Ready");
            yield return Until(() => Panel.Match!.Projection.Current?.state == "running", 60);
            Need(Panel.Match!.Projection.Current!.seats.Length == 2, "two_actual_clients_present");
            yield return Capture("02-running-own-view");
            float deadline = Time.realtimeSinceStartup + 1200, nextSignalAt = 0; long lastActionRevision = -1; bool snapshotSaved = false;
            while (!Panel.Match!.Projection.IsTerminal)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Own peer scenario timeout.");
                MatchSnapshot? state = Panel.Match.Projection.Current;
                if (state == null || state.state != "running" || Panel.Busy || Panel.Match.CommandPending || state.revision <= lastActionRevision) { yield return null; continue; }
                if (mode == "chalk" && state.chalk != null && state.chalk.current_seat == state.self_seat)
                {
                    int cell = Array.FindIndex(state.chalk.board, value => value == "empty");
                    if (cell < 0) throw new InvalidDataException("No legal authoritative cell.");
                    Click("Cell" + cell); yield return null; lastActionRevision = state.revision; Click("ConfirmNetworkMove");
                }
                else if (mode == "coop" && state.varezhka != null)
                {
                    VarezhkaView game = state.varezhka;
                    if (state.private_clue != null && game.observer_seat != state.self_seat) throw new InvalidDataException("Foreign private view rejected.");
                    if (game.observer_seat == state.self_seat && game.last_message == null)
                    {
                        if (state.private_clue == null || Time.realtimeSinceStartup < nextSignalAt) { yield return null; continue; }
                        privateViews++; lastActionRevision = state.revision;
                        nextSignalAt = Time.realtimeSinceStartup + 3.5f; // At most three signals in ten seconds.
                        Click("Direction-" + state.private_clue.direction);
                    }
                    else if (game.executor_seat == state.self_seat && game.last_message != null)
                    { lastActionRevision = state.revision; Click("Direction-" + game.last_message); }
                }
                if (!snapshotSaved && lastActionRevision >= 0) { snapshotSaved = true; yield return Capture("03-own-action"); }
                yield return null;
            }
            yield return Until(() => Buttons().Any(button => button.name == "NetworkAgain"), 20);
            MatchSnapshot terminal = Panel.Match.Projection.Current!;
            Need(terminal.result != null, "authoritative_terminal_result_received");
            outcome = terminal.result!.outcome; rewardState = terminal.result.reward_state;
            Need(!Buttons().Any(button => button.name.StartsWith("Direction-", StringComparison.Ordinal) || button.name.StartsWith("Support-", StringComparison.Ordinal) || button.name == "ConfirmNetworkMove"), "terminal_has_no_old_action_controls");
            Need(Panel.GetComponentsInChildren<Text>(false).Any(text => text.name == "TerminalResult" && text.text.Length > 0), "terminal_result_visible_in_actual_unity_view");
            if (mode == "coop") Need(terminal.varezhka?.completed_crossings == 3 && outcome == "success", "three_crossings_server_success");
            Need(rewardState == "pending_policy", "unapproved_reward_not_presented_as_granted");
            yield return Capture("04-terminal");
        }
        private Button[] Buttons() => Panel.GetComponentsInChildren<Button>(false);
        private void Click(string name)
        { Button button = Buttons().Single(item => item.name == name); if (!button.IsInteractable()) throw new InvalidOperationException("Own peer control disabled"); button.onClick.Invoke(); }
        private void Need(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
        private static IEnumerator Until(Func<bool> predicate, float seconds)
        { float deadline = Time.realtimeSinceStartup + seconds; while (!predicate()) { if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Own peer condition timeout"); yield return null; } }
        private IEnumerator Capture(string label)
        {
            for (int i = 0; i < 3; i++) yield return null;
            yield return new WaitForEndOfFrame();
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); image.Apply();
                Color32[] pixels = image.GetPixels32(); Color32 first = pixels[0];
                Need(pixels.Any(pixel => pixel.r != first.r || pixel.g != first.g || pixel.b != first.b), "nonuniform_rendered_frame_" + label);
                string path = Path.Combine(output, label + ".png"); File.WriteAllBytes(path, image.EncodeToPNG());
                Need(File.Exists(path), "own_capture_" + label);
            }
            finally { Destroy(image); }
        }
        private static string Option(string prefix) => Array.Find(Environment.GetCommandLineArgs(), value => value.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length) ?? string.Empty;
        [Serializable] private sealed class Result
        { public string state = "", mode = "", failure_type = "", outcome = "", reward_state = "", source = "", input_method = ""; public string[] checks = Array.Empty<string>(); public int own_private_views; }
    }
}

#endif
