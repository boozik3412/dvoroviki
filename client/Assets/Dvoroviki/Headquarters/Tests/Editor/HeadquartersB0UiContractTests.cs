using NUnit.Framework;
using Dvoroviki.Headquarters.Client;
using UnityEngine;

namespace Dvoroviki.Headquarters.Tests.Editor
{
    public sealed class HeadquartersB0UiContractTests
    {
        private static readonly HeadquartersV2Profile[] Profiles =
        {
            HeadquartersV2Profile.GalaxyA17, HeadquartersV2Profile.GalaxyA07,
            HeadquartersV2Profile.GalaxyS26Ultra, HeadquartersV2Profile.IPhone15,
            HeadquartersV2Profile.IPhone17, HeadquartersV2Profile.IPhone17ProMax
        };

        [Test]
        public void SixApprovedProfilesKeepOneRowOfFourCareTargets()
        {
            foreach (HeadquartersV2Profile profile in Profiles)
            {
                HeadquartersV2Layout layout = HeadquartersV2Layout.For(profile);
                Assert.IsTrue(layout.MeetsTouchTargets(), profile.ToString());
                Assert.AreEqual(profile, HeadquartersV2Layout.Closest(layout.Width, layout.Height));
                Assert.AreEqual(profile, HeadquartersV2Layout.Closest(layout.Width * 3, layout.Height * 3));
                Assert.IsTrue(layout.FitsSafeArea(layout.SafeTop, layout.SafeBottom));
                for (int index = 0; index < 4; index++)
                {
                    Assert.AreEqual(layout.Care.y, layout.CareButton(index).y);
                    Assert.GreaterOrEqual(layout.CareButton(index).width, 48f);
                    Assert.GreaterOrEqual(layout.CareButton(index).height, 48f);
                }
                Assert.Less(layout.CareButton(0).xMax, layout.CareButton(1).xMin);
                Assert.Less(layout.CareButton(1).xMax, layout.CareButton(2).xMin);
                Assert.Less(layout.CareButton(2).xMax, layout.CareButton(3).xMin);
                Assert.AreEqual(layout.Walk.y, layout.Arena.y);
                Assert.AreEqual(layout.Stories.y, layout.Tasks.y);
                Assert.AreEqual(layout.Profile.y + 58f, layout.NeedPanel(0).y);
                Assert.AreEqual(layout.NeedPanel(0).y, layout.NeedPanel(2).y);
                Assert.Less(layout.NeedPanel(0).xMax, layout.NeedPanel(1).xMin);
                Assert.GreaterOrEqual(layout.ProfileSelector.width / 2f - 3f, 48f);
            }
        }

        [Test]
        public void ProfileGeometryMatchesApprovedV2Measurements()
        {
            AssertGeometry(HeadquartersV2Profile.GalaxyA17, 360, 780, 196, 276, 630, 56, 692, false);
            AssertGeometry(HeadquartersV2Profile.GalaxyA07, 360, 800, 196, 296, 650, 56, 712, false);
            AssertGeometry(HeadquartersV2Profile.GalaxyS26Ultra, 412, 893, 196, 381, 735, 64, 805, true);
            AssertGeometry(HeadquartersV2Profile.IPhone15, 393, 852, 223, 311, 692, 56, 754, false);
            AssertGeometry(HeadquartersV2Profile.IPhone17, 402, 874, 226, 322, 706, 64, 776, true);
            AssertGeometry(HeadquartersV2Profile.IPhone17ProMax, 440, 956, 226, 404, 788, 64, 858, true);
        }

        [Test]
        public void TwoSafeAreaSimulationsPerProfileFailClosed()
        {
            foreach (HeadquartersV2Profile profile in Profiles)
            {
                HeadquartersV2Layout layout = HeadquartersV2Layout.For(profile);
                Assert.IsTrue(layout.FitsSafeArea(layout.SafeTop, layout.SafeBottom), profile + " approved");
                Assert.IsFalse(layout.FitsSafeArea(layout.SafeTop + 20, layout.SafeBottom + 20),
                    profile + " enlarged inset requires UX review");
                Assert.IsFalse(layout.FitsSafeArea(new UnityEngine.Rect(20, layout.SafeTop,
                    layout.Width - 40, layout.Height - layout.SafeTop - layout.SafeBottom)),
                    profile + " side cutout requires UX review");
            }
        }

        [Test]
        public void ErrorAndWarningZonesAreExplicitlyDisjointForAllApprovedProfiles()
        {
            foreach (HeadquartersV2Profile profile in Profiles)
            {
                HeadquartersV2Layout layout = HeadquartersV2Layout.For(profile);
                Assert.IsFalse(HeadquartersB0View.StatusZone(layout).Overlaps(HeadquartersB0View.WarningZone(layout)));
                Assert.Less(HeadquartersB0View.WarningZone(layout).yMax, layout.Hero.yMax - 58f);
            }
        }

        [Test]
        public void SelectedG3KeepsSixProfilesAndBothTextScalesSafeWithoutCopyingTheMockTable()
        {
            foreach (HeadquartersV2Profile profile in Profiles)
            foreach (float scale in new[] { 1f, 1.5f })
            {
                HeadquartersV2Layout v2 = HeadquartersV2Layout.For(profile);
                HeadquartersG3Layout g3 = HeadquartersG3Layout.For(profile, scale);
                Rect safe = new Rect(0f, g3.SafeTop, g3.Width,
                    g3.Height - g3.SafeTop - g3.SafeBottom);
                Assert.AreEqual(v2.Width, g3.Width);
                Assert.AreEqual(v2.Height, g3.Height);
                Assert.IsTrue(g3.MeetsTouchTargets(), profile + " / " + scale);
                Assert.IsTrue(g3.FitsSafeArea(safe), profile + " / " + scale);
                Assert.IsFalse(g3.FitsSafeArea(new Rect(20f, safe.y + 20f,
                    safe.width - 40f, safe.height - 40f)), profile + " extra cutout");
                Assert.AreEqual(g3.SafeTop, g3.Profile.y);
                Assert.AreEqual(6f, g3.NeedPanel(0).y - g3.Profile.yMax);
                Assert.AreEqual(8f, g3.Hero.y - g3.NeedPanel(0).yMax);
                Assert.AreEqual(8f, g3.Route(0).y - g3.Hero.yMax);
                Assert.AreEqual(2f, g3.CareLauncher.y - g3.Route(0).yMax);
                Assert.AreEqual(6f, g3.Navigation.y - g3.CareLauncher.yMax);
                float totalNavWidth = 0f;
                for (int index = 0; index < 4; index++)
                {
                    Rect target = g3.NavigationButton(index);
                    Assert.GreaterOrEqual(target.width, 48f);
                    Assert.AreEqual(g3.Navigation.y, target.y);
                    Assert.AreEqual(g3.Navigation.height, target.height);
                    if (index > 0)
                        Assert.AreEqual(g3.NavigationButton(index - 1).xMax,
                            target.xMin, .001f, profile + " / " + scale + " adjacent nav");
                    totalNavWidth += target.width;
                }
                Assert.AreEqual(g3.Navigation.width, totalNavWidth, .001f);
                if (scale == 1.5f)
                    Assert.Greater(g3.NavigationButton(1).width,
                        g3.NavigationButton(0).width,
                        "The 27-point Adventures label needs the selected wider target.");
                if (profile == HeadquartersV2Profile.GalaxyA17 && scale == 1.5f)
                {
                    Assert.AreEqual(66f, g3.NavigationButton(0).width);
                    Assert.AreEqual(125f, g3.NavigationButton(1).width);
                    Assert.AreEqual(80f, g3.NavigationButton(2).width);
                    Assert.AreEqual(73f, g3.NavigationButton(3).width);
                }
                Assert.IsFalse(g3.FallbackStatus.Overlaps(g3.ReviewWarning));
                Assert.IsFalse(g3.Silhouette.Overlaps(g3.Status));
                Assert.IsFalse(g3.Status.Overlaps(g3.Reaction));
                for (int i = 0; i < 3; i++)
                {
                    Assert.GreaterOrEqual(g3.Route(i).width, 48f);
                    if (i > 0) Assert.AreEqual(6f, g3.Route(i).x - g3.Route(i - 1).xMax, .001f);
                }
                for (int i = 0; i < 4; i++)
                {
                    Assert.IsTrue(g3.CareSheet.Contains(g3.CareButton(i).min));
                    Assert.IsTrue(g3.CareSheet.Contains(g3.CareButton(i).max));
                }
                for (int i = 0; i < 2; i++)
                {
                    Assert.IsTrue(g3.MoreSheet.Contains(g3.MoreButton(i).min));
                    Assert.IsTrue(g3.MoreSheet.Contains(g3.MoreButton(i).max));
                }
                Assert.IsFalse(g3.SheetClose(true).Overlaps(g3.CareButton(0)));
                Assert.IsFalse(g3.SheetClose(false).Overlaps(g3.MoreButton(0)));
            }
        }

        private static void AssertGeometry(HeadquartersV2Profile profile, int width, int height,
            int heroY, int heroHeight, int careY, int careHeight, int navY, bool labels)
        {
            HeadquartersV2Layout layout = HeadquartersV2Layout.For(profile);
            Assert.AreEqual(width, layout.Width); Assert.AreEqual(height, layout.Height);
            Assert.AreEqual(heroY, layout.Hero.y); Assert.AreEqual(heroHeight, layout.Hero.height);
            Assert.AreEqual(careY, layout.Care.y); Assert.AreEqual(careHeight, layout.Care.height);
            Assert.AreEqual(navY, layout.Navigation.y); Assert.AreEqual(labels, layout.CareLabels);
        }
    }
}
