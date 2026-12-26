#nullable enable
#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DV_C08_QA)
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    /// <summary>One explicitly armed C01 delivery route through real UI callbacks.
    /// No sensor/permission APIs, fake HTTP, private-key/token/recovery export,
    /// owner deletion, queue rewriting or command retry below the normal UI.</summary>
    public sealed class R1C01DeliveryProof : MonoBehaviour
    {
        [Serializable] private sealed class Arm { public int schema; public string request_id = "", phase = "", checkpoint_id = ""; }
        [Serializable] private sealed class Pin { public string path = "", sha = ""; }
        [Serializable] private sealed class Checkpoint
        {
            public int schema = 1; public string process = "", profile = "", pending_hash = "";
            public long revision, xp, sparks; public Pin[] legacy = Array.Empty<Pin>();
        }
        [Serializable] private sealed class Result
        {
            public string state = "", phase = "", failed_at = "", failure_type = "", failure_origin = "", error_code = "", platform = "";
            public string input_method = "own native Unity uGUI callbacks; QA automation, not human reading/playtest";
            public bool actual_process_reentry, private_values_exported;
            public string[] checks = Array.Empty<string>(), ranking_states = Array.Empty<string>();
        }
        private static readonly string ProcessNonce = Guid.NewGuid().ToString("N");
        private readonly List<string> checks = new List<string>(), rankingStates = new List<string>();
        private HeadquartersDeliveryRoot? owner;
        private R1Launcher? launcher;
        private R1Panel Panel => launcher?.Panel ?? throw new InvalidOperationException("Panel not ready.");
        private string lastRequest = "", output = "", step = "awaiting_explicit_arm";
        private bool running, reentry;
        private float nextPoll;
        private bool IsAndroid => Application.platform == RuntimePlatform.Android;
        public IEnumerator RunEditorPreflight(string target)
        {
            const string allowed = "X:/Workspace/BuildTools/builds/dv-r1-android-20261020-c01/reports/DV-R1-ANDROID/";
            target = Path.GetFullPath(target);
            if (!Application.isEditor || !target.Replace('\\', '/').StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || Directory.Exists(target))
                throw new IOException("Fresh owned Editor-only preflight output required.");
            output = target; Directory.CreateDirectory(output); running = true;
            yield return Guarded(new Arm { schema = 1, request_id = Guid.NewGuid().ToString("N"), phase = "preflight" });
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AttachRequested()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && DV_R1_INTERNAL_FIXTURE
            var root = new GameObject("R1C01DeliveryProof", typeof(R1C01DeliveryProof)); DontDestroyOnLoad(root);
#elif !UNITY_EDITOR
            if (Option("--r1-c01-delivery=") == "preflight")
            { var root = new GameObject("R1C01DeliveryProof", typeof(R1C01DeliveryProof)); DontDestroyOnLoad(root); }
#endif
        }
        private void Start()
        {
            if (!IsAndroid && !Application.isEditor && Option("--r1-c01-delivery=") == "preflight")
            {
                if (!Guid.TryParseExact(Option("--mvp-proof-session="), "N", out _)) throw new IOException("Fresh isolated preflight session required.");
                string target = Path.GetFullPath(Option("--r1-c01-output="));
                const string allowed = "X:/Workspace/BuildTools/builds/dv-r1-android-20261020-c01/builds/DV-R1-ANDROID/";
                if (!target.Replace('\\', '/').StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || Directory.Exists(target)) throw new IOException("Fresh own preflight output required.");
                output = target; Directory.CreateDirectory(output); running = true;
                StartCoroutine(Guarded(new Arm { schema = 1, request_id = Guid.NewGuid().ToString("N"), phase = "preflight" }));
            }
        }
        private void Update()
        {
            if (!IsAndroid || running || Time.realtimeSinceStartup < nextPoll) return;
            nextPoll = Time.realtimeSinceStartup + .5f;
            string file = Path.Combine(Application.persistentDataPath, "R1-v1", "interactive", "c01-delivery", "arm.json");
            if (!File.Exists(file) || new FileInfo(file).Length > 1024) return;
            Arm? arm; try { arm = JsonUtility.FromJson<Arm>(File.ReadAllText(file)); } catch { return; }
            if (arm == null || arm.schema != 1 || !Guid.TryParseExact(arm.request_id, "N", out _) || arm.request_id == lastRequest ||
                (arm.phase != "prepare" && arm.phase != "resume") || arm.phase == "resume" && !Guid.TryParseExact(arm.checkpoint_id, "N", out _)) return;
            lastRequest = arm.request_id;
            output = Path.Combine(Application.persistentDataPath, "R1-v1", "interactive", "public-c01-proof", "delivery-" + arm.request_id);
            if (Directory.Exists(output)) return; // Consumed arms never replay after a process restart.
            Directory.CreateDirectory(output); running = true; checks.Clear(); rankingStates.Clear();
            StartCoroutine(Guarded(arm));
        }
        private IEnumerator Guarded(Arm arm)
        {
            string failure = "", origin = ""; var stack = new Stack<IEnumerator>(); stack.Push(Sequence(arm));
            while (stack.Count > 0)
            {
                object? value = null; bool next;
                try { next = stack.Peek().MoveNext(); if (next) value = stack.Peek().Current; }
                catch (Exception error)
                { failure = error.GetType().Name; var method = new System.Diagnostics.StackTrace(error, false).GetFrame(0)?.GetMethod(); origin = method?.DeclaringType?.FullName + "." + method?.Name; break; }
                if (!next) { stack.Pop(); continue; }
                if (value is IEnumerator nested) stack.Push(nested); else yield return value;
            }
            string errorCode = launcher?.Panel?.LastErrorCode ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(errorCode, "^[A-Za-z0-9_]{0,64}$")) errorCode = "unclassified";
            string state = failure.Length > 0 ? "FAIL" : arm.phase == "prepare" ? "AWAITING_HOST_BACKGROUND_AND_PROCESS_RESTART" :
                arm.phase == "preflight" ? "PASS_WINDOWS_UI_PREFLIGHT_NOT_ANDROID_OR_PROCESS_REENTRY" : "PASS_ACTUAL_ANDROID_DELIVERY_REENTRY";
            File.WriteAllText(Path.Combine(output, "proof.json"), JsonUtility.ToJson(new Result
            { state = state, phase = arm.phase, failed_at = step, failure_type = failure, failure_origin = origin, error_code = errorCode, platform = Application.platform.ToString(),
                actual_process_reentry = reentry, checks = checks.ToArray(), ranking_states = rankingStates.ToArray(), private_values_exported = false }, true));
            Debug.Log("R1_C01_DELIVERY state=" + state + " checks=" + checks.Count);
            running = false;
            if (!IsAndroid && !Application.isEditor) Application.Quit(failure.Length == 0 ? 0 : 1);
        }
        private IEnumerator Sequence(Arm arm)
        {
            step = "discover_existing_HQ";
            Application.runInBackground = true;
            yield return Until(() => { owner = FindFirstObjectByType<HeadquartersDeliveryRoot>(); launcher = owner?.GetComponent<R1Launcher>(); return owner?.IsConfigured == true && launcher != null; }, 30);
            // The root adds R1Launcher in Awake; its Start must run before the
            // first Open. A completed scene-load operation alone does not prove it.
            for (int frame = 0; frame < 8; frame++) yield return null;
            Need(owner!.IsOfflineMvp && owner.View!.CurrentProfileSlot == SyntheticProfileSlot.A, "existing_MVP_owner_A_selected");
            Button? reveal = owner.GetComponentsInChildren<Button>(true).SingleOrDefault(button => button.name == "Reveal");
            if (reveal != null && reveal.gameObject.activeInHierarchy) reveal.onClick.Invoke();
            if (launcher!.Panel?.IsOpen == true) { launcher.Panel.Close(); yield return Idle(); }
            if (arm.phase == "prepare" || arm.phase == "preflight") yield return Prepare(arm.request_id);
            if (arm.phase == "resume" || arm.phase == "preflight") yield return Resume(arm.phase == "resume" ? arm.checkpoint_id : arm.request_id, arm.phase == "resume");
        }
        private IEnumerator Prepare(string checkpointId)
        {
            Pin[] legacy = LegacyPins();
            if (IsAndroid) Need(legacy.Length >= 5, "actual_saved_old_story_puzzle_duel_inputs_exist");
            step = "fresh_own_login_and_provider";
            launcher!.Open("account"); yield return null; Click("ConnectAccount"); yield return Idle(); RequireNoError();
            Need(Panel.ServerProfile != null && Panel.ObserveC01().PendingCount == 0, "own_A_connected_no_preexisting_pending_to_overwrite");
            Click("VerifyPlatformSecurity"); yield return Idle(); RequireNoError();
            Need(Text().Contains("Защищённый вход проверен сервером"), "actual_platform_security_UI_route");
            step = "server_care";
            Open("team"); Click("ServerCareState"); yield return Idle(); RequireNoError(); yield return Capture("01-care-state");
            Click("OnlineCare-feed"); yield return Idle(); RequireNoError();
            Need(Text().Contains("Забота сохранена") && Panel.ObserveC01().PendingCount == 0, "care_receipt_confirmed_and_queue_acknowledged");
            step = "complete_one_story_no_personal_answer_export";
            Open("stories"); Click("STORY-001-0"); yield return Idle(); RequireNoError(); yield return Capture("02-story-readable");
            R1Story.Presentation story = Panel.Catalogue.Stories[0].Presentations[0];
            for (int page = 0; page < story.Pages.Count; page++) { Click("StoryNext"); yield return null; }
            Click("Answer" + story.FactualOptions.Single(option => option.Correct).Id); yield return null;
            Click("StoryPersonal"); yield return null; Click("SkipReflection"); yield return Idle(); RequireNoError();
            Need(Panel.CurrentPage == "story-result" && Panel.C01StoryCompleted("STORY-001") && Text().Contains("Сервер подтвердил"), "full_story_quiz_and_skipped_private_reflection_server_receipt");
            yield return Capture("03-story-result");
            foreach (string id in new[] { "PUZ-001", "PUZ-013", "PUZ-025" })
            {
                step = "solve_" + id; yield return Solve(id);
                Need(Panel.C01PuzzleSolved(id) && Text().Contains("Сервер подтвердил"), "actual_UI_solution_and_receipt_" + id);
                yield return Capture("solved-" + id);
            }
            step = "six_simulated_guests_one_device";
            Open("nearby"); Click("Nearby6"); yield return null; var ordered = new string[6];
            for (int guest = 0; guest < 6; guest++)
            {
                Click("RevealPrivateCard"); yield return null;
                string clue = Panel.GetComponentsInChildren<Text>(false).Select(text => text.text).Single(text => System.Text.RegularExpressions.Regex.IsMatch(text, "^[1-6]: "));
                ordered[int.Parse(clue.Substring(0, 1)) - 1] = clue.Substring(3); Click("HidePrivateCard"); yield return null;
            }
            foreach (string symbol in ordered) { Click("Symbol" + symbol); yield return null; }
            Click("NearbyCheck"); yield return null;
            Need(Text().Contains("не начислялись"), "nearby_guest_UI_success_without_progress_claim"); yield return Capture("04-nearby-result");
            step = "six_actual_ranking_replies";
            foreach (string scope in new[] { "home", "yard", "school" })
            {
                Open("social"); Click("Memberships"); yield return Idle(); RequireNoError();
                if (!Has("Ranking-" + scope)) { Open("social"); Click("CreateGroup-" + scope); yield return Idle(); RequireNoError(); }
            }
            Open("social"); Click("Memberships"); yield return Idle(); RequireNoError();
            if (!Has("Ranking-district") && !Has("Ranking-city") && !Has("Ranking-country"))
            { Open("social"); Click("LocalityCatalogue"); yield return Idle(); RequireNoError(); Click("Locality1"); yield return Idle(); RequireNoError(); }
            foreach (string scope in new[] { "home", "yard", "school", "district", "city", "country" })
            {
                Open("social"); Click("Memberships"); yield return Idle(); RequireNoError(); Click("Ranking-" + scope); yield return Idle(); RequireNoError();
                string state = Panel.ObserveC01().RankingState;
                Need(state == "policy_pending" && !Panel.GetComponentsInChildren<Button>(false).Any(button => button.name.StartsWith("Block-", StringComparison.Ordinal)), "actual_policy_pending_not_fabricated_ranking_" + scope);
                rankingStates.Add(scope + ":" + state);
            }
            yield return Capture("05-ranking-policy-pending");
            step = "one_controlled_postcommit_reply_loss";
            Open("account"); Click("ControlledReplyLoss"); yield return null;
            yield return Solve("PUZ-002"); RequireNoError();
            R1C01Probe pending = Panel.ObserveC01();
            Need(pending.ControlledLossInjected && pending.PendingCount == 1 && pending.PendingHash.Length == 64 && Text().Contains("ждёт подтверждения"), "actual_reply_loss_keeps_one_exact_protected_request");
            // A fresh login/profile read observes the committed server state; it
            // does not resubmit the pending command or apply a local reward.
            Open("account"); Click("ConnectAccount"); yield return Idle(); RequireNoError();
            R1C01Probe committed = Panel.ObserveC01();
            Need(committed.PendingCount == 1 && committed.PendingHash == pending.PendingHash, "profile_refresh_does_not_drop_or_rewrite_pending");
            var checkpoint = new Checkpoint { process = ProcessNonce, profile = committed.ProfileKey, pending_hash = committed.PendingHash,
                revision = committed.Revision, xp = committed.Xp, sparks = committed.Sparks, legacy = legacy };
            WriteCheckpoint(checkpointId, checkpoint); CheckLegacy(legacy);
            Need(true, "encrypted_checkpoint_saved_before_host_background_and_restart"); yield return Capture("06-pending-before-restart");
            step = "awaiting_real_host_background_and_restart";
        }
        private IEnumerator Resume(string checkpointId, bool requireNewProcess)
        {
            step = "reopen_same_protected_queue";
            Checkpoint saved = ReadCheckpoint(checkpointId); reentry = saved.process != ProcessNonce;
            if (requireNewProcess) Need(reentry && IsAndroid, "actual_Android_process_changed_no_synthetic_reentry");
            launcher!.Open("account"); yield return null;
            R1C01Probe restored = Panel.ObserveC01();
            Need(restored.ProfileKey == saved.profile && restored.PendingCount == 1 && restored.PendingHash == saved.pending_hash, "reopened_same_profile_and_exact_request_bytes");
            Click("ConnectAccount"); yield return Idle(); RequireNoError();
            yield return SwitchProfile(1); launcher.Open("account"); yield return null; Click("ConnectAccount"); yield return Idle(); RequireNoError();
            R1C01Probe other = Panel.ObserveC01();
            Need(other.ProfileKey != saved.profile && other.PendingCount == 0, "B_identity_and_pending_queue_do_not_reuse_A");
            yield return Capture("07-B-isolated");
            yield return SwitchProfile(0); launcher.Open("account"); yield return null; Click("ConnectAccount"); yield return Idle(); RequireNoError();
            restored = Panel.ObserveC01();
            Need(restored.ProfileKey == saved.profile && restored.PendingCount == 1 && restored.PendingHash == saved.pending_hash, "A_pending_exact_after_B_switch_and_return");
            step = "exact_retry_and_no_second_award";
            Click("ReconcileQueue"); yield return Idle(); RequireNoError(); R1C01Probe acknowledged = Panel.ObserveC01();
            Need(acknowledged.PendingCount == 0 && acknowledged.Xp == saved.xp && acknowledged.Sparks == saved.sparks && acknowledged.Revision == saved.revision,
                "exact_receipt_retry_acknowledged_without_second_revision_XP_or_sparks");
            Click("ReconcileQueue"); yield return Idle(); RequireNoError(); R1C01Probe second = Panel.ObserveC01();
            Need(second.PendingCount == 0 && second.Xp == acknowledged.Xp && second.Sparks == acknowledged.Sparks && second.Revision == acknowledged.Revision,
                "second_reconcile_has_no_mutation"); yield return Capture("08-reconciled");
            step = "new_isolated_QA_account_only";
            Click("AccountOperations"); yield return null; Click("IsolatedAccountQa"); yield return Idle(); RequireNoError();
            R1C01Probe qaBefore = Panel.ObserveC01(); Need(qaBefore.QaCreatedHere && qaBefore.QaDisjoint, "new_QA_account_disjoint_from_owner_AB");
            Click("AccountQaIssueRecovery"); yield return Idle(); RequireNoError();
            InputField recovery = Field("AccountQaRecoveryCode"); recovery.ForceLabelUpdate();
            Need(recovery.contentType == InputField.ContentType.Password && recovery.text.Length > 0 && recovery.textComponent.text != recovery.text,
                "recovery_code_masked_not_exported"); yield return Capture("09-masked-recovery");
            Click("AccountQaRecover"); yield return Idle(); RequireNoError(); R1C01Probe recovered = Panel.ObserveC01();
            Need(recovered.QaDisjoint && recovered.QaHasOldSession && recovered.QaIdentityDigest != qaBefore.QaIdentityDigest && recovered.QaProfileDigest == qaBefore.QaProfileDigest,
                "actual_new_key_recovers_same_QA_profile");
            Click("AccountQaVerifyRevoked"); yield return Idle(); RequireNoError(); Need(Text().Contains("действительно отклонён"), "old_QA_session_actually_rejected_by_server");
            Click("AccountQaRevoke"); yield return Idle(); RequireNoError(); Need(Text().Contains("Новый вход подтверждён"), "QA_revoke_and_fresh_key_proven_login");
            Click("AccountQaDelete"); yield return null; Field("AccountQaDeleteConfirmation").text = "WRONG";
            Click("AccountQaConfirmDelete"); yield return Idle(); RequireNoError();
            Need(!Panel.ObserveC01().QaDeleted && Text().Contains("Ничего не удалено"), "wrong_QA_deletion_confirmation_has_no_effect");
            Field("AccountQaDeleteConfirmation").text = "DELETE TEST"; Click("AccountQaConfirmDelete"); yield return Idle(); RequireNoError();
            Need(Panel.ObserveC01().QaDeleted && Panel.ObserveC01().ProfileKey == saved.profile, "only_new_QA_profile_deleted_owner_A_identity_retained");
            yield return Capture("10-QA-only-deleted"); Click("AccountQaDone"); yield return null;
            Click("ConnectAccount"); yield return Idle(); RequireNoError();
            Need(Panel.ObserveC01().ProfileKey == saved.profile && Panel.ObserveC01().PendingCount == 0, "owner_A_still_authenticates_after_QA_deletion");
            CheckLegacy(saved.legacy); Panel.Close(); yield return Idle(); Need(!Panel.IsOpen, "original_HQ_left_usable");
            yield return Capture("11-original-HQ"); step = "done";
        }
        private IEnumerator Solve(string id)
        {
            Open("puzzles"); Click(id); yield return Idle(); RequireNoError();
            Need(Panel.ObserveC01().PuzzleDraftCount == 0, "no_existing_draft_overwritten_" + id);
            R1Puzzle puzzle = Panel.Catalogue.Puzzles.Single(item => item.Id == id);
            foreach (string button in SolutionButtons(puzzle)) { Click(button); yield return null; }
            Click("CheckPuzzle"); yield return Idle(); RequireNoError();
        }
        public static string[] SolutionButtons(R1Puzzle puzzle)
        {
            if (puzzle.Route != null)
            {
                RoutePuzzle map = puzzle.Route; var queue = new Queue<(GridPoint point, string[] commands)>();
                queue.Enqueue((map.Start, Array.Empty<string>())); var visited = new HashSet<GridPoint> { map.Start };
                while (queue.Count > 0)
                {
                    var current = queue.Dequeue(); if (current.point.Equals(map.Goal)) return current.commands.Select(command => "Route" + command).ToArray();
                    if (current.commands.Length >= 12) continue;
                    foreach (string command in new[] { "U", "R", "D", "L" })
                    {
                        var next = new GridPoint(current.point.X + (command == "R" ? 1 : command == "L" ? -1 : 0), current.point.Y + (command == "D" ? 1 : command == "U" ? -1 : 0));
                        if (next.X >= 0 && next.Y >= 0 && next.X < map.Size && next.Y < map.Size && !map.Blocked.Contains(next) && visited.Add(next))
                            queue.Enqueue((next, current.commands.Concat(new[] { command }).ToArray()));
                    }
                }
            }
            else if (puzzle.Energy != null)
            {
                EnergyPuzzle game = puzzle.Energy; if (game.Edges.Count > 20) throw new InvalidDataException("Bounded intro energy puzzle required.");
                for (int mask = 1; mask < (1 << game.Edges.Count); mask++)
                {
                    var chosen = game.Edges.Where((edge, index) => (mask & (1 << index)) != 0).ToArray(); if (chosen.Length > game.MaximumEdges) continue;
                    var reached = new HashSet<string> { game.Source }; bool grew;
                    do { int before = reached.Count; foreach (EnergyPuzzle.Edge edge in chosen) if (reached.Contains(edge.A) || reached.Contains(edge.B)) { reached.Add(edge.A); reached.Add(edge.B); } grew = reached.Count != before; } while (grew);
                    if (game.Targets.All(reached.Contains)) return chosen.Select(edge => "Edge" + edge.A + edge.B).ToArray();
                }
            }
            else if (puzzle.Sequence != null)
            {
                SequencePuzzle game = puzzle.Sequence; var remaining = game.Cards.Select(card => card.Id).ToList(); var buttons = new List<string>();
                while (remaining.Count > 0)
                { string? next = remaining.FirstOrDefault(id => !game.Precedence.Any(rule => rule.After == id && remaining.Contains(rule.Before))); if (next == null) break; buttons.Add("Sequence" + next); remaining.Remove(next); }
                if (remaining.Count == 0) return buttons.ToArray();
            }
            throw new InvalidDataException("No bounded valid UI solution.");
        }
        private IEnumerator SwitchProfile(int index)
        {
            Panel.Close(); yield return Idle(); Need(!Panel.IsOpen, "R1_closed_before_profile_switch_" + index);
            ClickRoot("ProfileCard"); yield return null; ClickRoot("Profile" + index); yield return null;
            Button? reveal = owner!.GetComponentsInChildren<Button>(true).SingleOrDefault(button => button.name == "Reveal");
            if (reveal != null && reveal.gameObject.activeInHierarchy) reveal.onClick.Invoke();
            Need(owner.View!.CurrentProfileSlot == (index == 0 ? SyntheticProfileSlot.A : SyntheticProfileSlot.B), "normal_HQ_profile_button_" + index);
        }
        private void Open(string page) { Panel.Open(page, "A", 1); }
        private void Click(string name) => InvokeButton(Panel.gameObject, name);
        private void ClickRoot(string name) => InvokeButton(owner!.gameObject, name);
        private static void InvokeButton(GameObject root, string name)
        { Button button = root.GetComponentsInChildren<Button>(false).Single(item => item.name == name); if (!button.IsInteractable()) throw new InvalidOperationException("Own UI action disabled."); button.onClick.Invoke(); }
        private InputField Field(string name) => Panel.GetComponentsInChildren<InputField>(false).Single(field => field.name == name);
        private bool Has(string name) => Panel.GetComponentsInChildren<Button>(false).Any(button => button.name == name);
        private string Text() => string.Join("\n", Panel.GetComponentsInChildren<Text>(false).Select(text => text.text));
        private void RequireNoError() { if (Panel.LastErrorCode.Length != 0) throw new InvalidOperationException("Canonical UI action refused."); }
        private IEnumerator Idle() { yield return null; yield return Until(() => !Panel.Busy, 45); yield return null; }
        private static IEnumerator Until(Func<bool> condition, float seconds)
        { float deadline = Time.realtimeSinceStartup + seconds; while (!condition()) { if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("Bounded UI wait."); yield return null; } }
        private void Need(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
        private Pin[] LegacyPins() => Directory.GetFiles(owner!.SaveRoot!, "*.json", SearchOption.AllDirectories)
            .Where(path => path.Contains("StoriesPuzzles-local-v1") || Path.GetFileName(path).StartsWith("chalk-duel-", StringComparison.Ordinal))
            .Select(path => new Pin { path = Path.GetRelativePath(owner.SaveRoot!, path), sha = Hash(File.ReadAllBytes(path)) }).ToArray();
        private void CheckLegacy(Pin[] pins)
        {
            foreach (Pin pin in pins)
            { string file = OwnedFile(owner!.SaveRoot!, pin.path); Need(File.Exists(file) && Hash(File.ReadAllBytes(file)) == pin.sha, "original_story_puzzle_duel_bytes_unchanged_" + checks.Count); }
        }
        private string ScopeRoot()
        { string suffix = new DirectoryInfo(owner!.SaveRoot!).Name; return Path.Combine(Application.persistentDataPath, "R1-v1", suffix.StartsWith("proof-", StringComparison.Ordinal) ? suffix : "interactive"); }
        private string CheckpointPath(string id)
        { if (!Guid.TryParseExact(id, "N", out _)) throw new InvalidDataException(); return OwnedFile(ScopeRoot(), "c01-delivery-private/" + id + R1PlatformSecurity.ProtectedExtension); }
        private static string OwnedFile(string root, string relative)
        {
            root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (Path.IsPathRooted(relative) || relative.Split('/', '\\').Any(part => part == "." || part == ".." || part.Length == 0)) throw new IOException("Unsafe diagnostic relative path.");
            string path = Path.GetFullPath(Path.Combine(root, relative));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Diagnostic storage escape.");
            for (string? at = path; at != null; at = Path.GetDirectoryName(at))
                if ((File.Exists(at) || Directory.Exists(at)) && (File.GetAttributes(at) & FileAttributes.ReparsePoint) != 0) throw new IOException("Diagnostic reparse path refused.");
            return path;
        }
        private void WriteCheckpoint(string id, Checkpoint value)
        {
            string path = CheckpointPath(id); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            byte[] plain = Encoding.UTF8.GetBytes(JsonUtility.ToJson(value)); byte[] encrypted;
            try { encrypted = R1PlatformSecurity.PayloadProtector("C01-delivery:" + path).Protect(plain); } finally { Array.Clear(plain, 0, plain.Length); }
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); file.Write(encrypted, 0, encrypted.Length); file.Flush(true);
        }
        private Checkpoint ReadCheckpoint(string id)
        {
            string path = CheckpointPath(id); byte[] plain = R1PlatformSecurity.PayloadProtector("C01-delivery:" + path).Unprotect(File.ReadAllBytes(path));
            try { Checkpoint? saved = JsonUtility.FromJson<Checkpoint>(Encoding.UTF8.GetString(plain)); return saved != null && saved.schema == 1 ? saved : throw new InvalidDataException("Unknown protected checkpoint retained."); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
        private IEnumerator Capture(string name)
        {
            // This preflight proves real UI/HTTP behavior, not Editor batch
            // framebuffer pixels. Actual Android phases always render/capture.
            if (Application.isEditor && Application.isBatchMode)
            { yield return null; Need(true, "editor_preflight_no_frame_claim_" + name); yield break; }
            yield return null; yield return new WaitForEndOfFrame();
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            { image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); image.Apply(); Color32[] pixels = image.GetPixels32(); Color32 first = pixels[0];
                Need(pixels.Any(pixel => pixel.r != first.r || pixel.g != first.g || pixel.b != first.b), "nonuniform_rendered_" + name);
                File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG()); }
            finally { Destroy(image); }
        }
        private static string Hash(byte[] bytes) { using SHA256 sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        private static string Option(string prefix) => Environment.GetCommandLineArgs().FirstOrDefault(value => value.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length) ?? "";
    }
}

#endif
