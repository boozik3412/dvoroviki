#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed class R1AndroidUiTests
    {
        [UnityTest]
        public IEnumerator CoopTerminalAt100And150HasVisibleResultAndNoOldActions()
        {
            string fixture = Path.GetFullPath(Path.Combine(Application.dataPath, "../..", "reports/DV-R1-ANDROID", "ui-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(Path.Combine(fixture, "legacy"));
            var root = new GameObject("R1AndroidOwnedTerminal", typeof(R1Panel));
            var events = new GameObject("R1AndroidEvents", typeof(EventSystem), typeof(StandaloneInputModule));
            R1Panel panel = root.GetComponent<R1Panel>();
            var codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            using var api = new R1HttpApi(new Uri("http://127.0.0.1:18190"), true, codec);
            using var login = R1Credentials.FromSession(new Session { access_token = "synthetic-inert-fixture-only", profile_key = Guid.NewGuid().ToString("D"),
                purpose = "profile_login", fixture_only = true, expires_utc = DateTimeOffset.UtcNow.AddMinutes(5).ToString("o"), age_policy_state = "unknown" }, api.Endpoint);
            string matchId = Guid.NewGuid().ToString("D");
            using var connection = new R1MatchConnection(api, codec, login, new MatchReference { match_id = matchId, seat = 0 });
            Assert.IsTrue(connection.Projection.Apply(0, new MatchSnapshot { match_id = matchId, self_seat = 0, mode = "varezhka", state = "settled", revision = 8,
                server_time = DateTimeOffset.UtcNow.ToString("o"), seats = new[] { new Seat { seat = 0, alias = "Искра" }, new Seat { seat = 1, alias = "Лист" } },
                varezhka = new VarezhkaView { round_index = 2, step_index = 6, completed_crossings = 3, observer_seat = 0, executor_seat = 1 },
                private_clue = new PrivateClue { direction = "left" }, result = new MatchResult { outcome = "success", reward_state = "pending_policy" } }));
            try
            {
                panel.Configure(Path.Combine(fixture, "legacy"), Path.Combine(fixture, "r1"), () => { });
                foreach (float scale in new[] { 1f, 1.5f })
                {
                    panel.Open("menu", "A", scale);
                    typeof(R1Panel).GetField("match", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(panel, connection);
                    typeof(R1Panel).GetMethod("ShowMatch", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, null);
                    yield return null; Canvas.ForceUpdateCanvases();
                    string[] names = panel.GetComponentsInChildren<Button>(false).Select(button => button.name).ToArray();
                    Assert.IsFalse(names.Any(name => name.StartsWith("Direction-", StringComparison.Ordinal) || name.StartsWith("Support-", StringComparison.Ordinal) || name == "Ready" || name == "ConfirmNetworkMove"));
                    Text result = panel.GetComponentsInChildren<Text>(false).Single(text => text.name == "TerminalResult");
                    Assert.That(result.text, Does.Contain("Справились вместе")); Assert.IsTrue(result.gameObject.activeInHierarchy);
                    Assert.LessOrEqual(result.preferredHeight, result.rectTransform.rect.height + 1);
                    Assert.AreEqual("TerminalResult", panel.GetComponentInChildren<ScrollRect>().content.GetChild(0).name);
                    string visible = string.Join("\n", panel.GetComponentsInChildren<Text>(false).Select(text => text.text));
                    Assert.That(visible, Does.Not.Contain("7/6")); Assert.That(visible, Does.Not.Contain("Только твоя подсказка"));
                    Assert.Contains("NetworkAgain", names); Assert.Contains("LeaveNetwork", names);
                }
            }
            finally { UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(events); }
            yield return null;
        }
        [Test]
        public void AuthenticatedNetworkMenuKeepsAnExplicitReauthenticationRoute()
        {
            string fixture = Path.GetFullPath(Path.Combine(Application.dataPath, "../..", "reports/DV-R1-ANDROID", "reauth-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(Path.Combine(fixture, "legacy"));
            var root = new GameObject("R1AndroidReauthentication", typeof(R1Panel));
            using var login = R1Credentials.FromSession(new Session { access_token = "synthetic-inert-fixture-only", profile_key = Guid.NewGuid().ToString("D"),
                purpose = "profile_login", fixture_only = true, expires_utc = DateTimeOffset.UtcNow.AddMinutes(1).ToString("o"), age_policy_state = "unknown" }, new Uri("http://127.0.0.1:18190"));
            try
            {
                R1Panel panel = root.GetComponent<R1Panel>();
                panel.Configure(Path.Combine(fixture, "legacy"), Path.Combine(fixture, "r1"), () => { });
                panel.Open("menu", "A", 1);
                typeof(R1Panel).GetField("credentials", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(panel, login);
                foreach (float scale in new[] { 1f, 1.5f })
                {
                    panel.Open("network", "A", scale);
                    Button refresh = panel.GetComponentsInChildren<Button>(false).Single(button => button.name == "RefreshNetworkLogin");
                    Assert.IsTrue(refresh.IsInteractable());
                    Assert.That(refresh.GetComponentInChildren<Text>().text, Does.Contain("Обновить вход"));
                    Assert.IsNotNull(panel.GetComponentsInChildren<Button>(false).Single(button => button.name == "JoinChalk"));
                    Assert.IsFalse(panel.Busy); // No HTTP request or implicit command retry on opening the screen.
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        [Test]
        public void AccountPositiveMutationGuardRequiresANewIsolatedQaIdentity()
        {
            var root = new GameObject("R1AndroidAccountGuard", typeof(R1Panel));
            try
            {
                R1Panel panel = root.GetComponent<R1Panel>();
                MethodInfo gate = typeof(R1Panel).GetMethod("RequireAccountQa", BindingFlags.Instance | BindingFlags.NonPublic)!;
                TargetInvocationException? refused = Assert.Throws<TargetInvocationException>(() => gate.Invoke(panel, null));
                Assert.IsInstanceOf<InvalidOperationException>(refused!.InnerException);
                Assert.IsNull(panel.ServerProfile);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
