#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed class NearbyPlayflow04Tests
    {
        private static T Field<T>(object target, string name) =>
            (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;
        private static void Call(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(target, args);

        [UnityTest] public IEnumerator PauseCloseAndDeferredOldViewDestroyKeepCluePrivateAndGuestUnchanged()
        {
            using var f = new Fixture(); f.Panel.Open("nearby", "A", 1); f.Button("Nearby2").onClick.Invoke();
            var game = Field<NearbyCodeGame>(f.Panel, "nearby");
            f.Button("RevealPrivateCard").onClick.Invoke();
            Text clue = f.Clue; string original = clue.text;
            var guard = clue.GetComponent<NearbyPrivateCardGuard>(); Button pass = f.Button("HidePrivateCard");
            Call(guard, "OnApplicationPause", true);
            Assert.IsEmpty(clue.text); Assert.IsFalse(game.CardVisible); Assert.AreEqual(0, game.NextGuest);
            pass.onClick.Invoke(); Assert.AreEqual(0, game.NextGuest);
            Call(guard, "OnApplicationPause", false);
            Assert.IsEmpty(clue.text);
            f.Button("RevealPrivateCard").onClick.Invoke(); Assert.AreEqual(original, clue.text);
            Call(guard, "OnApplicationFocus", false); Assert.IsEmpty(clue.text); Assert.AreEqual(0, game.NextGuest);
            Call(guard, "OnApplicationFocus", true); Assert.IsEmpty(clue.text);
            f.Button("RevealPrivateCard").onClick.Invoke();
            f.Panel.Close(); Assert.IsEmpty(clue.text); Assert.IsFalse(game.CardVisible); Assert.AreEqual(0, game.NextGuest);
            f.Panel.Open("nearby", "A", 1); f.Button("NearbyContinue").onClick.Invoke();
            f.Button("RevealPrivateCard").onClick.Invoke();
            f.Button("HidePrivateCard").onClick.Invoke(); Assert.AreEqual(1, game.NextGuest);
            f.Button("RevealPrivateCard").onClick.Invoke();
            yield return null; // Old guest/view Destroy must not conceal this newly revealed view.
            Assert.IsTrue(game.CardVisible); Assert.IsNotEmpty(f.Clue.text); Assert.AreEqual(1, game.NextGuest);
        }

        [UnityTest] public IEnumerator SuccessfulAndFailedMemoryWritesAreAttemptedOnceDespiteRepeatedResultCallbacks()
        {
            foreach (bool fail in new[] { false, true })
            {
                using var f = new Fixture(); f.Panel.Open("nearby", "A", 1); f.Button("Nearby2").onClick.Invoke();
                var game = Field<NearbyCodeGame>(f.Panel, "nearby"); var solution = new SortedDictionary<int, string>();
                while (!game.Ready)
                {
                    f.Button("RevealPrivateCard").onClick.Invoke();
                    foreach (string line in f.Clue.text.Split('\n'))
                    {
                        string[] parts = line.Split(new[] { ':' }, 2);
                        solution.Add(int.Parse(parts[0]), parts[1].Trim());
                    }
                    f.Button("HidePrivateCard").onClick.Invoke();
                }
                foreach (string symbol in solution.Values) f.Button("Symbol" + symbol).onClick.Invoke();
                Button check = f.Button("NearbyCheck"); int before = f.Protection.Writes;
                f.Protection.FailNext = fail;
                check.onClick.Invoke(); check.onClick.Invoke();
                Assert.IsTrue(game.Solved); Assert.AreEqual(before + 1, f.Protection.Writes);
                f.Button("NearbyNew").onClick.Invoke(); f.Button("NearbyContinue").onClick.Invoke();
                Assert.AreEqual(before + 1, f.Protection.Writes);
                Assert.AreEqual(!fail, Field<bool>(f.Panel, "nearbyMemorySaved"));
                if (!fail)
                {
                    var memory = ReadFeature(f.Local, "nearby-last")!;
                    Assert.AreEqual(0, (int)memory["xp"]!); Assert.AreEqual(0, (int)memory["sparks"]!);
                    Assert.AreEqual(0, (int)memory["steps"]!); Assert.IsTrue((bool)memory["completed"]!);
                }
                yield return null;
            }
        }

        private static Newtonsoft.Json.Linq.JObject? ReadFeature(R1LocalProfile local, string name) =>
            (Newtonsoft.Json.Linq.JObject?)typeof(R1LocalProfile)
                .GetMethod("ReadFeatureRecord", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(local, new object[] { name });

        private sealed class Fixture : IDisposable
        {
            private readonly GameObject root = new GameObject("NearbyPlayflow04Fixture");
            public readonly R1Panel Panel;
            public readonly R1LocalProfile Local;
            public readonly Protector Protection = new Protector();
            public Fixture()
            {
                string path = Path.Combine(Application.temporaryCachePath, "nearby-playflow04", Guid.NewGuid().ToString("N"));
                Panel = root.AddComponent<R1Panel>(); Panel.Configure(path, path, () => { });
                Local = new R1LocalProfile(path, "A", Protection);
                Local.Bind(new ProfileState { profile_key = "11111111-1111-4111-8111-111111111111", revision = 1,
                    equipped_item_ids = Array.Empty<string>() }, new Uri("http://127.0.0.1:18314"));
                typeof(R1Panel).GetField("local", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Panel, Local);
            }
            public Text Clue => root.GetComponentsInChildren<Text>(false).Single(x => x.name == "NearbyPrivateClue");
            public Button Button(string name) => root.GetComponentsInChildren<Button>(false).Single(x => x.name == name);
            public void Dispose() => UnityEngine.Object.DestroyImmediate(root);
        }
        private sealed class Protector : IPayloadProtector
        {
            public int Writes;
            public bool FailNext;
            public byte[] Protect(byte[] bytes)
            {
                Writes++;
                if (FailNext) { FailNext = false; throw new IOException("Synthetic memory-write refusal"); }
                return (byte[])bytes.Clone();
            }
            public byte[] Unprotect(byte[] bytes) => (byte[])bytes.Clone();
        }
    }
}
