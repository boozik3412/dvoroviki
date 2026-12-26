#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Platform;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed class WalkPermission40Tests
    {
        private static FieldInfo Field(string name) => typeof(R1Panel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private static object? Call(R1Panel panel, string name, params object[] args) =>
            typeof(R1Panel).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, args);
        private static string Feedback(R1Panel panel) => (string)typeof(R1Panel).GetProperty("feedback", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel)!;

        private sealed class Permission : WalkActivityPermission40
        {
            public bool Granted, Rationale = true;
            public int Requests, Settings;
            public readonly List<Action<WalkPermissionResult40>> Replies = new List<Action<WalkPermissionResult40>>();
            protected override bool IsGranted() => Granted;
            protected override bool CanShowRationale() => Rationale;
            protected override void RequestPlatform(Action<WalkPermissionResult40> complete) { Requests++; Replies.Add(complete); }
            protected override bool OpenPlatformSettings() { Settings++; return true; }
            public void Reply(WalkPermissionResult40 outcome) => Replies.Last()(outcome);
        }
        private sealed class Transport : HttpMessageHandler
        {
            public int Requests;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            { Requests++; throw new InvalidOperationException("Permission fixture must never send HTTP."); }
        }
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] bytes) => (byte[])bytes.Clone(); public byte[] Unprotect(byte[] bytes) => (byte[])bytes.Clone(); }
        private sealed class Fixture : IDisposable
        {
            private static readonly Uri Endpoint = new Uri("http://127.0.0.1:18314");
            public readonly GameObject Root = new GameObject("WalkPermission40Synthetic");
            public readonly string Storage = Path.Combine(Application.temporaryCachePath, "walk-permission40", Guid.NewGuid().ToString("N"));
            public readonly R1Panel Panel;
            public readonly Permission Permission = new Permission();
            public readonly Transport Handler = new Transport();
            public readonly R1LocalProfile Local;
            public readonly R1HttpApi Api;
            public Fixture(bool connected = true, float textScale = 1)
            {
                Panel = Root.AddComponent<R1Panel>(); Panel.Configure(Storage, Storage, () => { });
                Local = new R1LocalProfile(Storage, "A", new Protector());
                Local.Bind(new ProfileState { profile_key = "11111111-1111-4111-8111-111111111111", revision = 1,
                    equipped_item_ids = Array.Empty<string>() }, Endpoint);
                Field("local").SetValue(Panel, Local);
                var codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
                Api = new R1HttpApi(Endpoint, true, codec, Handler); Field("api").SetValue(Panel, Api);
                Field("activityPermission40").SetValue(Panel, Permission);
                SetCapability();
                if (connected) Login();
                OpenWalk(textScale);
            }
            public void Login() => Field("credentials").SetValue(Panel, R1Credentials.FromSession(new Session {
                access_token = "walk40-synthetic", token_type = "Bearer", purpose = "profile_login", fixture_only = true,
                profile_key = "11111111-1111-4111-8111-111111111111", age_policy_state = "unknown",
                expires_utc = DateTimeOffset.UtcNow.AddMinutes(5).ToString("o") }, Endpoint));
            private string? capabilityOverride;
            private T CapabilityValue<T>() => (T)Enum.Parse(typeof(T), capabilityOverride ?? (Permission.Granted ? "Ready" : "PermissionRequired"));
            public void SetCapability(string? fixedValue = null)
            {
                // Bind the existing typed Editor seam without a new assembly reference.
                capabilityOverride = fixedValue;
                FieldInfo field = Field("activityCapabilityForTests40");
                Type result = field.FieldType.GetGenericArguments().Single();
                MethodInfo method = typeof(Fixture).GetMethod(nameof(CapabilityValue), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(result);
                field.SetValue(Panel, Delegate.CreateDelegate(field.FieldType, this, method));
            }
            public void OpenWalk(float textScale = 1)
            {
                if (Field("credentials").GetValue(Panel) == null)
                {
                    Panel.Open("menu", "A", textScale);
                    // Directly exercise the existing missing-profile refusal, without inventing a public route.
                    Call(Panel, "ShowMeasuredWalk");
                }
                else
                {
                    Panel.Open("expeditions", "A", textScale);
                    Click("MeasuredWalk"); // Existing real route, not the Home walk-gate placeholder.
                }
                Assert.AreEqual("walk", Panel.CurrentPage, "Permission scenario must reach the measured-walk page.");
                Assert.AreEqual(0, Handler.Requests, "Opening this fixture route must not refresh profile or lease.");
            }
            public Button Button(string id) => Root.GetComponentsInChildren<Button>(false).Single(x => x.name == id);
            public bool Has(string id) => Root.GetComponentsInChildren<Button>(false).Any(x => x.name == id);
            public void Click(string id) { Button b = Button(id); Assert.IsTrue(b.IsInteractable(), id); b.onClick.Invoke(); }
            public void Tick() => Call(Panel, "TickMeasuredWalk");
            public Dictionary<string, byte[]> Snapshot() => Directory.GetFiles(Storage, "*", SearchOption.AllDirectories).ToDictionary(x => x, File.ReadAllBytes);
            public void Same(Dictionary<string, byte[]> before)
            {
                var after = Snapshot(); Assert.That(after.Keys, Is.EquivalentTo(before.Keys));
                foreach (var row in before) Assert.That(after[row.Key], Is.EqualTo(row.Value), row.Key);
                Assert.AreEqual(0, Handler.Requests, "No profile/lease/reward HTTP from permission recovery.");
                Assert.IsNull(Field("signer").GetValue(Panel), "Permission alone must not create device proof or start a lease.");
                var walk = (R1MeasuredWalkSession?)Field("walk").GetValue(Panel);
                if (walk != null) { Assert.AreEqual("idle", walk.State); Assert.IsFalse(walk.HasBaseline); Assert.AreEqual(0, walk.MeasuredSteps); Assert.IsEmpty(walk.LeaseId); }
            }
            public void Dispose() { UnityEngine.Object.DestroyImmediate(Root); Api.Dispose(); }
        }

        [Test] public void HelperSerializesRequestsAndIgnoresDuplicateOldCallbacks()
        {
            var p = new Permission(); Assert.IsTrue(p.Request()); Assert.IsFalse(p.Request()); Assert.AreEqual(1, p.Requests);
            Action<WalkPermissionResult40> old = p.Replies[0]; old(WalkPermissionResult40.Denied);
            Assert.IsTrue(p.Pending, "Pending stays guarded until main-thread consumption.");
            Assert.AreEqual(WalkPermissionResult40.Denied, p.TakeResult()); Assert.IsFalse(p.NeedsSettings);
            Assert.IsTrue(p.Request()); old(WalkPermissionResult40.Granted);
            Assert.AreEqual(WalkPermissionResult40.None, p.TakeResult()); Assert.IsTrue(p.Pending);
            p.Granted = true; p.Reply(WalkPermissionResult40.Granted);
            Assert.AreEqual(WalkPermissionResult40.Granted, p.TakeResult()); Assert.IsFalse(p.Pending); Assert.AreEqual(2, p.Requests);
        }
        [Test] public void DismissedUnknownAndAlreadyGrantedDoNotInventPermissionOrLoop()
        {
            var p = new Permission(); p.Request(); p.Reply(WalkPermissionResult40.Dismissed);
            Assert.AreEqual(WalkPermissionResult40.Dismissed, p.TakeResult()); Assert.IsFalse(p.NeedsSettings); Assert.AreEqual(1, p.Requests);
            p.Request(); p.Reply(WalkPermissionResult40.Granted);
            Assert.AreEqual(WalkPermissionResult40.Unavailable, p.TakeResult()); Assert.AreEqual(2, p.Requests);
            p.Granted = true; p.Request(); Assert.AreEqual(WalkPermissionResult40.Granted, p.TakeResult()); Assert.AreEqual(2, p.Requests);
        }
        [UnityTest] public IEnumerator DenialExplicitRetryAndGrantKeepSavedDataAndNeverAutoStart()
        {
            foreach (float textScale in new[] { 1f, 1.5f })
            {
                using var f = new Fixture(true, textScale); var before = f.Snapshot();
                var oldClick = f.Button("WalkPermission").onClick; oldClick.Invoke(); oldClick.Invoke();
                Assert.AreEqual(1, f.Permission.Requests); Assert.IsFalse(f.Has("WalkPermission")); Assert.IsFalse(f.Has("WalkStart"));
                f.Click("WalkDetails"); f.Tick(); Assert.AreEqual(1, f.Permission.Requests, "Redraw cannot prompt.");
                f.Permission.Reply(WalkPermissionResult40.Denied); f.Tick(); yield return null;
                Assert.IsTrue(f.Has("WalkPermission")); Assert.That(f.Button("WalkPermission").GetComponentInChildren<Text>().text, Does.Contain("Повторить"));
                f.Panel.Close(); f.OpenWalk(textScale); f.Tick(); Assert.AreEqual(1, f.Permission.Requests);
                f.Click("WalkPermission"); Assert.AreEqual(2, f.Permission.Requests);
                f.Permission.Granted = true; f.Permission.Reply(WalkPermissionResult40.Granted); f.Tick(); yield return null;
                Assert.IsTrue(f.Has("WalkStart")); Assert.IsFalse(f.Has("WalkPermission")); f.Same(before);
            }
        }
        [UnityTest] public IEnumerator PermanentDenialHasOwnSettingsAndReturnOnlyRechecks()
        {
            foreach (bool allowInSettings in new[] { false, true })
            {
                using var f = new Fixture(); var before = f.Snapshot(); f.Permission.Rationale = false;
                f.Click("WalkPermission"); f.Permission.Reply(WalkPermissionResult40.Denied); f.Tick();
                Assert.IsFalse(f.Has("WalkPermission")); Assert.IsTrue(f.Has("WalkPermissionSettings40"));
                var open = f.Button("WalkPermissionSettings40").onClick; open.Invoke(); open.Invoke(); Assert.AreEqual(1, f.Permission.Settings);
                Call(f.Panel, "OnApplicationFocus", true); Assert.IsTrue((bool)Field("activitySettingsPending40").GetValue(f.Panel)!);
                Call(f.Panel, "OnApplicationFocus", false); f.Permission.Granted = allowInSettings; Call(f.Panel, "OnApplicationFocus", true);
                Call(f.Panel, "OnApplicationPause", false); f.Tick(); yield return null;
                Assert.AreEqual(1, f.Permission.Requests); Assert.AreEqual(1, f.Permission.Settings);
                Assert.AreEqual(allowInSettings, f.Has("WalkStart")); Assert.AreEqual(!allowInSettings, f.Has("WalkPermissionSettings40")); f.Same(before);
            }
        }
        [UnityTest] public IEnumerator LateCallbacksDoNotPublishIntoOtherPageProfileSessionOrGeneration()
        {
            foreach (string change in new[] { "page", "close", "profile", "session", "generation" })
            {
                using var f = new Fixture(); f.Click("WalkPermission");
                if (change == "page") f.Panel.Open("stories", "A", 1);
                else if (change == "close") f.Panel.Close();
                else if (change == "profile") f.Panel.Open("menu", "B", 1);
                else if (change == "session") f.Login();
                else ((InternalChannelFlow)Field("channelFlow").GetValue(f.Panel)!).BeginConnection("A");
                string feedback = Feedback(f.Panel), page = f.Panel.CurrentPage; var before = f.Snapshot();
                f.Permission.Reply(WalkPermissionResult40.Denied); f.Tick(); yield return null;
                Assert.AreEqual(feedback, Feedback(f.Panel), change); Assert.AreEqual(page, f.Panel.CurrentPage, change);
                Assert.AreEqual(1, f.Permission.Requests); f.Same(before);
            }
        }
        [UnityTest] public IEnumerator SettingsReturnAfterRouteReplacementDoesNotPublishToNewView()
        {
            using var f = new Fixture(); f.Click("WalkPermission"); f.Permission.Reply(WalkPermissionResult40.SettingsRequired); f.Tick();
            f.Click("WalkPermissionSettings40"); Call(f.Panel, "OnApplicationPause", true);
            f.Panel.Open("stories", "A", 1); string feedback = Feedback(f.Panel); var before = f.Snapshot();
            f.Permission.Granted = true; Call(f.Panel, "OnApplicationPause", false); f.Tick(); yield return null;
            Assert.AreEqual("stories", f.Panel.CurrentPage); Assert.AreEqual(feedback, Feedback(f.Panel)); f.Same(before);
        }
        [UnityTest] public IEnumerator MissingConnectedProfileAndUnknownCapabilityRemainBlocked()
        {
            using var f = new Fixture(false); var before = f.Snapshot();
            Assert.IsFalse(f.Has("WalkPermission")); Assert.IsFalse(f.Has("WalkStart")); f.Tick();
            Assert.AreEqual(0, f.Permission.Requests); f.Same(before);
            f.Login(); f.SetCapability("UnsupportedPlatform");
            f.OpenWalk(); f.Tick(); yield return null;
            Assert.IsFalse(f.Has("WalkStart")); Assert.IsFalse(f.Has("WalkPermission")); Assert.AreEqual(0, f.Permission.Requests); f.Same(before);
        }
        [UnityTest] public IEnumerator RetainedStartButtonRechecksRevokedPermissionBeforeProofOrLease()
        {
            using var f = new Fixture(); f.Permission.Granted = true; f.Tick(); yield return null;
            Assert.IsTrue(f.Has("WalkStart")); var start = f.Button("WalkStart").onClick; var before = f.Snapshot();
            f.Permission.Granted = false; start.Invoke(); f.Tick(); yield return null;
            Assert.IsFalse(f.Has("WalkStart")); Assert.AreEqual(0, f.Permission.Requests); f.Same(before);
        }
    }
}
