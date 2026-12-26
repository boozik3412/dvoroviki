#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace Dvoroviki.R1.Tests
{
    public sealed class C04AutomaticsUiTests
    {
        private GameObject? first, second;
        private static void Click(R1Panel panel, string name)
        { Button button = panel.GetComponentsInChildren<Button>(false).Single(x => x.name == name); Assert.IsTrue(button.IsInteractable(), name); button.onClick.Invoke(); }
        private static IEnumerator Until(Func<bool> test, string label, int seconds = 35)
        { DateTime end = DateTime.UtcNow.AddSeconds(seconds); while (!test()) { Assert.Less(DateTime.UtcNow, end, label); yield return null; } }
        private static IEnumerator Idle(R1Panel panel)
        { yield return null; yield return Until(() => !panel.Busy, "UI operation"); Assert.AreEqual("", panel.LastErrorCode); }
        private static R1Panel Panel(GameObject root, string storage)
        { var panel = root.AddComponent<R1Panel>(); panel.Configure(storage + "/old", storage, () => { }); panel.Open("network", "A", 1); return panel; }
        private static void CaptureStage(R1Panel panel, string path)
        {
            RenderTexture stage = (RenderTexture)panel.GetComponentsInChildren<RawImage>(false).Single(x => x.name == "AutomaticsLive3D").texture;
            RenderTexture? previous = RenderTexture.active; RenderTexture.active = stage;
            var image = new Texture2D(stage.width, stage.height, TextureFormat.RGB24, false);
            try { image.ReadPixels(new Rect(0, 0, stage.width, stage.height), 0, 0); image.Apply(); Assert.Greater(image.GetPixels32().Select(x => (x.r / 16) + ":" + (x.g / 16) + ":" + (x.b / 16)).Distinct().Count(), 25, "Actual colored 3D geometry, not an empty render texture"); File.WriteAllBytes(path, image.EncodeToPNG()); }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(image); }
        }
        [UnityTest] public IEnumerator TwoActualUiClientsBuildRunAndSettleAutomatics()
        {
            string root = "X:/Workspace/BuildTools/builds/dv-r1-android-20261022-c04/builds/DV-R1-ANDROID-C04/auto-play-" + Guid.NewGuid().ToString("N"); Directory.CreateDirectory(root);
            Shader shader = Resources.Load<Shader>("R1Shaders/C04Workshop"); Assert.IsNotNull(shader); Assert.IsTrue(shader.isSupported);
            first = new GameObject("C04ActualPeer1"); second = new GameObject("C04ActualPeer2");
            R1Panel a = Panel(first, root + "/A"), b = Panel(second, root + "/B"); yield return null;
            Click(a, "Connect"); yield return Idle(a); Click(b, "Connect"); yield return Idle(b);
            Click(a, "JoinAutomatics"); yield return Idle(a);
            b.GetComponentsInChildren<InputField>(false).Single(x => x.name == "RoomCode").text = a.RoomCode;
            Click(b, "JoinAutomatics"); yield return Idle(b);
            yield return Until(() => a.Match!.HasFreshSnapshot && b.Match!.HasFreshSnapshot, "two snapshots");
            for (int i = 0; i < 8; i++) yield return null;
            CaptureStage(a, root + "/builder.png");
            Click(b, "AutoEditCard0"); yield return null; Click(b, "AutoCondition-always"); yield return null; Click(b, "AutoAction-move"); yield return null; Click(b, "AutoCardDone"); yield return null;
            Click(a, "Ready"); yield return Idle(a); Click(b, "Ready"); yield return Idle(b);
            yield return Until(() => a.Match!.Projection.Current!.state == "running" && b.Match!.Projection.Current!.state == "running", "server starts both ready programs");
            for (int i = 0; i < 8; i++) yield return null;
            CaptureStage(a, root + "/battle.png");
            Assert.AreEqual(35, GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(x => x.name.StartsWith("Tile_", StringComparison.Ordinal)) / 2);
            yield return Until(() => a.Match!.Projection.IsTerminal && b.Match!.Projection.IsTerminal, "authoritative settlement", 60);
            Assert.IsNotNull(a.Match!.Projection.Current!.result); Assert.IsNotNull(b.Match!.Projection.Current!.result);
            File.WriteAllText(root + "/PASS.txt", "Actual Unity PlayMode 2 UI consumers, TCP HTTP and WebSocket, PostgreSQL, supported resource shader, colored live3D builder+7x5battle, card editor, ready ACKs and authoritative terminal results; phone=false; productionArt=false");
            Debug.Log("C04_AUTOMATICS_UI_PASS evidence=" + root);
        }
        [UnityTearDown] public IEnumerator Cleanup()
        { if (first != null) UnityEngine.Object.Destroy(first); if (second != null) UnityEngine.Object.Destroy(second); yield return null; }
    }
}
