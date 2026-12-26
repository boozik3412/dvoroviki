#nullable enable
using System;
using UnityEngine;

namespace Dvoroviki.Headquarters.Client
{
    public enum HeadquartersV2Profile
    {
        GalaxyA17, GalaxyA07, GalaxyS26Ultra, IPhone15, IPhone17, IPhone17ProMax
    }

    /// <summary>Approved V2 logical rectangles, top-left origin, before screen scaling.</summary>
    public sealed class HeadquartersV2Layout
    {
        private HeadquartersV2Layout(int width, int height, int safeTop, int safeBottom,
            Rect profile, Rect team, Rect hero, Rect walk, Rect stories, Rect care, Rect nav,
            bool careLabels)
        {
            Width = width; Height = height; SafeTop = safeTop; SafeBottom = safeBottom;
            Profile = profile; Team = team; Hero = hero; Walk = walk; Stories = stories;
            Care = care; Navigation = nav; CareLabels = careLabels;
        }

        public int Width { get; }
        public int Height { get; }
        public int SafeTop { get; }
        public int SafeBottom { get; }
        public Rect Profile { get; }
        public Rect ProfileSelector => new Rect(Width - 134f, Profile.y, 126f, 52f);
        public Rect NeedPanel(int index)
        {
            if (index < 0 || index > 2) throw new ArgumentOutOfRangeException(nameof(index));
            float width = (Width - 28f) / 3f;
            return new Rect(8f + index * (width + 6f), Profile.y + 58f, width, 44f);
        }
        public Rect Team { get; }
        public Rect Hero { get; }
        public Rect Walk { get; }
        public Rect Arena => new Rect(Walk.xMax + 6f, Walk.y, Walk.width, Walk.height);
        public Rect Stories { get; }
        public Rect Tasks => new Rect(Stories.xMax + 6f, Stories.y, Stories.width, Stories.height);
        public Rect Care { get; }
        public Rect Navigation { get; }
        public bool CareLabels { get; }

        public Rect CareButton(int index)
        {
            if (index < 0 || index > 3) throw new ArgumentOutOfRangeException(nameof(index));
            float gap = 6f;
            float width = (Care.width - 3f * gap) / 4f;
            return new Rect(Care.x + index * (width + gap), Care.y, width, Care.height);
        }

        public Rect NavigationButton(int index)
        {
            if (index < 0 || index > 3) throw new ArgumentOutOfRangeException(nameof(index));
            float width = Navigation.width / 4f;
            return new Rect(Navigation.x + index * width, Navigation.y, width, Navigation.height);
        }

        public bool MeetsTouchTargets(float minimum = 48f)
        {
            for (int index = 0; index < 4; index++)
                if (CareButton(index).width < minimum || CareButton(index).height < minimum ||
                    NavigationButton(index).width < minimum || NavigationButton(index).height < minimum)
                    return false;
            return Walk.width >= minimum && Walk.height >= minimum &&
                Arena.width >= minimum && Arena.height >= minimum;
        }

        public bool FitsSafeArea(int top, int bottom) =>
            FitsSafeArea(new Rect(0f, top, Width, Height - top - bottom));

        public bool FitsSafeArea(Rect safeArea) =>
            safeArea.xMin <= 8f && safeArea.xMax >= Width - 8f &&
            safeArea.yMin <= Profile.yMin && safeArea.yMax >= Navigation.yMax;

        public static HeadquartersV2Layout For(HeadquartersV2Profile profile)
        {
            switch (profile)
            {
                case HeadquartersV2Profile.GalaxyA17:
                    return Make(360, 780, 32, 24, 36, 196, 276, 480, 554, 630, 56, 692, 60, false);
                case HeadquartersV2Profile.GalaxyA07:
                    return Make(360, 800, 32, 24, 36, 196, 296, 500, 574, 650, 56, 712, 60, false);
                case HeadquartersV2Profile.GalaxyS26Ultra:
                    return Make(412, 893, 32, 24, 36, 196, 381, 585, 659, 735, 64, 805, 60, true);
                case HeadquartersV2Profile.IPhone15:
                    return Make(393, 852, 59, 34, 63, 223, 311, 542, 616, 692, 56, 754, 60, false);
                case HeadquartersV2Profile.IPhone17:
                    return Make(402, 874, 62, 34, 66, 226, 322, 556, 630, 706, 64, 776, 60, true);
                case HeadquartersV2Profile.IPhone17ProMax:
                    return Make(440, 956, 62, 34, 66, 226, 404, 638, 712, 788, 64, 858, 60, true);
                default: throw new ArgumentOutOfRangeException(nameof(profile));
            }
        }

        public static HeadquartersV2Profile Closest(int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            HeadquartersV2Profile best = HeadquartersV2Profile.GalaxyA17;
            float smallest = float.MaxValue;
            foreach (HeadquartersV2Profile candidate in Enum.GetValues(typeof(HeadquartersV2Profile)))
            {
                HeadquartersV2Layout layout = For(candidate);
                float ratioError = Mathf.Abs((float)height / width - (float)layout.Height / layout.Width);
                // Physical pixel density must not choose a different logical layout.
                float score = ratioError;
                if (score < smallest) { smallest = score; best = candidate; }
            }
            return best;
        }

        private static HeadquartersV2Layout Make(int width, int height, int safeTop, int safeBottom,
            int profileY, int heroY, int heroH, int routeY, int storiesY,
            int careY, int careH, int navY, int navH, bool labels)
        {
            float routeW = (width - 22f) / 2f;
            float heroW = width * 0.38f;
            float heroX = (width - heroW) / 2f;
            return new HeadquartersV2Layout(width, height, safeTop, safeBottom,
                new Rect(8f, profileY, width - 148f, 52f),
                new Rect(width - 128f, heroY - 52f, 120f, 48f),
                new Rect(heroX, heroY, heroW, heroH),
                new Rect(8f, routeY, routeW, 68f),
                new Rect(8f, storiesY, routeW, 50f),
                new Rect(8f, careY, width - 16f, careH),
                new Rect(8f, navY, width - 16f, navH), labels);
        }
    }
}
