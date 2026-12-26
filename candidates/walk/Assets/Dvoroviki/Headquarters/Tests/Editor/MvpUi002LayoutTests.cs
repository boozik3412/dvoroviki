using Dvoroviki.Headquarters.Client;
using Dvoroviki.StoriesPuzzles.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.Headquarters.Tests.Editor
{
    public sealed class MvpUi002LayoutTests
    {
        [TestCase(320, 740, 1f)] [TestCase(320, 740, 1.5f)]
        [TestCase(360, 780, 1f)] [TestCase(360, 780, 1.5f)]
        [TestCase(412, 915, 1f)] [TestCase(412, 915, 1.5f)]
        public void G3UsesActualSafeAreaAndTouchTargets(int width, int height, float scale)
        {
            var layout = HeadquartersG3Layout.ForViewport(width, height, 32, 24, scale);
            Assert.IsTrue(layout.MeetsTouchTargets());
            Assert.IsTrue(layout.FitsSafeArea(new Rect(0, 32, width, height - 56)));
            Assert.AreEqual(32, layout.Profile.y);
            Assert.Greater(layout.Silhouette.height, 0);
            Assert.LessOrEqual(layout.Navigation.yMax, height - 24);
        }

        [TestCase("URDL", "↑ вверх · → вправо · ↓ вниз · ← влево")]
        [TestCase("1. D → (0, 1)", "1. ↓ вниз → (0, 1)")]
        public void DirectionsAreRussianWithoutChangingDomainCommands(string source, string expected)
        { Assert.AreEqual(expected, StoriesPuzzlesPanel.DirectionCopy(source)); }

        [Test]
        public void PrototypeSurfacesAreRealImportedTextures()
        {
            foreach (string name in new[] { "skin-blue", "skin-gold", "skin-arena", "skin-purple", "skin-nav", "need-food", "care-play" })
                Assert.IsNotNull(Resources.Load<Texture2D>("UiMvpPrototype/" + name), name);
        }
    }
}
