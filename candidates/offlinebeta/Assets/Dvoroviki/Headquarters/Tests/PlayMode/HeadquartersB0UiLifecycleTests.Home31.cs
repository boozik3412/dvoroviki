#nullable enable
using System.Collections;
using Dvoroviki.Headquarters.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Tests.PlayMode
{
    public sealed partial class HeadquartersB0UiLifecycleTests
    {
        [UnityTest]
        public IEnumerator Home31QuietIdleCareFeedbackAndPendingErrorAtBothScales()
        {
            foreach (float scale in new[] { 1f, 1.5f })
            {
                var fixture = new Fixture();
                var root = new GameObject("Home31OwnedFeedbackFixture");
                var texture = new Texture2D(16, 16);
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.zero);
                try
                {
                    HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                    // Existing test-only background, not a visual/art comparison or hero substitute.
                    view.SetCourtyardV4(sprite);
                    HeadquartersV2Layout layout = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                    view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                        new Rect(0, layout.SafeTop, layout.Width, layout.Height - layout.SafeTop - layout.SafeBottom), scale);
                    view.ConfigureHomeRouteTypefaces(Resources.Load<Font>("UiPolish28Home/Fonts/RubikItalic-900"),
                        Resources.Load<Font>("UiPolish28Home/Fonts/Rubik-800"), Resources.Load<Font>("UiPolish28Home/Fonts/Rubik-700"),
                        Resources.Load<Font>("UiPolish28Home/Fonts/RobotoCondensed-600"), 27, 24, 21);
                    view.ConfigureHomePresentation(); view.ConfigureReducedEffects(true);
                    view.Configure(fixture.Controller); fixture.Controller.CompleteReveal();
                    yield return null;
                    Transform canvas = root.transform.Find("HeadquartersB0Canvas");
                    Text status = canvas.Find("Status").GetComponent<Text>();
                    Text reaction = canvas.Find("Reaction").GetComponent<Text>();
                    GameObject feedback = canvas.Find("HomeFeedbackPanel25").gameObject;
                    Assert.IsTrue(view.LayoutFits);
                    Assert.IsFalse(status.gameObject.activeSelf, "Confirmed idle storage copy belongs to profile details.");
                    Assert.IsFalse(feedback.activeSelf);
                    float idleHeroHeight = canvas.Find("NeutralImpulsePreview").GetComponent<RectTransform>().rect.height;
                    Assert.That(canvas.Find("ProfileHeading").GetComponent<Text>().text, Does.Contain("Сохранено"));
                    Button food = canvas.Find("Care0").GetComponent<Button>();
                    Assert.IsTrue(food.IsInteractable()); food.onClick.Invoke(); yield return null;
                    Assert.AreEqual(1, fixture.Controller.State.Snapshot!.CareEventCount);
                    Assert.IsTrue(reaction.gameObject.activeSelf); Assert.IsTrue(feedback.activeSelf);
                    Assert.IsFalse(status.gameObject.activeSelf);
                    Assert.IsTrue(view.ReducedEffects);
                    // Repeated renders/scale layout must not restart the same confirmed cue.
                    view.ConfigureTextScale(scale); yield return new WaitForSecondsRealtime(6.1f); yield return null;
                    Assert.IsFalse(reaction.gameObject.activeSelf); Assert.IsFalse(feedback.activeSelf);
                    Assert.AreEqual(idleHeroHeight, canvas.Find("NeutralImpulsePreview").GetComponent<RectTransform>().rect.height, .01f);
                    Assert.AreEqual(1, fixture.Controller.State.Snapshot!.CareEventCount);
                    fixture.Controller.SetOffline(true); yield return null;
                    Assert.IsTrue(status.gameObject.activeSelf); Assert.That(status.text, Does.Contain("офлайн"));
                    fixture.Controller.SetOffline(false); yield return null;
                    Assert.IsFalse(status.gameObject.activeSelf);
                    fixture.Store(SyntheticProfileSlot.A).RejectOnce = true;
                    Button play = canvas.Find("Care1").GetComponent<Button>();
                    Assert.IsTrue(play.IsInteractable()); play.onClick.Invoke(); yield return null;
                    Assert.IsTrue(fixture.Controller.State.HasPending);
                    Assert.IsTrue(status.gameObject.activeSelf); Assert.IsTrue(feedback.activeSelf);
                    Assert.IsFalse(reaction.gameObject.activeSelf, "A failed write must never leave success feedback visible.");
                    Assert.That(status.text, Does.Not.Contain("Сохранено"));
                    Assert.AreEqual(1, fixture.Controller.State.Snapshot!.CareEventCount);
                }
                finally
                {
                    UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture);
                }
                yield return null;
            }
        }
    }
}
