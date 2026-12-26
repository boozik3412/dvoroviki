#nullable enable
#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DV_R1_INTERNAL_FIXTURE)
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    // Deliberate synthetic callback ordering. No HTTP/WS connection, server,
    // rewards, actual player identity or physical-device claim is made.
    public static class C06CallbackScenario
    {
        private sealed class NoHttp : HttpMessageHandler
        { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => throw new InvalidOperationException("C06 callback scenario must never send HTTP."); }
        private sealed class Scene
        {
            public GameObject Root = null!; public R1Panel Panel = null!; public R1MatchConnection Match = null!; public R1LocalProfile Local = null!; public R1Credentials Credentials = null!;
            public string Profile = "", MatchId = ""; public int Sends;
        }
        private static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);
        private static void Set(object target, string field, object? value) => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
        private static void Update(Scene s) => typeof(R1Panel).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.Panel, null);
        private static string Footer(Scene s) => Get<Text>(s.Panel, "notice").text;
        private static string Pending(Scene s) => Get<string?>(s.Match, "pendingId") ?? "";
        private static void Click(Scene s, string name) => s.Panel.GetComponentsInChildren<Button>(false).Single(x => x.name == name).onClick.Invoke();
        private static MatchSnapshot Snapshot(Scene s, long revision, string state = "running") => new MatchSnapshot { match_id = s.MatchId, mode = "chalk", state = state, revision = revision, self_seat = 0, server_time = DateTimeOffset.UtcNow.AddMilliseconds(revision).ToString("o"), seats = new[] { new Seat { seat = 0, alias = "Тестовый игрок", connected = true, ready = false, role = "player" }, new Seat { seat = 1, alias = "Синтетический партнёр", connected = true, ready = false, role = "player" } }, chalk = new ChalkView { board = Enumerable.Repeat("empty", 25).ToArray(), clocks_ms = new long[] { 60000, 60000 }, current_seat = 0 } };
        private static void Queue(Scene s, string? command, string? error, long revision, long generation = 1, bool accepted = true, string state = "running")
        {
            MatchSnapshot snapshot = Snapshot(s, revision, state);
            MatchReply? reply = command == null ? null : new MatchReply { type = error == null ? "ack" : "error", command_id = command, accepted = accepted, snapshot = snapshot, error = error == null ? null : new Dvoroviki.R1.Wire.Error { code = error, message_key = error, request_id = Guid.NewGuid().ToString("D"), retryable = false } };
            var ctor = typeof(MatchUpdate).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single(x => x.GetParameters().Length == 4);
            var value = (MatchUpdate)ctor.Invoke(new object?[] { generation, snapshot, reply, error });
            Get<ConcurrentQueue<MatchUpdate>>(s.Match, "updates").Enqueue(value);
        }
        private static Scene Create(string storage, string slot = "A", R1Panel? reuse = null)
        {
            var s = new Scene { Profile = Guid.NewGuid().ToString("D"), MatchId = Guid.NewGuid().ToString("D") };
            s.Local = new R1LocalProfile(storage, slot);
            var endpoint = new Uri("http://127.0.0.1:18208");
            s.Credentials = R1Credentials.FromSession(new Session { access_token = "C06-synthetic-callback-only-no-server", token_type = "Bearer", purpose = "profile_login", profile_key = s.Profile, fixture_only = true, expires_utc = DateTimeOffset.UtcNow.AddHours(1).ToString("o") }, endpoint);
            s.Local.Bind(new ProfileState { profile_key = s.Profile, active_hero_id = Guid.NewGuid().ToString("D"), revision = 1, sparks = 0 }, endpoint); s.Local.SaveSession(s.Credentials, endpoint);
            s.Root = reuse == null ? new GameObject("C06ActualCallbackUi") : reuse.gameObject; s.Panel = reuse ?? s.Root.AddComponent<R1Panel>();
            if (reuse == null) s.Panel.Configure(storage + "/old-empty", storage, () => { }); s.Panel.Open("network", slot, 1);
            R1HttpApi api = Get<R1HttpApi>(s.Panel, "api");
            s.Match = new R1MatchConnection(api, new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes), s.Credentials, new MatchReference { match_id = s.MatchId, room_code = "C06-SYNTHETIC", revision = 1, state = "running", seat = 0, rules_version = WireContractPin.ChalkRules }, s.Local);
            Set(s.Match, "controlledSend", new Func<byte[], CancellationToken, Task>((bytes, cancel) => { s.Sends++; return Task.CompletedTask; })); Set(s.Match, "generation", 1L); s.Match.Projection.RebindGeneration(1);
            Set(s.Panel, "match", s.Match); Queue(s, null, null, 1); Update(s); s.Panel.Open("match", slot, 1); return s;
        }
        private static IEnumerator Send(Scene s)
        { Click(s, "Cell0"); Click(s, "ConfirmNetworkMove"); for (int i = 0; i < 3; i++) yield return null; if (s.Panel.Busy || !s.Match.CommandPending || s.Sends != 1) throw new InvalidOperationException("Actual UI/send-before-ACK precondition failed."); }
        private static IEnumerator NewerError(Scene s)
        { typeof(R1Panel).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.Panel, new object[] { new Func<Task>(() => throw new R1ApiException("rate_limited", 429)) }); yield return null; }
        private static IEnumerator NewerSuccess(Scene s)
        { typeof(R1Panel).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.Panel, new object[] { new Func<Task>(() => { typeof(R1Panel).GetProperty("feedback", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s.Panel, "Новое подтверждение страницы сохранено."); return Task.CompletedTask; }) }); yield return null; }
        private static IEnumerator Destroy(Scene s) { s.Match.Dispose(); s.Credentials.Dispose(); UnityEngine.Object.Destroy(s.Root); yield return null; }
        public static IEnumerator Run(string folder, Action<string, bool> check, Func<string, IEnumerator>? capture = null)
        {
            Directory.CreateDirectory(folder);
            for (int variant = 0; variant < 2; variant++)
            {
                Scene s = Create(folder + "/other-" + variant); yield return Send(s); string id = Pending(s);
                s.Panel.Open("social", "A", 1); if (variant == 0) yield return NewerError(s); else yield return NewerSuccess(s); string text = Footer(s), code = s.Panel.LastErrorCode;
                if (capture != null) yield return capture("01-newer-other-page-" + variant);
                Queue(s, id, null, 2); Update(s); s.Panel.Open("social", "A", 1);
                check("delayed-ACK-preserves-newer-other-page-" + (variant == 0 ? "error" : "confirmation"), Footer(s) == text && s.Panel.LastErrorCode == code);
                check("own-ACK-completes-original-command-not-other-state-" + variant, !s.Match.CommandPending);
                if (capture != null) yield return capture("02-after-old-ACK-other-page-" + variant); yield return Destroy(s);
            }
            {
                Scene s = Create(folder + "/late-error"); yield return Send(s); string id = Pending(s); s.Panel.Open("social", "A", 1); yield return NewerSuccess(s); string text = Footer(s);
                Queue(s, id, "stale_revision", 2, accepted: false); Update(s); s.Panel.Open("social", "A", 1);
                check("delayed-match-error-does-not-contaminate-social", Footer(s) == text && s.Panel.LastErrorCode == ""); s.Panel.Open("match", "A", 1);
                check("return-to-match-retains-real-server-error", Footer(s) == R1ApiException.UserMessage("stale_revision"));
                if (capture != null) yield return capture("03-scoped-match-error-on-return"); yield return Destroy(s);
            }
            {
                Scene s = Create(folder + "/newer-match-error"); yield return Send(s); string id = Pending(s);
                Queue(s, null, "network_unavailable", 2); Update(s); s.Panel.Open("match", "A", 1); string text = Footer(s);
                Queue(s, id, null, 3); Update(s); s.Panel.Open("match", "A", 1);
                check("older-ACK-does-not-clear-newer-match-error", Footer(s) == text && s.Panel.LastErrorCode == "network_unavailable" && !s.Match.CommandPending);
                if (capture != null) yield return capture("04-newer-match-error-after-old-ACK"); yield return Destroy(s);
            }
            {
                string storage = folder + "/profile-boundary"; Scene a = Create(storage); yield return Send(a); string old = Pending(a); Set(a.Panel, "match", null); a.Match.Dispose(); a.Credentials.Dispose();
                Scene b = Create(storage, "B", a.Panel); yield return Send(b); string current = Pending(b); b.Panel.Open("social", "B", 1); yield return NewerSuccess(b); string text = Footer(b);
                Queue(b, old, null, 2); Update(b); b.Panel.Open("social", "B", 1);
                check("old-profile-command-ACK-preserves-B-notice-and-pending", Footer(b) == text && b.Match.CommandPending && Pending(b) == current); yield return Destroy(b);
            }
            {
                Scene s = Create(folder + "/preparation"); Queue(s, null, null, 2, state: "waiting"); Update(s);
                Task prepare = (Task)typeof(R1Panel).GetMethod("SendPreparation", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.Panel, new object[] { "ready", new Empty() });
                yield return null; string first = Pending(s); Queue(s, first, "stale_revision", 3, accepted: false, state: "waiting"); Update(s);
                DateTime end = DateTime.UtcNow.AddSeconds(4); while (Pending(s) == first || Pending(s).Length == 0) { if (DateTime.UtcNow >= end) break; yield return null; }
                string retry = Pending(s); check("preparation-new-ID-only-after-explicit-stale-ACK", retry.Length > 0 && retry != first);
                Queue(s, retry, null, 4, state: "waiting"); Update(s); while (!prepare.IsCompleted && DateTime.UtcNow < end) yield return null;
                check("preparation-completion-error-status-still-correct", prepare.IsCompleted && !prepare.IsFaulted && s.Panel.LastErrorCode == "" && !s.Match.CommandPending); yield return Destroy(s);
            }
        }
    }
}
#endif
