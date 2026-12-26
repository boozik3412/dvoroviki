#if UNITY_EDITOR
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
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
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    // Complete production Canvas, using the C05 camera mechanism and fresh GET-only demonstration DTOs.
    // No connection flags, production code, recorded credentials or old profile roots are changed.
    public sealed class CurrentAutomaticsFullCanvasCaptureTests
    {
        private const string Project = "X:/DvorovikiBuilds/dv-automatics-capture-20261109/capture01/materialized/client";
        private const string Output = "X:/DvorovikiBuilds/dv-automatics-capture-20261109/capture01/frames/run03";
        private const string ProfileId = "11111111-1111-4111-8111-111111111111";
        private const string MatchId = "33333333-3333-4333-8333-333333333333";
        private const string ReceiptId = "44444444-4444-4444-8444-444444444444";
        private const string HeroId = "55555555-5555-4555-8555-555555555555";
        private GameObject? host, cameraHost;
        private R1Panel panel = null!;
        private Camera camera = null!;
        private RenderTexture target = null!;
        private R1HttpApi? api;
        private R1Credentials? credentials;
        private CaptureGets transport = null!;
        private readonly List<object> frames = new List<object>();
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] data) => (byte[])data.Clone(); public byte[] Unprotect(byte[] data) => (byte[])data.Clone(); }
        private sealed class CaptureGets : HttpMessageHandler
        {
            public readonly List<string> Paths = new List<string>();
            public int ForbiddenRequests;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (request.Method != HttpMethod.Get) { ForbiddenRequests++; throw new InvalidOperationException("Capture fixture is GET-only; no network or mutations."); }
                string path = request.RequestUri!.AbsolutePath;
                object value;
                if (path == "/v1/profile") value = Profile(9);
                else if (path == "/v1/receipts/" + ReceiptId) value = Award();
                else if (path == "/v1/matches/" + MatchId + "/replay") value = Replay();
                else { ForbiddenRequests++; throw new InvalidOperationException("Unlisted capture GET."); }
                Paths.Add(path);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(JsonConvert.SerializeObject(value), Encoding.UTF8, "application/json") });
            }
        }
        private static ProfileState Profile(long revision) => new ProfileState {
            profile_key = ProfileId, revision = revision, active_hero_id = HeroId,
            heroes = new[] { new Hero { hero_id = HeroId, archetype = "impulse", level = 1, stage = 1 } },
            equipped_item_ids = Array.Empty<string>(), inventory = Array.Empty<string>(),
            policy_gates = Array.Empty<string>(), pending_receipts = Array.Empty<Receipt>()
        };
        private static Receipt Award() => new Receipt {
            receipt_id = ReceiptId, event_id = "66666666-6666-4666-8666-666666666666", status = "accepted",
            reward_state = "zero", rules_version = "r1-rewards-20261021.1", revision = 9, xp_delta = 0,
            hero_xp = Array.Empty<ReceiptHeroXpItem>(), reasons = Array.Empty<string>()
        };
        private static RobotState Robot(long hp, long energy, long x) => new RobotState { hp = hp, energy = energy, x = x, y = 2 };
        private static RobotTick Sample(int tick, long x) => new RobotTick {
            hp_before = 12, hp_after = 12, refilled_energy = tick == 1 ? 4 : tick == 2 ? 5 : 6,
            energy_after = tick == 1 ? 4 : tick == 2 ? 5 : 6,
            x = x, y = 2, selected_card = -1, action = "wait", reason = "no_condition"
        };
        private static MatchReplay Replay() => new MatchReplay {
            match_id = MatchId, rules_version = WireContractPin.AutomaticsRules, state = "settled",
            initial_state = new AutomaticsState { tick = 0, robots = new[] { Robot(12, 3, 1), Robot(12, 3, 5) } },
            // Fixed sixty-slot draw recording: both conditions remain false, positions/HP do not change.
            // This supplies demonstration DTO rows only; no combat engine or live match is run.
            ticks = Enumerable.Range(1, 60).Select(tick => new AutomaticsTick {
                tick = tick, robots = new[] { Sample(tick, 1), Sample(tick, 5) }
            }).ToArray(), programs = Array.Empty<MatchReplayProgramsItem>(), moves = Array.Empty<MatchReplayMovesItem>()
        };
        private static MatchSnapshot Snapshot(string state, long revision, AutomaticsBlueprint draft) => new MatchSnapshot {
            match_id = MatchId, mode = "automatics", state = state, self_seat = 0, revision = revision,
            server_time = DateTimeOffset.UtcNow.ToString("o"),
            seats = new[] { new Seat { seat = 0, connected = false }, new Seat { seat = 1, connected = false } },
            automatics = new AutomaticsView { tick = state == "settled" ? 60 : 0, rules_version = WireContractPin.AutomaticsRules,
                robots = state == "settled" ? new[] { Robot(12, 6, 1), Robot(12, 6, 5) } : new[] { Robot(12, 3, 1), Robot(12, 3, 5) }, self_blueprint = draft },
            result = state == "settled" ? new MatchResult { outcome = "draw", reason = "tick_limit", receipt_id = ReceiptId, reward_state = "zero" } : null
        };
        private static FieldInfo Field(string name) => typeof(R1Panel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private object? Call(string name, params object[] args) => typeof(R1Panel).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, args);
        private Transform Find(string name) => host!.GetComponentsInChildren<Transform>(false).Single(x => x.name == name);
        private Button Button(string name) => Find(name).GetComponent<Button>();
        private void Click(string name) { Button button = Button(name); Assert.IsTrue(button.IsInteractable(), name); button.onClick.Invoke(); }
        private IEnumerator Idle()
        {
            yield return null; DateTime end = DateTime.UtcNow.AddSeconds(20);
            while (panel.Busy) { Assert.Less(DateTime.UtcNow, end); yield return null; }
            Assert.AreEqual(string.Empty, panel.LastErrorCode);
            for (int i = 0; i < 5; i++) yield return null;
        }
        private IEnumerator Capture(string file, string? reveal, params string[] visible)
        {
            yield return Idle();
            ScrollRect scroll = host!.GetComponentInChildren<ScrollRect>(true);
            Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            if (reveal == null) scroll.verticalNormalizedPosition = 1;
            else
            {
                Transform selected = Find(reveal); Call("Reveal", selected);
                // Scroll the real viewport to the top edge, so the first card is not clipped at its centre.
                var corners = new Vector3[4]; ((RectTransform)selected).GetWorldCorners(corners);
                float y = -scroll.content.InverseTransformPoint(corners[1]).y;
                scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(y - 12, 0, Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
            }
            for (int i = 0; i < 5; i++) yield return null;
            foreach (string name in visible)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, Find(name).position);
                Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, point, camera), name + " must be in the captured viewport");
                RawImage? stage = Find(name).GetComponent<RawImage>();
                if (stage != null)
                {
                    Assert.IsTrue(stage.enabled); Assert.IsInstanceOf<RenderTexture>(stage.texture);
                    Assert.IsTrue(((RenderTexture)stage.texture).IsCreated(), "Current production Workshop must actually render into its stage.");
                }
            }
            Assert.IsTrue(host.GetComponentsInChildren<Canvas>(true).Single().renderMode == RenderMode.ScreenSpaceCamera);
            RenderTexture? previous = RenderTexture.active; var pixels = new Texture2D(412, 915, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 412, 915), 0, 0); pixels.Apply();
                Assert.Greater(pixels.GetPixels32().Select(c => ((int)c.r << 16) | ((int)c.g << 8) | c.b).Distinct().Take(65).Count(), 64);
                byte[] bytes = pixels.EncodeToPNG();
                using (var output = new FileStream(Path.Combine(Output, file), FileMode.CreateNew, FileAccess.Write, FileShare.None)) output.Write(bytes, 0, bytes.Length);
                frames.Add(new { file, width = 412, height = 915, page = panel.CurrentPage, visible, bytes = bytes.Length,
                    source = "production full Canvas camera RenderTexture/ReadPixels", synthetic_demo = true, real_match = false, phone = false });
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
            File.WriteAllText(Path.Combine(Output, "frames.json"), JsonConvert.SerializeObject(frames, Formatting.Indented));
        }

        [UnityTest] public IEnumerator CurrentAutomaticsFullCanvasFrames()
        {
            Assert.AreEqual(BuildTarget.StandaloneWindows64, EditorUserBuildSettings.activeBuildTarget);
            Assert.AreEqual(Project + "/Assets", Application.dataPath.Replace('\\', '/'));
            Assert.IsFalse(Directory.Exists(Output), "Fresh owned capture output required."); Directory.CreateDirectory(Output);
            host = new GameObject("CurrentAutomaticsFullCanvas"); panel = host.AddComponent<R1Panel>(); Call("BuildCanvas");
            var endpoint = new Uri("http://127.0.0.1:18200");
            var codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            transport = new CaptureGets(); api = new R1HttpApi(endpoint, true, codec, transport);
            credentials = R1Credentials.FromSession(new Session { access_token = "capture-synthetic-only", token_type = "Bearer",
                purpose = "profile_login", profile_key = ProfileId, fixture_only = true, age_policy_state = "unknown",
                expires_utc = DateTimeOffset.UtcNow.AddMinutes(20).ToString("o") }, endpoint);
            var local = new R1LocalProfile(Path.Combine(Output, "fixture-save"), "A", new Protector()); local.Bind(Profile(1), endpoint);
            local.SaveMatch(new MatchReference { match_id = MatchId, seat = 0, room_code = "DEMO01" });
            var match = new R1MatchConnection(api, codec, credentials, new MatchReference { match_id = MatchId, seat = 0 }, local);
            Field("local").SetValue(panel, local); Field("profile").SetValue(panel, Profile(1)); Field("api").SetValue(panel, api);
            Field("codec").SetValue(panel, codec); Field("credentials").SetValue(panel, credentials); Field("match").SetValue(panel, match);
            var draft = R1AutomaticsProgram.Default(); R1AutomaticsProgram.SetCondition(draft.cards[0], "hp_at_most"); draft.cards[0].threshold = 6;
            R1AutomaticsProgram.SetCondition(draft.cards[1], "hp_at_most"); draft.cards[1].threshold = 3;
            Assert.IsTrue(R1AutomaticsProgram.Check(draft).Valid, "Synthetic cards must use approved conditions and installed actions.");
            Field("autoDraft").SetValue(panel, draft);
            cameraHost = new GameObject("FullCanvasCamera"); camera = cameraHost.AddComponent<Camera>();
            camera.orthographic = true; camera.orthographicSize = 457.5f; camera.nearClipPlane = .01f; camera.farClipPlane = 10;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(12, 33, 63, 255);
            target = new RenderTexture(412, 915, 24, RenderTextureFormat.ARGB32); target.Create(); camera.targetTexture = target;
            Canvas canvas = host.GetComponentInChildren<Canvas>(true); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = 412f / 360f;

            MatchSnapshot waiting = Snapshot("waiting", 1, draft); Assert.IsTrue(match.Projection.Apply(0, waiting));
            Call("ShowAutoMatchScene", waiting); yield return Capture("01-constructor.png", null, "AutomaticsLive3D");
            yield return Capture("02-program-cards.png", "AutoCard0", "AutoCard0", "AutoCard1");
            // GET-only preview deliberately retains the true disconnected/readonly builder guard; no fake socket/authority.
            Assert.IsFalse(match.Connected);
            MatchSnapshot finished = Snapshot("settled", 3, draft); Assert.IsTrue(match.Projection.Apply(0, finished));
            Call("ShowAutoMatchScene", finished); yield return Capture("03-result.png", "AutomaticsResult", "MatchReceipt", "MatchReplay");
            Click("MatchReceipt"); yield return Idle(); yield return Capture("04-receipt.png", null, "AutoReceiptStatus", "ReceiptReturn");
            Click("ReceiptReturn"); yield return Idle(); Click("MatchReplay"); yield return Idle();
            yield return Capture("05-recorded-replay.png", null, "AutomaticsReplay3D");
            host.GetComponentInChildren<AutomaticsReplayControls>(false).Last();
            yield return Capture("06-replay-controls.png", "ReplayFirst", "ReplayFirst", "ReplayLast", "ReplayPlayPause");
            Assert.AreEqual(0, transport.ForbiddenRequests);
            Assert.That(transport.Paths, Is.EquivalentTo(new[] { "/v1/receipts/" + ReceiptId, "/v1/profile", "/v1/matches/" + MatchId + "/replay" }));
            File.WriteAllText(Path.Combine(Output, "CAPTURE-NOTE.txt"), "Fresh production R1Panel/Workshop full Canvas desktop Unity preview with synthetic demonstration profile/result and fixed sixty-tick draw replay. No real played match, phone, sockets, live HTTP/PG or gameplay acceptance. Builder honestly shows disconnected readonly snapshot; no mutation/connect controls used.\n");
        }
        [UnityTearDown] public IEnumerator Cleanup()
        {
            if (host != null) UnityEngine.Object.Destroy(host);
            if (cameraHost != null) UnityEngine.Object.Destroy(cameraHost);
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
            api?.Dispose(); credentials?.Dispose();
            yield return null;
        }
    }
}
#endif
