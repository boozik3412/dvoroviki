#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed class R1UiRouteTests
    {
        [UnityTest]
        public IEnumerator R1NativeCataloguesReadingPrivacyAndABReentry()
        {
            string fixture = Path.GetFullPath(Path.Combine(Application.dataPath, "../..", "reports/DV-R1-CLIENT", "ui-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(Path.Combine(fixture, "legacy"));
            string old = Path.Combine(fixture, "legacy/unfinished-duel.json"); File.WriteAllText(old, "preserve-original-match");
            var root = new GameObject("R1UiOwned", typeof(R1Panel));
            var events = new GameObject("R1UiEvents", typeof(EventSystem), typeof(StandaloneInputModule));
            try
            {
                R1Panel panel = root.GetComponent<R1Panel>();
                panel.Configure(Path.Combine(fixture, "legacy"), Path.Combine(fixture, "r1"), () => { });
                panel.Open("stories", "A", 1);
                yield return null;
                Assert.AreEqual(12, panel.Catalogue.Stories.Count);
                Click(panel, "STORY-001-0"); yield return null;
                for (int i = 0; i < panel.Catalogue.Stories[0].Presentations[0].Pages.Count; i++) Click(panel, "StoryNext");
                string correct = panel.Catalogue.Stories[0].Presentations[0].FactualOptions.Single(x => x.Correct).Id;
                Click(panel, "Answer" + correct); Click(panel, "StoryPersonal"); Click(panel, "SkipReflection");
                yield return null;
                Assert.AreEqual("story-result", panel.CurrentPage);
                Assert.IsTrue(new R1LocalProfile(Path.Combine(fixture, "r1"), "A").StoryCompleted("STORY-001"));
                Assert.IsFalse(new R1LocalProfile(Path.Combine(fixture, "r1"), "B").StoryCompleted("STORY-001"));
                panel.Close();
                foreach (float scale in new[] { 1f, 1.5f })
                {
                    panel.Open("menu", "B", scale); yield return null; AssertButtons(panel);
                    panel.Open("puzzles", "B", scale); yield return null; AssertButtons(panel);
                    foreach (string id in new[] { "PUZ-001", "PUZ-013", "PUZ-025" })
                    {
                        Click(panel, id); yield return null; AssertButtons(panel);
                        Click(panel, "PuzzleCatalogue"); yield return null;
                    }
                    panel.Open("nearby", "B", scale); yield return null; AssertButtons(panel);
                }
                panel.Open("puzzles", "B", 1); Click(panel, "PUZ-001"); yield return null;
                Click(panel, "RouteD"); panel.Close(); panel.Open("puzzles", "B", 1); Click(panel, "PUZ-001"); yield return null;
                Assert.That(new R1LocalProfile(Path.Combine(fixture, "r1"), "B").SavedPuzzleAnswer("PUZ-001"), Does.Contain("\"D\""));
                Assert.IsNull(new R1LocalProfile(Path.Combine(fixture, "r1"), "A").SavedPuzzleAnswer("PUZ-001"));
                panel.Close(); panel.Open("stories", "B", 1); Click(panel, "STORY-002-0"); yield return null; Click(panel, "StoryNext");
                panel.Close(); panel.Open("stories", "B", 1); Click(panel, "STORY-002-0"); yield return null;
                Assert.IsTrue(panel.GetComponentsInChildren<Text>(false).Any(text => text.text.StartsWith("Страница 2 /", StringComparison.Ordinal)));
                Assert.AreEqual("preserve-original-match", File.ReadAllText(old));
                panel.Close();
            }
            finally { UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(events); }
            yield return null;
        }
        private static void Click(R1Panel panel, string name)
        {
            Button button = panel.GetComponentsInChildren<Button>(false).Single(x => x.name == name);
            Assert.IsTrue(button.IsInteractable(), name);
            button.onClick.Invoke();
        }
        private static void AssertButtons(R1Panel panel)
        {
            Canvas.ForceUpdateCanvases();
            ScrollRect viewport = panel.GetComponentInChildren<ScrollRect>();
            Assert.AreEqual(viewport.viewport.rect.width, viewport.content.rect.width, 1, "Scrollable body must not extend beyond its viewport");
            foreach (Button button in panel.GetComponentsInChildren<Button>(false))
            {
                Rect rect = ((RectTransform)button.transform).rect;
                Assert.GreaterOrEqual(rect.width, 48, button.name);
                Assert.GreaterOrEqual(rect.height, 48, button.name);
                Text text = button.GetComponentInChildren<Text>();
                Assert.LessOrEqual(text.preferredHeight, text.rectTransform.rect.height + 1, button.name + " clips");
            }
        }
    }
}
