#nullable enable
using System;
using UnityEngine;

namespace Dvoroviki.Headquarters.Client
{
    /// <summary>Selected G3 logical geometry, in top-left-origin points. V2 profile selection stays unchanged.</summary>
    public sealed class HeadquartersG3Layout
    {
        private HeadquartersG3Layout(HeadquartersV2Profile profile, float textScale,
            int width = 0, int height = 0, int safeTop = 0, int safeBottom = 0, bool homeV2 = false,
            float minimumNavigationHeight = 0f, float minimumNeedHeight = 0f, float minimumProfileHeight = 0f,
            float minimumCareHeight = 0f, float minimumPrimaryHeight = 0f, float minimumSecondaryHeight = 0f,
            float measuredHomeHeaderBottom = -1f, Vector2 measuredName02 = default,
            Vector2 measuredLevel02 = default, Vector2 measuredTeam02 = default, Vector2 measuredParents02 = default,
            Vector4 measuredNavigationWidths38 = default)
        {
            navigationWidths38 = measuredNavigationWidths38;
            ProfileKind = profile;
            TextScale = textScale;
            nameMeasured02 = measuredName02; levelMeasured02 = measuredLevel02;
            teamMeasured02 = measuredTeam02; parentsMeasured02 = measuredParents02;
            HeadquartersV2Layout v2 = HeadquartersV2Layout.For(profile);
            Width = width > 0 ? width : v2.Width; Height = height > 0 ? height : v2.Height;
            SafeTop = width > 0 ? safeTop : v2.SafeTop; SafeBottom = width > 0 ? safeBottom : v2.SafeBottom;
            bool large = textScale > 1.25f;
            HomeV2 = homeV2;
            CareLabels = !homeV2 && v2.CareLabels;
            if (homeV2)
            {
                // Preserve all lower Home36 rows; their actual measured heights determine how
                // much decorative logo/gap space is available without shrinking text or hero guards.
                float navigationHeight = Mathf.Max(large ? 88f : 76f, minimumNavigationHeight);
                Navigation = new Rect(8f, Height - SafeBottom - 4f - navigationHeight, Width - 16f, navigationHeight);
                float homeCareHeight = Mathf.Max(large ? 60f : 54f, minimumCareHeight);
                CareLauncher = new Rect(8f, Navigation.y - 4f - homeCareHeight, Width - 16f, homeCareHeight);
                float secondaryHeight = Mathf.Max(large ? 56f : 48f, minimumSecondaryHeight);
                float routeWidth = (Width - 24f) / 2f;
                float secondaryY = CareLauncher.y - HomeCareTitleHeight - 8f - secondaryHeight;
                routes[2] = new Rect(8f, secondaryY, routeWidth, secondaryHeight);
                HomeTasks = new Rect(routes[2].xMax + 8f, secondaryY, routeWidth, secondaryHeight);
                float primaryHeight = Mathf.Max(large ? 78f : 64f, minimumPrimaryHeight);
                float primaryY = secondaryY - 8f - primaryHeight;
                routes[0] = new Rect(8f, primaryY, routeWidth, primaryHeight);
                routes[1] = new Rect(routes[0].xMax + 8f, primaryY, routeWidth, primaryHeight);
                float homeNeedHeight = Mathf.Max(large ? 72f : 60f, minimumNeedHeight);
                LayoutReferenceHeader02();
                float needsTop = Mathf.Max(HeaderBottom02, measuredHomeHeaderBottom) + 6f;
                float cellWidth = (Width - 32f) / 3f;
                for (int i = 0; i < 3; i++)
                    needs[i] = new Rect(10f + i * (cellWidth + 6f), needsTop, cellWidth, homeNeedHeight);
                float heroTop = needs[0].yMax + 8f;
                Hero = new Rect(8f, heroTop, Width - 16f, primaryY - 8f - heroTop);
                CareSheet = new Rect(12f, CareLauncher.y - 202f, Width - 24f, 202f);
                MoreSheet = new Rect(12f, CareLauncher.y - 210f, Width - 24f, 210f);
                return;
            }
            float needHeight = Mathf.Max(large ? 60f : 44f, minimumNeedHeight);
            float routeHeight = large ? (Width < 360 ? 120f : 84f) : 68f;
            float launcherHeight = large ? 72f : 64f;
            float navHeight = Mathf.Max(large ? 80f : 64f, minimumNavigationHeight);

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

        private readonly Vector4 navigationWidths38;
        public const float NavigationLabelInset38 = 6f;
        private readonly Rect[] needs = new Rect[3];
        private readonly Rect[] routes = new Rect[3];
        public HeadquartersV2Profile ProfileKind { get; }
        public float TextScale { get; }
        public bool HomeV2 { get; }
        public bool CareLabels { get; }
        public float HomeCareTitleHeight => TextScale > 1.25f ? 36f : 28f;
        public Rect ProfileOptions { get; private set; }
        public float HeaderReferenceScale02 => Width / 853f;
        public float HeaderTextUnitScale02 => HeaderReferenceScale02 * .25f;
        public float HeaderBottom02 => Mathf.Max(SafeTop + 205f * HeaderReferenceScale02,
            Mathf.Max(Profile.yMax, Mathf.Max(Team.yMax, ProfileOptions.yMax)));
        public Rect HomeLogo => ReferenceRect02(320, 20, 241, 102);
        private readonly Vector2 nameMeasured02, levelMeasured02, teamMeasured02, parentsMeasured02;
        private Rect namePaint02, levelPaint02, teamPaint02, parentsPaint02;
        private Rect nameText02, levelText02, teamText02, parentsText02;
        private Rect pencil02, parentsLock02, teamPeople02;
        private Vector2 teamShift02;

        private Rect ReferenceRect02(float x, float y, float width, float height) =>
            new Rect(x * HeaderReferenceScale02, SafeTop + y * HeaderReferenceScale02,
                width * HeaderReferenceScale02, height * HeaderReferenceScale02);
        private static Rect Union02(Rect a, Rect b) => Rect.MinMaxRect(
            Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
            Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
        private static Rect Hit02(Rect paint) => new Rect(paint.center.x - Mathf.Max(48f, paint.width) * .5f,
            paint.center.y - Mathf.Max(48f, paint.height) * .5f, Mathf.Max(48f, paint.width), Mathf.Max(48f, paint.height));
        private static Rect Shift02(Rect rect, Vector2 offset) => new Rect(rect.position + offset, rect.size);
        private void LayoutReferenceHeader02()
        {
            float unit = HeaderReferenceScale02;
            namePaint02 = ReferenceRect02(112, 110, 195, 44);
            levelPaint02 = ReferenceRect02(143, 151, 117, 30);
            teamPaint02 = ReferenceRect02(311, 131, 303, 63);
            parentsPaint02 = ReferenceRect02(626, 96, 216, 67);
            nameText02 = ReferenceRect02(156, 114, 109, 35);
            levelText02 = ReferenceRect02(154, 153, 94, 28);
            teamText02 = ReferenceRect02(498, 141, 105, 38);
            parentsText02 = ReferenceRect02(702, 112, 121, 38);
            pencil02 = ReferenceRect02(272, 118, 25, 26);
            parentsLock02 = ReferenceRect02(648, 107, 41, 46);
            teamPeople02 = ReferenceRect02(455, 143, 40, 33);
            bool growHeaderText = TextScale > 1.25f || nameMeasured02.x > nameText02.width + .1f ||
                levelMeasured02.x > levelText02.width + .1f || teamMeasured02.x > teamText02.width + .1f ||
                parentsMeasured02.x > parentsText02.width + .1f;
            if (growHeaderText)
            {
                //100% is the original drawing, untouched. Large text grows its own separate
                // faces from actual preferred text, preserving all artwork at the base scale.
                nameText02.size = Vector2.Max(nameText02.size, nameMeasured02);
                namePaint02.width = Mathf.Max(namePaint02.width, nameText02.xMax + 42f * unit - namePaint02.x);
                namePaint02.height = Mathf.Max(namePaint02.height, nameText02.height + 9f * unit);
                nameText02.y = namePaint02.center.y - nameText02.height * .5f;
                pencil02.position = new Vector2(nameText02.xMax + 7f * unit, namePaint02.center.y - pencil02.height * .5f);
                if (namePaint02.Overlaps(HomeLogo))
                {
                    Vector2 shift = new Vector2(0f, HomeLogo.yMax + 4f - namePaint02.y);
                    namePaint02 = Shift02(namePaint02, shift);
                    nameText02 = Shift02(nameText02, shift); pencil02 = Shift02(pencil02, shift);
                }
                levelText02.size = Vector2.Max(levelText02.size, levelMeasured02);
                levelPaint02.y = Mathf.Max(levelPaint02.y, namePaint02.yMax - 3f * unit);
                levelPaint02.width = Mathf.Max(levelPaint02.width, levelText02.width + 23f * unit);
                levelPaint02.height = Mathf.Max(levelPaint02.height, levelText02.height + 4f * unit);
                levelText02.position = new Vector2(levelPaint02.x + 11f * unit, levelPaint02.y + 2f * unit);
                parentsText02.size = Vector2.Max(parentsText02.size, parentsMeasured02);
                float parentsWidth = Mathf.Max(parentsPaint02.width, parentsText02.width + 95f * unit);
                parentsPaint02.x = 842f * unit - parentsWidth; parentsPaint02.width = parentsWidth;
                parentsPaint02.height = Mathf.Max(parentsPaint02.height, Mathf.Max(parentsText02.height, parentsLock02.height) + 12f * unit);
                parentsLock02.position = new Vector2(parentsPaint02.x + 22f * unit, parentsPaint02.center.y - parentsLock02.height * .5f);
                parentsText02.position = new Vector2(parentsLock02.xMax + 13f * unit, parentsPaint02.center.y - parentsText02.height * .5f);
                if (parentsPaint02.Overlaps(HomeLogo))
                {
                    Vector2 shift = new Vector2(0f, HomeLogo.yMax + 4f - parentsPaint02.y);
                    parentsPaint02 = Shift02(parentsPaint02, shift);
                    parentsLock02 = Shift02(parentsLock02, shift); parentsText02 = Shift02(parentsText02, shift);
                }
                teamText02.size = Vector2.Max(teamText02.size, teamMeasured02);
                teamPaint02.width = Mathf.Max(teamPaint02.width, 198f * unit + teamText02.width);
                teamPaint02.height = Mathf.Max(teamPaint02.height, teamText02.height + 12f * unit);
                teamText02.y = teamPaint02.center.y - teamText02.height * .5f;
            }
            Profile = Hit02(Union02(Union02(ReferenceRect02(10, 46, 145, 141), namePaint02), Union02(levelPaint02, pencil02)));
            ProfileOptions = Hit02(Union02(parentsPaint02, parentsLock02));
            Team = Hit02(Union02(teamPaint02, ReferenceRect02(314, 129, 70, 65)));
            teamShift02 = Vector2.zero;
            if (growHeaderText && (Team.Overlaps(Profile) || Team.Overlaps(ProfileOptions)))
            {
                // Preserve the group, portraits and caption together. Prefer a free right-side
                // slot below Parents when it clears identity; otherwise grow below identity.
                Rect placed = new Rect(Profile.xMax + 8f, Mathf.Max(Team.y, ProfileOptions.yMax), Team.width, Team.height);
                if (placed.xMax > Width || placed.Overlaps(Profile))
                {
                    placed = new Rect(Team.x, Profile.yMax, Team.width, Team.height);
                    if (placed.Overlaps(ProfileOptions)) placed.x = ProfileOptions.xMin - 8f - placed.width;
                }
                teamShift02 = placed.position - Team.position;
                Team = placed;
                teamPaint02 = Shift02(teamPaint02, teamShift02);
                teamText02 = Shift02(teamText02, teamShift02);
                teamPeople02 = Shift02(teamPeople02, teamShift02);
            }
        }
        public Rect HeaderPaintRect02(string role)
        {
            Rect paint, owner;
            switch (role)
            {
                case "name": paint = namePaint02; owner = Profile; break;
                case "level": paint = levelPaint02; owner = Profile; break;
                case "team": paint = teamPaint02; owner = Team; break;
                case "parents": paint = parentsPaint02; owner = ProfileOptions; break;
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
            return new Rect(paint.position - owner.position, paint.size);
        }
        public Rect HeaderTextRect02(string role)
        {
            switch (role)
            {
                case "name": return nameText02; case "level": return levelText02;
                case "team": return teamText02; case "parents": return parentsText02;
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
        }
        public Rect HeaderAssetRect02(string role)
        {
            switch (role)
            {
                case "portrait-main": return ReferenceRect02(10, 46, 145, 141);
                case "logo-main-reference": return HomeLogo;
                case "pencil": return pencil02;
                case "parents-lock": return parentsLock02;
                case "team-people": return teamPeople02;
                case "team-portrait-back": return Shift02(ReferenceRect02(398, 138, 50, 49), teamShift02);
                case "team-portrait-middle": return Shift02(ReferenceRect02(363, 135, 52, 52), teamShift02);
                case "team-portrait-front": return Shift02(ReferenceRect02(314, 129, 70, 65), teamShift02);
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
        }
        public bool MatchesHeaderText02(Vector2 name, Vector2 level, Vector2 team, Vector2 parents) =>
            (name - nameMeasured02).sqrMagnitude < .01f && (level - levelMeasured02).sqrMagnitude < .01f &&
            (team - teamMeasured02).sqrMagnitude < .01f && (parents - parentsMeasured02).sqrMagnitude < .01f;
        public HeadquartersG3Layout WithHeaderText02(Vector2 name, Vector2 level, Vector2 team, Vector2 parents) =>
            new HeadquartersG3Layout(ProfileKind, TextScale, Width, Height, SafeTop, SafeBottom, HomeV2,
                Navigation.height, NeedPanel(0).height, 0f, CareLauncher.height, Route(0).height, MoreButton(0).height,
                -1f, name, level, team, parents, navigationWidths38);
        private Rect HomeTasks { get; }
        public int Width { get; }
        public int Height { get; }
        public int SafeTop { get; }
        public int SafeBottom { get; }
        public Rect Profile { get; private set; }
        public Rect Team { get; private set; }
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
            if (HomeV2)
            {
                if (navigationWidths38.x > 0f)
                {
                    float preceding38 = 0f;
                    for (int i = 0; i < index; i++) preceding38 += navigationWidths38[i];
                    return new Rect(Navigation.x + preceding38, Navigation.y, navigationWidths38[index], Navigation.height);
                }
                float[] homeWeights = { .80f, 1.55f, .80f, .85f };
                float preceding = 0f; for (int i = 0; i < index; i++) preceding += homeWeights[i];
                return new Rect(Navigation.x + Navigation.width * preceding / 4f,
                    Navigation.y, Navigation.width * homeWeights[index] / 4f, Navigation.height);
            }
            float[] weights = { 58, 102, 64, 80 };
            float left = 0; for (int i = 0; i < index; i++) left += weights[i];
            return new Rect(Navigation.x + Navigation.width * left / 304,
                Navigation.y, Navigation.width * weights[index] / 304, Navigation.height);
        }
        public Rect CareButton(int index)
        {
            if (index < 0 || index > 3) throw new ArgumentOutOfRangeException(nameof(index));
            if (HomeV2)
            {
                float cell = (CareLauncher.width - 24f) / 4f;
                return new Rect(CareLauncher.x + index * (cell + 8f), CareLauncher.y, cell, CareLauncher.height);
            }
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
            if (HomeV2) return index == 0 ? routes[2] : HomeTasks;
            return new Rect(24f, MoreSheet.y + 54f + index * 70f, Width - 48f, 64f);
        }
        public Rect SheetTitle(bool care) =>
            new Rect(22f, (care ? CareSheet.y : MoreSheet.y) + 6f, Width - 94f,
                care && TextScale > 1.25f && Width <= 360 ? 64f : 42f);
        public Rect SheetClose(bool care) =>
            new Rect(Width - 65f, (care ? CareSheet.y : MoreSheet.y) + 5f, 48f, 48f);
        public Rect HeroCaption => new Rect(Hero.x - 14f, Hero.y, Hero.width + 28f, 40f);
        public Rect Silhouette => HomeV2 ? Hero :
            new Rect(Hero.x, Hero.y + 28f, Hero.width, Mathf.Max(32, Hero.height - 130f));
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
            if (HomeV2 && (ProfileOptions.width < minimum || ProfileOptions.height < minimum ||
                Profile.Overlaps(ProfileOptions) || Profile.Overlaps(Team) || ProfileOptions.Overlaps(Team) ||
                Mathf.Max(Profile.yMax, Mathf.Max(ProfileOptions.yMax, Team.yMax)) > NeedPanel(0).y ||
                MoreButton(1).yMax > CareLauncher.y - HomeCareTitleHeight ||
                Hero.height < 160f || Hero.yMax > Route(0).y || Route(0).yMax > MoreButton(0).y ||
                CareLauncher.yMax > Navigation.y)) return false;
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

        public static HeadquartersG3Layout ForHome(HeadquartersV2Profile profile, float scale,
            int width = 0, int height = 0, int top = 0, int bottom = 0)
        {
            if (scale < 1f || scale > 1.5f || float.IsNaN(scale) || width < 0 ||
                width > 0 && (width < 320 || height <= top + bottom || top < 0 || bottom < 0))
                throw new ArgumentOutOfRangeException(nameof(width));
            return new HeadquartersG3Layout(profile, scale, width, height, top, bottom, true);
        }

        internal HeadquartersG3Layout WithMinimumRowHeights(float navigationHeight, float needHeight, float profileHeight, float careHeight = 0f, float primaryHeight = 0f, float secondaryHeight = 0f)
        {
            foreach (float height in new[] { navigationHeight, needHeight, profileHeight, careHeight, primaryHeight, secondaryHeight })
                if (float.IsNaN(height) || float.IsInfinity(height) || height < 0f)
                    throw new ArgumentOutOfRangeException(nameof(height));
            return new HeadquartersG3Layout(ProfileKind, TextScale, Width, Height, SafeTop, SafeBottom,
                HomeV2, Mathf.Max(Navigation.height, navigationHeight), Mathf.Max(NeedPanel(0).height, needHeight),
                Mathf.Max(Profile.height, profileHeight), Mathf.Max(CareLauncher.height, careHeight), primaryHeight, secondaryHeight,
                -1f, nameMeasured02, levelMeasured02, teamMeasured02, parentsMeasured02, navigationWidths38);
        }

        internal HeadquartersG3Layout WithHomeHeaderContentBottom(float bottom)
        {
            if (!HomeV2 || float.IsNaN(bottom) || float.IsInfinity(bottom) || bottom < SafeTop)
                throw new ArgumentOutOfRangeException(nameof(bottom));
            return new HeadquartersG3Layout(ProfileKind, TextScale, Width, Height, SafeTop, SafeBottom,
                true, Navigation.height, NeedPanel(0).height, Profile.height, CareLauncher.height,
                Route(0).height, MoreButton(0).height, bottom, nameMeasured02, levelMeasured02, teamMeasured02, parentsMeasured02, navigationWidths38);
        }

        internal HeadquartersG3Layout WithNavigationCaptionWidths38(Vector4 captions)
        {
            if (!HomeV2 || TextScale <= 1.25f) return this;
            var widths = new Vector4();
            float total = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (float.IsNaN(captions[i]) || float.IsInfinity(captions[i]) || captions[i] < 0f)
                    throw new ArgumentOutOfRangeException(nameof(captions));
                widths[i] = Mathf.Max(48f, Mathf.Ceil(captions[i]) + 2f * NavigationLabelInset38);
                total += widths[i];
            }
            // A missing/wrong font must fail the existing readable-text guard, never shrink selected text.
            if (total > Navigation.width) return this;
            float spare = (Navigation.width - total) * .25f;
            for (int i = 0; i < 4; i++) widths[i] += spare;
            return new HeadquartersG3Layout(ProfileKind, TextScale, Width, Height, SafeTop, SafeBottom,
                HomeV2, Navigation.height, NeedPanel(0).height, Profile.height, CareLauncher.height,
                Route(0).height, MoreButton(0).height, -1f, nameMeasured02, levelMeasured02, teamMeasured02, parentsMeasured02, widths);
        }

        private static Rect Checked(Rect[] values, int index)
        {
            if (index < 0 || index >= values.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return values[index];
        }
    }
}
