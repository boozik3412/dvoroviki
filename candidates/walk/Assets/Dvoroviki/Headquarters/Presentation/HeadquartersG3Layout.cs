#nullable enable
using System;
using UnityEngine;

namespace Dvoroviki.Headquarters.Client
{
    /// <summary>Selected G3 logical geometry, in top-left-origin points. V2 profile selection stays unchanged.</summary>
    public sealed class HeadquartersG3Layout
    {
        private HeadquartersG3Layout(HeadquartersV2Profile profile, float textScale,
            int width = 0, int height = 0, int safeTop = 0, int safeBottom = 0)
        {
            ProfileKind = profile;
            TextScale = textScale;
            HeadquartersV2Layout v2 = HeadquartersV2Layout.For(profile);
            Width = width > 0 ? width : v2.Width; Height = height > 0 ? height : v2.Height;
            SafeTop = width > 0 ? safeTop : v2.SafeTop; SafeBottom = width > 0 ? safeBottom : v2.SafeBottom;
            bool large = textScale > 1.25f;
            float needHeight = large ? 60f : 44f;
            float routeHeight = large ? (Width < 360 ? 120f : 84f) : 68f;
            float launcherHeight = large ? 72f : 64f;
            float navHeight = large ? 80f : 64f;

            Profile = new Rect(8f, SafeTop, Width - 72f, 52f);
            Team = new Rect(Width - 56f, SafeTop + 2f, 48f, 48f);
            float needsY = SafeTop + 58f;
            float needWidth = (Width - 28f) / 3f;
            for (int i = 0; i < 3; i++)
                needs[i] = new Rect(8f + i * (needWidth + 6f), needsY, needWidth, needHeight);

            Navigation = new Rect(8f, Height - SafeBottom - 4f - navHeight, Width - 16f, navHeight);
            CareLauncher = new Rect(8f, Navigation.y - 6f - launcherHeight, Width - 16f, launcherHeight);
            float routeY = CareLauncher.y - 2f - routeHeight;
            float regularRouteWidth = (Width - 28f) / 3f;
            float walkWidth = large ? regularRouteWidth + 21.333333f : regularRouteWidth;
            float arenaWidth = large ? regularRouteWidth + 1.333333f : regularRouteWidth;
            routes[0] = new Rect(8f, routeY, walkWidth, routeHeight);
            routes[1] = new Rect(routes[0].xMax + 6f, routeY, arenaWidth, routeHeight);
            routes[2] = new Rect(routes[1].xMax + 6f, routeY,
                Width - 8f - (routes[1].xMax + 6f), routeHeight);

            float heroY = needsY + needHeight + 8f;
            Hero = new Rect(Width * .16f, heroY, Width * .68f, routeY - heroY - 8f);
            float sheetBottom = CareLauncher.yMax - 2f;
            float careHeight = !large ? 202f : Width <= 360 ? 368f : 342f;
            CareSheet = new Rect(12f, sheetBottom - careHeight, Width - 24f, careHeight);
            MoreSheet = new Rect(12f, sheetBottom - 210f, Width - 24f, 210f);
        }

        private readonly Rect[] needs = new Rect[3];
        private readonly Rect[] routes = new Rect[3];
        public HeadquartersV2Profile ProfileKind { get; }
        public float TextScale { get; }
        public int Width { get; }
        public int Height { get; }
        public int SafeTop { get; }
        public int SafeBottom { get; }
        public Rect Profile { get; }
        public Rect Team { get; }
        public Rect Hero { get; }
        public Rect Navigation { get; }
        public Rect CareLauncher { get; }
        public Rect CareSheet { get; }
        public Rect MoreSheet { get; }
        public Rect NeedPanel(int index) => Checked(needs, index);
        public Rect Route(int index) => Checked(routes, index);
        public Rect NavigationButton(int index)
        {
            if (index < 0 || index > 3) throw new ArgumentOutOfRangeException(nameof(index));
            float[] weights = { 58, 102, 64, 80 };
            float left = 0; for (int i = 0; i < index; i++) left += weights[i];
            return new Rect(Navigation.x + Navigation.width * left / 304,
                Navigation.y, Navigation.width * weights[index] / 304, Navigation.height);
        }
        public Rect CareButton(int index)
        {
            if (index < 0 || index > 3) throw new ArgumentOutOfRangeException(nameof(index));
            bool large = TextScale > 1.25f;
            if (large)
                return new Rect(24f, CareSheet.y + (Width <= 360 ? 80f : 54f) + 70f * index,
                    Width - 48f, 64f);
            float width = (Width - 54f) / 2f;
            return new Rect(24f + (index % 2) * (width + 6f),
                CareSheet.y + 54f + (index / 2) * 70f, width, 64f);
        }
        public Rect MoreButton(int index)
        {
            if (index < 0 || index > 1) throw new ArgumentOutOfRangeException(nameof(index));
            return new Rect(24f, MoreSheet.y + 54f + index * 70f, Width - 48f, 64f);
        }
        public Rect SheetTitle(bool care) =>
            new Rect(22f, (care ? CareSheet.y : MoreSheet.y) + 6f, Width - 94f,
                care && TextScale > 1.25f && Width <= 360 ? 64f : 42f);
        public Rect SheetClose(bool care) =>
            new Rect(Width - 65f, (care ? CareSheet.y : MoreSheet.y) + 5f, 48f, 48f);
        public Rect HeroCaption => new Rect(Hero.x - 14f, Hero.y, Hero.width + 28f, 40f);
        public Rect Silhouette => new Rect(Hero.x, Hero.y + 28f, Hero.width, Mathf.Max(32, Hero.height - 130f));
        public Rect Status => new Rect(8f, Hero.yMax - 98f, Width - 16f, 52f);
        public Rect Reaction => new Rect(8f, Hero.yMax - 42f, Width - 16f, 38f);
        public Rect FallbackStatus => new Rect(8f, Hero.y + 42f, Width - 16f,
            TextScale > 1.25f ? 140f : 104f);
        public Rect ReviewWarning => new Rect(8f, Hero.y +
            (TextScale > 1.25f ? 190f : 154f), Width - 16f, 48f);
        public Rect RevealOrRetry => new Rect(8f, Hero.yMax - 58f, Width - 16f, 48f);

        public bool FitsSafeArea(Rect safeArea) =>
            safeArea.xMin <= 8f && safeArea.xMax >= Width - 8f &&
            safeArea.yMin <= Profile.yMin && safeArea.yMax >= Navigation.yMax;

        public bool MeetsTouchTargets(float minimum = 48f)
        {
            if (Team.width < minimum || Team.height < minimum ||
                Profile.height < minimum || CareLauncher.height < minimum ||
                SheetClose(true).width < minimum || SheetClose(false).height < minimum ||
                Hero.height < 160f) return false;
            for (int i = 0; i < 3; i++)
                if (Route(i).width < minimum || Route(i).height < minimum) return false;
            for (int i = 0; i < 4; i++)
                if (CareButton(i).width < minimum || CareButton(i).height < minimum ||
                    NavigationButton(i).width < minimum || NavigationButton(i).height < minimum) return false;
            for (int i = 0; i < 2; i++)
                if (MoreButton(i).width < minimum || MoreButton(i).height < minimum) return false;
            return true;
        }

        public static HeadquartersG3Layout For(HeadquartersV2Profile profile, float textScale)
        {
            if (textScale < 1f || textScale > 1.5f || float.IsNaN(textScale))
                throw new ArgumentOutOfRangeException(nameof(textScale));
            return new HeadquartersG3Layout(profile, textScale);
        }

        public static HeadquartersG3Layout ForViewport(int width, int height, int top, int bottom, float scale)
        {
            if (width < 320 || height <= top + bottom || top < 0 || bottom < 0 ||
                scale < 1f || scale > 1.5f || float.IsNaN(scale)) throw new ArgumentOutOfRangeException(nameof(width));
            return new HeadquartersG3Layout(HeadquartersV2Profile.GalaxyA17, scale, width, height, top, bottom);
        }

        private static Rect Checked(Rect[] values, int index)
        {
            if (index < 0 || index >= values.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return values[index];
        }
    }
}
