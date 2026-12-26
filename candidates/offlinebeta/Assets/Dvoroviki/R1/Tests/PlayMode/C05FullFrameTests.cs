#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace Dvoroviki.R1.Tests
{
    public sealed class C05FullFrameTests
    {
        private const string Root = "X:/Workspace/BuildTools/builds/dv-r1-android-20261023-c05";
        private readonly string output = Root + "/builds/DV-R1-ANDROID-C05/full-ui-layout01";
        private GameObject? host, cameraHost;
        private R1Panel panel = null!; private Camera camera = null!; private RenderTexture target = null!;
        private sealed class RecordedGetOnly : HttpMessageHandler
        {
            private readonly string profile; public RecordedGetOnly(string profile) { this.profile = profile; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                if (request.Method != HttpMethod.Get) throw new InvalidOperationException("Offline visual replay cannot mutate or send HTTP.");
                string file = request.RequestUri!.AbsolutePath == "/v1/profile" ? profile : request.RequestUri.AbsolutePath == "/v1/leaderboards" ? "board.json" : throw new InvalidOperationException("Only recorded authorized DTOs are replayed.");
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(File.ReadAllText(Root + "/layout-inputs/" + file), Encoding.UTF8, "application/json") });
            }
        }
        private IEnumerator Open(string role)
        {
            string storage = JObject.Parse(File.ReadAllText(Root + "/layout-inputs/roots.json"))[role]!.Value<string>()!;
            host = new GameObject("C05RealUiCanvasCapture"); panel = host.AddComponent<R1Panel>();
            panel.Configure(output + "/old-empty", storage, () => { }); panel.Open("network", "A", 1);
            var apiField = typeof(R1Panel).GetField("api", BindingFlags.Instance | BindingFlags.NonPublic)!; ((R1HttpApi)apiField.GetValue(panel)).Dispose();
            var codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            var api = new R1HttpApi(new Uri("http://127.0.0.1:18206"), true, codec, new RecordedGetOnly(role + "-profile.json")); apiField.SetValue(panel, api);
            cameraHost = new GameObject("C05FullCanvasCamera"); camera = cameraHost.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 457.5f; camera.nearClipPlane = .01f; camera.farClipPlane = 10; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(12, 33, 63, 255);
            target = new RenderTexture(412, 915, 24, RenderTextureFormat.ARGB32); target.Create(); camera.targetTexture = target;
            Canvas canvas = host.GetComponentInChildren<Canvas>(true); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = 412f / 360f;
            yield return null;
            if (role == "robot")
            {
                var local = (R1LocalProfile)typeof(R1Panel).GetField("local", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel);
                var credentials = (R1Credentials)typeof(R1Panel).GetField("credentials", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel);
                MatchReference reference = JsonConvert.DeserializeObject<MatchReference>(File.ReadAllText(Root + "/layout-inputs/reference.json"))!;
                MatchSnapshot snapshot = JsonConvert.DeserializeObject<MatchSnapshot>(File.ReadAllText(Root + "/layout-inputs/waiting-snapshot.json"))!;
                var match = new R1MatchConnection(api, codec, credentials, reference, local); match.Projection.RebindGeneration(1); Assert.IsTrue(match.Projection.Apply(1, snapshot));
                typeof(R1Panel).GetField("match", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(panel, match); panel.Open("match", "A", 1); yield return null;
            }
        }
        private bool Has(string name) => panel.GetComponentsInChildren<Button>(false).Any(x => x.name == name);
        private Button Button(string name) => panel.GetComponentsInChildren<Button>(false).Single(x => x.name == name);
        private void Click(string name) { Button value = Button(name); Assert.IsTrue(value.IsInteractable(), name); value.onClick.Invoke(); }
        private IEnumerator Idle()
        { yield return null; DateTime end = DateTime.UtcNow.AddSeconds(40); while (panel.Busy) { Assert.Less(DateTime.UtcNow, end); yield return null; } Assert.AreEqual("", panel.LastErrorCode); yield return null; }
        private IEnumerator RevealAndCapture(string buttonName, string file)
        {
            for (int i = 0; i < 5; i++) yield return null;
            ScrollRect scroll = panel.GetComponentInChildren<ScrollRect>(true); Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            typeof(R1Panel).GetMethod("Reveal", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, new object[] { Button(buttonName).transform });
            for (int i = 0; i < 5; i++) yield return null;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, Button(buttonName).transform.position);
            Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, point, camera), "The named action is genuinely inside the viewport, not merely instantiated offscreen.");
            RenderTexture? previous = RenderTexture.active; RenderTexture.active = target; var pixels = new Texture2D(412, 915, TextureFormat.RGB24, false);
            try { pixels.ReadPixels(new Rect(0, 0, 412, 915), 0, 0); pixels.Apply(); Assert.Greater(pixels.GetPixels32().Select(x => x.r + ":" + x.g + ":" + x.b).Distinct().Count(), 64); File.WriteAllBytes(output + "/" + file, pixels.EncodeToPNG()); }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
            Debug.Log("C05_FULL_CANVAS_CAPTURE visibleAction=" + buttonName + " file=" + file);
        }
        private IEnumerator Clear()
        { if (host != null) UnityEngine.Object.Destroy(host); if (cameraHost != null) UnityEngine.Object.Destroy(cameraHost); if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); } yield return null; }
        [UnityTest] public IEnumerator PublishedRowAndReadyFullCanvasFrames()
        {
            Assert.IsFalse(Directory.Exists(output), "Fresh immutable capture output"); Directory.CreateDirectory(output);
            yield return Open("reporter"); panel.Open("social", "A", 1); yield return null;
            Leaderboard board = JsonConvert.DeserializeObject<Leaderboard>(File.ReadAllText(Root + "/layout-inputs/board.json"))!;
            Membership membership = JsonConvert.DeserializeObject<Membership>(File.ReadAllText(Root + "/layout-inputs/membership.json"))!;
            Task show = (Task)typeof(R1Panel).GetMethod("ShowLeaderboard", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, new object[] { membership, board.category, board.season_id });
            while (!show.IsCompleted) yield return null; show.GetAwaiter().GetResult();
            yield return RevealAndCapture("Report-" + board.rows[0].alias, "published-row-visible-full-canvas.png");
            yield return Clear();
            yield return Open("robot");
            yield return RevealAndCapture("Ready", "cards-ready-visible-full-canvas.png");
            File.WriteAllText(output + "/PASS.txt", "Complete production R1 UI Canvas rendered in Unity PlayMode through a 412x915 camera, not the Automatics stage texture and not a composite. Exact recorded authorized C05 HTTP/WS DTO replay: live HTTP/PG=false for this visual test. Named row and Ready verified inside viewport. No phone, production-art or live touch acceptance claim.");
        }
        [UnityTearDown] public IEnumerator Cleanup() { yield return Clear(); }
    }
}
