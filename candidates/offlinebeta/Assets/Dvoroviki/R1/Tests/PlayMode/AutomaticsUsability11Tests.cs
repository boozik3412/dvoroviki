#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    /// <summary>Actual uGUI + production API/codec with GET-only deferred transport; no sockets, device or real accounts.</summary>
    public sealed class AutomaticsUsability11Tests
    {
        private const string A = "11111111-1111-4111-8111-111111111111";
        private const string B = "22222222-2222-4222-8222-222222222222";
        private const string MatchId = "33333333-3333-4333-8333-333333333333";
        private const string ReceiptId = "44444444-4444-4444-8444-444444444444";
        private GameObject? root;
        private R1HttpApi? api;
        private R1Credentials? credentials;
        private DeferredGets? transport;
        private sealed class FixtureProtector : IPayloadProtector
        {
            public byte[] Protect(byte[] data) => (byte[])data.Clone();
            public byte[] Unprotect(byte[] data) => (byte[])data.Clone();
        }
        // Same HttpMessageHandler fixture mechanism already used by C05FullFrameTests.
        private sealed class DeferredGets : HttpMessageHandler
        {
            public readonly TaskCompletionSource<HttpResponseMessage> Receipt = new TaskCompletionSource<HttpResponseMessage>();
            public readonly TaskCompletionSource<HttpResponseMessage> Profile = new TaskCompletionSource<HttpResponseMessage>();
            public int ReceiptRequests, ProfileRequests;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (request.Method != HttpMethod.Get) throw new InvalidOperationException("GET-only lifetime fixture");
                if (request.RequestUri!.AbsolutePath == "/v1/receipts/" + ReceiptId) { ReceiptRequests++; return Receipt.Task; }
                if (request.RequestUri.AbsolutePath == "/v1/profile") { ProfileRequests++; return Profile.Task; }
                throw new InvalidOperationException("Unexpected fixture path");
            }
        }
        private static FieldInfo Field(string name) => typeof(R1Panel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private static MethodInfo Method(string name) => typeof(R1Panel).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private R1Panel Panel()
        {
            root = new GameObject("Auto11UI");
            R1Panel panel = root.AddComponent<R1Panel>();
            Method("BuildCanvas").Invoke(panel, null); return panel;
        }
        private static ProfileState Profile(string key, long revision = 1) => new ProfileState {
            profile_key = key, revision = revision, active_hero_id = "55555555-5555-4555-8555-555555555555",
            heroes = new[] { new Hero { hero_id = "55555555-5555-4555-8555-555555555555", archetype = "impulse", level = 1, stage = 1 } },
            equipped_item_ids = Array.Empty<string>(), inventory = Array.Empty<string>(), policy_gates = Array.Empty<string>(), pending_receipts = Array.Empty<Receipt>() };
        private static HttpResponseMessage Reply(object value) => new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(JsonConvert.SerializeObject(value), Encoding.UTF8, "application/json") };
        private static Receipt Award() => new Receipt {
            receipt_id = ReceiptId, event_id = "66666666-6666-4666-8666-666666666666", status = "accepted",
            reward_state = "granted", rules_version = "r1-rewards-20261021.1", revision = 9,
            hero_xp = new[] { new ReceiptHeroXpItem { hero_id = "55555555-5555-4555-8555-555555555555", xp = 30 } },
            reasons = Array.Empty<string>(), xp_delta = 30 };
        private static MatchSnapshot Result() => new MatchSnapshot {
            match_id = MatchId, mode = "automatics", state = "settled", self_seat = 0, revision = 3,
            server_time = DateTimeOffset.UtcNow.ToString("o"),
            seats = new[] { new Seat { seat = 0 }, new Seat { seat = 1 } },
            result = new MatchResult { outcome = "win", reason = "tick_limit", receipt_id = ReceiptId, reward_state = "granted" } };
        private (R1Panel Panel, R1LocalProfile Local, MatchSnapshot State) ResultPanel()
        {
            R1Panel panel = Panel();
            var endpoint = new Uri("http://127.0.0.1:18200");
            var codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            transport = new DeferredGets(); api = new R1HttpApi(endpoint, true, codec, transport);
            credentials = R1Credentials.FromSession(new Session { access_token = "auto11-synthetic-test-only",
                token_type = "Bearer", purpose = "profile_login", profile_key = A, fixture_only = true,
                expires_utc = DateTimeOffset.UtcNow.AddMinutes(10).ToString("o"), age_policy_state = "unknown" }, endpoint);
            string storage = Path.Combine(Application.temporaryCachePath, "auto11-ui-fixtures", Guid.NewGuid().ToString("N"));
            var local = new R1LocalProfile(storage, "A", new FixtureProtector()); ProfileState profile = Profile(A); local.Bind(profile, endpoint);
            var connection = new R1MatchConnection(api, codec, credentials, new MatchReference { match_id = MatchId, seat = 0 });
            MatchSnapshot state = Result(); Assert.That(connection.Projection.Apply(0, state), Is.True);
            Field("local").SetValue(panel, local); Field("profile").SetValue(panel, profile);
            Field("api").SetValue(panel, api); Field("codec").SetValue(panel, codec); Field("credentials").SetValue(panel, credentials);
            Field("match").SetValue(panel, connection); Field("page").SetValue(panel, "match");
            Method("AutoResultActions").Invoke(panel, new object[] { state });
            return (panel, local, state);
        }
        private IEnumerator Until(Func<bool> condition)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(5);
            while (!condition()) { Assert.That(DateTime.UtcNow, Is.LessThan(end)); yield return null; }
        }
        private void ClickReceipt() => root!.GetComponentsInChildren<Button>(false).Single(b => b.name == "MatchReceipt").onClick.Invoke();

        [UnityTest] public IEnumerator CurrentReceiptStillRefreshesTheOriginalProfileAndDisplaysConfirmedAmounts()
        {
            var setup = ResultPanel(); ClickReceipt(); yield return Until(() => transport!.ReceiptRequests == 1);
            transport!.Receipt.SetResult(Reply(Award())); yield return Until(() => transport.ProfileRequests == 1);
            transport.Profile.SetResult(Reply(Profile(A, 9))); yield return Until(() => !setup.Panel.Busy);
            Assert.That(setup.Local.CachedProfile!.revision, Is.EqualTo(9));
            Assert.That(setup.Panel.ServerProfile!.profile_key, Is.EqualTo(A));
            Assert.That(setup.Panel.ServerProfile.revision, Is.EqualTo(9));
            Assert.That(root!.GetComponentsInChildren<Text>(false).Any(t => t.name == "AutoReceiptAmounts"), Is.True);
            Assert.That(transport.ReceiptRequests, Is.EqualTo(1)); Assert.That(transport.ProfileRequests, Is.EqualTo(1));
            Assert.That(setup.Panel.LastErrorCode, Is.Empty);
        }

        [UnityTest] public IEnumerator LateReceiptAfterProfileReplacementDoesNotRequestOrApplyAnotherProfile()
        {
            var setup = ResultPanel(); ClickReceipt(); yield return Until(() => transport!.ReceiptRequests == 1);
            var replacement = Profile(B);
            string storage = Path.Combine(Application.temporaryCachePath, "auto11-ui-fixtures", Guid.NewGuid().ToString("N"));
            var nextLocal = new R1LocalProfile(storage, "B", new FixtureProtector()); nextLocal.Bind(replacement, api!.Endpoint);
            Field("local").SetValue(setup.Panel, nextLocal); Field("profile").SetValue(setup.Panel, replacement);
            Field("slot").SetValue(setup.Panel, "B"); Field("page").SetValue(setup.Panel, "team");
            Method("Begin").Invoke(setup.Panel, new object[] { "Replacement profile view", true });
            transport!.Receipt.SetResult(Reply(Award())); yield return Until(() => !setup.Panel.Busy);
            Assert.That(transport.ProfileRequests, Is.Zero);
            Assert.That(Field("profile").GetValue(setup.Panel), Is.SameAs(replacement));
            Assert.That(nextLocal.CachedProfile!.revision, Is.EqualTo(1));
            Assert.That(setup.Panel.CurrentPage, Is.EqualTo("team"));
            Assert.That(root!.GetComponentsInChildren<Transform>(false).Any(t => t.name == "AutoReceipt"), Is.False);
        }

        [UnityTest] public IEnumerator LateProfileRefreshAfterViewChangeCannotSaveOrRenderOldReceipt()
        {
            var setup = ResultPanel(); ClickReceipt(); yield return Until(() => transport!.ReceiptRequests == 1);
            transport!.Receipt.SetResult(Reply(Award())); yield return Until(() => transport.ProfileRequests == 1);
            object originalProfile = Field("profile").GetValue(setup.Panel)!;
            Field("page").SetValue(setup.Panel, "team");
            Method("Begin").Invoke(setup.Panel, new object[] { "New view same profile", true });
            transport.Profile.SetResult(Reply(Profile(A, 9))); yield return Until(() => !setup.Panel.Busy);
            Assert.That(setup.Local.CachedProfile!.revision, Is.EqualTo(1));
            Assert.That(Field("profile").GetValue(setup.Panel), Is.SameAs(originalProfile));
            Assert.That(setup.Panel.CurrentPage, Is.EqualTo("team"));
            Assert.That(root!.GetComponentsInChildren<Transform>(false).Any(t => t.name == "AutoReceipt"), Is.False);
        }

        [UnityTest] public IEnumerator LateReceiptAfterMatchReplacementDoesNotFetchProfileOrReplaceCurrentMatch()
        {
            var setup = ResultPanel(); ClickReceipt(); yield return Until(() => transport!.ReceiptRequests == 1);
            using var original = (R1MatchConnection)Field("match").GetValue(setup.Panel)!;
            var codec = (WireCodec)Field("codec").GetValue(setup.Panel)!;
            string otherId = "77777777-7777-4777-8777-777777777777";
            var replacement = new R1MatchConnection(api!, codec, credentials!, new MatchReference { match_id = otherId, seat = 0 });
            MatchSnapshot next = Result(); next.match_id = otherId;
            Assert.That(replacement.Projection.Apply(0, next), Is.True);
            Field("match").SetValue(setup.Panel, replacement);
            transport!.Receipt.SetResult(Reply(Award())); yield return Until(() => !setup.Panel.Busy);
            Assert.That(transport.ProfileRequests, Is.Zero);
            Assert.That(Field("match").GetValue(setup.Panel), Is.SameAs(replacement));
            Assert.That(setup.Local.CachedProfile!.revision, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator DirectThresholdSelectionAndLiveLocksRespectExistingEditableStates()
        {
            R1Panel panel = Panel(); var draft = R1AutomaticsProgram.Default();
            R1AutomaticsProgram.SetCondition(draft.cards[0], "hp_at_most");
            MatchSnapshot state = new MatchSnapshot { mode = "automatics", state = "waiting", self_seat = 0,
                seats = new[] { new Seat { seat = 0 }, new Seat { seat = 1 } } };
            bool connected = true, fresh = true, pending = false, view = true;
            bool Allowed() => view && R1AutomaticsMatchView.Editable(state, connected, fresh, pending);
            int writes = 0;
            var choices = (Button[])Method("Auto11ThresholdChoices").Invoke(panel, new object[] { draft.cards[0], new Func<bool>(Allowed), new Action(() => writes++) })!;
            Assert.That(choices.Length, Is.EqualTo(12));
            var guard = root!.AddComponent<AutomaticsDraftEditGuard>(); guard.Bind(Allowed, choices);
            choices.Single(b => b.name == "AutoThreshold-12").onClick.Invoke();
            Assert.That(draft.cards[0].threshold, Is.EqualTo(12)); Assert.That(writes, Is.EqualTo(1));
            foreach (int blocked in Enumerable.Range(0, 6))
            {
                connected = fresh = view = true; pending = false; state.state = "waiting"; state.seats[0].ready = false;
                if (blocked == 0) state.seats[0].ready = true;
                if (blocked == 1) state.state = "running";
                if (blocked == 2) connected = false;
                if (blocked == 3) fresh = false;
                if (blocked == 4) pending = true;
                if (blocked == 5) view = false;
                typeof(AutomaticsDraftEditGuard).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(guard, null);
                Assert.That(choices.All(b => !b.interactable), Is.True);
                choices[0].onClick.Invoke(); Assert.That(draft.cards[0].threshold, Is.EqualTo(12));
            }
            Assert.That(writes, Is.EqualTo(1));
            R1AutomaticsProgram.SetCondition(draft.cards[0], "energy_at_least");
            var energy = (Button[])Method("Auto11ThresholdChoices").Invoke(panel, new object[] { draft.cards[0], new Func<bool>(() => true), new Action(() => writes++) })!;
            Assert.That(energy.Length, Is.EqualTo(6)); energy[5].onClick.Invoke();
            Assert.That(draft.cards[0].threshold, Is.EqualTo(6));
            yield return null;
        }

        [UnityTest] public IEnumerator FirstLastAndSliderSeekUseOnlyRecordedFramesAndSynchronisePosition()
        {
            R1Panel panel = Panel();
            var ticks = Enumerable.Range(1, 3).Select(t => new AutomaticsTick { tick = t, robots = new[] {
                new RobotTick { hp_before = 12, hp_after = 12, refilled_energy = 4, energy_after = 2, x = t, y = 2, selected_card = 1, action = "shield", reason = "selected", shield = 2 },
                new RobotTick { hp_before = 12, hp_after = 12, refilled_energy = 4, energy_after = 3, x = 6 - t, y = 2, selected_card = 0, action = "move", reason = "selected" } } }).ToArray();
            var replay = R1AutomaticsReplay.Read(new MatchReplay { match_id = MatchId, state = "settled", rules_version = WireContractPin.AutomaticsRules,
                initial_state = new AutomaticsState { tick = 0, robots = new[] { new RobotState { hp = 12, energy = 3, x = 0, y = 2 }, new RobotState { hp = 12, energy = 3, x = 6, y = 2 } } }, ticks = ticks }, MatchId);
            var controls = root!.AddComponent<AutomaticsReplayControls>();
            Slider slider = (Slider)Method("Auto11ReplayPosition").Invoke(panel, new object[] { replay.Frames.Count, controls })!;
            Text Text(string name) { var g = new GameObject(name, typeof(RectTransform), typeof(Text)); g.transform.SetParent(root.transform, false); return g.GetComponent<Text>(); }
            Button Button(string name) { var g = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)); g.transform.SetParent(root.transform, false); Text(name + "Text").transform.SetParent(g.transform, false); return g.GetComponent<Button>(); }
            long shown = -1, card = -1;
            controls.Configure(replay, 0, null, Text("Clock"), Text("Details"), Button("Play"), Button("Previous"), Button("Next"),
                frame => { shown = frame.Tick; card = frame.Robots[0].SelectedCard; }, Button("First"), Button("Last"), slider);
            controls.Last(); Assert.That(shown, Is.EqualTo(3)); Assert.That(slider.value, Is.EqualTo(3));
            controls.First(); Assert.That(shown, Is.EqualTo(0)); Assert.That(slider.value, Is.Zero);
            slider.value = 2; Assert.That(shown, Is.EqualTo(2)); Assert.That(card, Is.EqualTo(1));
            controls.Previous(); Assert.That(shown, Is.EqualTo(1)); Assert.That(slider.value, Is.EqualTo(1));
            controls.enabled = false; slider.value = 3; Assert.That(shown, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest] public IEnumerator PendingAndZeroReceiptDoNotDisplayGrantedAmounts()
        {
            R1Panel panel = Panel();
            foreach (var scenario in new[] { (Reward: "pending_policy", Status: "accepted"), (Reward: "zero", Status: "accepted"),
                (Reward: "unexpected_future_state", Status: "accepted"), (Reward: "granted", Status: "pending_review"),
                (Reward: "granted", Status: "partial"), (Reward: "granted", Status: "rejected"), (Reward: "granted", Status: "accepted") })
            {
                Method("Begin").Invoke(panel, new object[] { "Receipt display fixture", true });
                Receipt receipt = Award(); receipt.reward_state = scenario.Reward; receipt.status = scenario.Status;
                Method("Auto11Receipt").Invoke(panel, new object[] { receipt });
                bool amounts = root!.GetComponentsInChildren<Text>(false).Any(t => t.name == "AutoReceiptAmounts");
                Assert.That(amounts, Is.EqualTo(scenario.Status == "accepted" && scenario.Reward == "granted"));
            }
            yield return null;
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            transport?.Receipt.TrySetCanceled(); transport?.Profile.TrySetCanceled();
            if (root != null) UnityEngine.Object.Destroy(root); root = null;
            api?.Dispose(); api = null; credentials?.Dispose(); credentials = null;
            yield return null;
            // Unique synthetic fixture directories are retained for normal test-run cleanup; no personal save/key roots read or recursive deletion.
        }
    }
}
