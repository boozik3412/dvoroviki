#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed class CareWalkPlayflow11Tests
    {
        [UnityTest] public IEnumerator MeterDisplaysOnlyReceivedValueAndKeepsUnknownOrStaleDistinct()
        {
            var root = new GameObject("CareMeterFixture", typeof(RectTransform));
            try
            {
                var meter = root.AddComponent<CareNeedMeter>(); Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                meter.Bind("Need", 37, true, font, 1.5f, Color.cyan);
                var fill = root.transform.Find("NeedTrack/NeedFill").GetComponent<Image>();
                Assert.AreEqual(.37f, fill.rectTransform.anchorMax.x, .0001f); Assert.IsTrue(fill.enabled);
                float freshAlpha = fill.color.a;
                meter.Bind("Need", 37, false, font, 1.5f, Color.cyan);
                Assert.AreEqual(.37f, fill.rectTransform.anchorMax.x, .0001f); Assert.Less(fill.color.a, freshAlpha);
                meter.Bind("Need", null, false, font, 1, Color.cyan); Assert.IsFalse(fill.enabled);
                meter.Bind("Need", 101, true, font, 1, Color.cyan); Assert.IsFalse(fill.enabled);
                meter.Bind("Need", 0, true, font, 1, Color.cyan); Assert.IsTrue(fill.enabled);
                Assert.AreEqual(0, fill.rectTransform.anchorMax.x);
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [UnityTest] public IEnumerator CareWalkGateCannotBeBypassedByGlobalReenableOrInactiveOldButton()
        {
            var root = new GameObject("CareWalkGateFixture", typeof(RectTransform), typeof(Image), typeof(Button));
            try
            {
                Button button = root.GetComponent<Button>(); var gate = root.AddComponent<CareWalkActionGate>();
                bool ready = false; int effects = 0;
                gate.Bind(button, () => ready); button.onClick.AddListener(() => gate.InvokeIfAllowed(() => effects++));
                button.interactable = true; button.onClick.Invoke(); Assert.AreEqual(0, effects);
                gate.Refresh(); Assert.IsFalse(button.interactable);
                ready = true; gate.Refresh(); button.onClick.Invoke(); Assert.AreEqual(1, effects);
                root.SetActive(false); button.interactable = true; button.onClick.Invoke(); Assert.AreEqual(1, effects);
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [UnityTest] public IEnumerator WalkReplyAcceptsCurrentViewButCancelsLateSuccessAfterRouteReplacement()
        {
            using var fixture = new PanelFixture();
            Task<int> current = fixture.AwaitReply(Task.FromResult(7));
            while (!current.IsCompleted) yield return null;
            Assert.IsFalse(current.IsFaulted); Assert.AreEqual(7, current.Result);
            var delayed = new TaskCompletionSource<int>(); Task<int> late = fixture.AwaitReply(delayed.Task);
            fixture.Panel.Open("stories", "A", 1);
            delayed.SetResult(42);
            for (int i = 0; i < 20 && !late.IsCompleted; i++) yield return null;
            Assert.IsTrue(late.IsCanceled); Assert.AreEqual("stories", fixture.Panel.CurrentPage);
            Assert.IsNull(fixture.Panel.ServerProfile);
        }

        [UnityTest] public IEnumerator WalkActionLateErrorAfterCloseDoesNotBecomeReplacementViewFailure()
        {
            using var fixture = new PanelFixture();
            var delayed = new TaskCompletionSource<bool>();
            Func<bool> current = fixture.Context();
            Task task = (Task)typeof(R1Panel).GetMethod("AwaitWalkAction", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(fixture.Panel, new object[] { current, new Func<Task>(() => delayed.Task) })!;
            fixture.Panel.Close(); fixture.Panel.Open("menu", "A", 1);
            delayed.SetException(new IOException("Synthetic late read error"));
            for (int i = 0; i < 20 && !task.IsCompleted; i++) yield return null;
            Assert.IsTrue(task.IsCanceled); Assert.AreEqual("menu", fixture.Panel.CurrentPage);
            Assert.IsNull(fixture.Panel.ServerProfile);
        }

        private sealed class PanelFixture : IDisposable
        {
            private readonly GameObject root = new GameObject("CareWalkLifetimeFixture");
            public readonly R1Panel Panel;
            public PanelFixture()
            {
                string path = Path.Combine(Application.temporaryCachePath, "care-walk-playflow11", Guid.NewGuid().ToString("N"));
                Panel = root.AddComponent<R1Panel>(); Panel.Configure(path, path, () => { });
                var local = new R1LocalProfile(path, "A", new Protector());
                typeof(R1Panel).GetField("local", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Panel, local);
                Panel.Open("menu", "A", 1);
                typeof(R1Panel).GetField("page", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Panel, "walk");
                // No measured-walk session/native collector/API is created; real view context is used.
            }
            public Func<bool> Context() => (Func<bool>)typeof(R1Panel).GetMethod("CaptureWalkOperation", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(Panel, new object?[] { null, true })!;
            public Task<int> AwaitReply(Task<int> operation) => (Task<int>)typeof(R1Panel)
                .GetMethod("AwaitWalkReply", BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(typeof(int))
                .Invoke(Panel, new object[] { Context(), new Func<Task<int>>(() => operation) })!;
            public void Dispose() => UnityEngine.Object.DestroyImmediate(root);
        }
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] bytes) => (byte[])bytes.Clone(); public byte[] Unprotect(byte[] bytes) => (byte[])bytes.Clone(); }
    }
}
