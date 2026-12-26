#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Client
{
    /// <summary>Ten Home27 contours and four explicitly opted-in header02 paints. No general UI renderer.</summary>
    public sealed class HeadquartersHomeShape27Graphic : MaskableGraphic
    {
        private readonly struct Profile
        {
            public readonly string Id;
            public readonly float Aspect, Radius, Flare, SafeHeight, SideBegin, SideEnd;
            public Profile(string id, float aspect, float radius, float flare, float safeHeight, float sideBegin = 0f, float sideEnd = 0f)
            { Id = id; Aspect = aspect; Radius = radius; Flare = flare; SafeHeight = safeHeight; SideBegin = sideBegin; SideEnd = sideEnd; }
        }

        // Home36 r5 refinement; same selected r4 cubic law, aspects and borderInset=.8.
        private static readonly Profile[] Profiles = {
            new Profile("primary-walk", 384f / 132f, .25f, .07f, .68f, .20f, .74f),
            new Profile("primary-arena", 386f / 132f, .24f, .055f, .68f, .20f, .72f),
            new Profile("secondary", 355f / 79f, .30f, 0f, .70f),
            new Profile("care", 164f / 112f, .28f, 0f, .80f),
            new Profile("care-group", 749f / 139f, .22f, 0f, .88f),
            new Profile("navigation", 804f / 125f, .40f, 0f, .84f),
            new Profile("profile-name", 146f / 44f, .48f, 0f, .76f),
            new Profile("profile", 198f / 64f, .48f, 0f, .72f),
            new Profile("team", 5f, .48f, 0f, .76f),
            new Profile("need", 233f / 94f, .26f, 0f, .84f)
        };
        private static readonly Dictionary<string, Color[]> Palettes = new Dictionary<string, Color[]> {
            { "gold", Colors(0xfff19b, 0xffe23b, 0xffc51b, 0xe9950c, 0xfff0a0, 0xa95a06) },
            { "blue", Colors(0xa6d4ff, 0x348bff, 0x174de0, 0x0b2895, 0xb6e7ff, 0x041554) },
            { "orange", Colors(0xffd39a, 0xee9a35, 0xc46a19, 0x8d3b0c, 0xffe7b1, 0x4f2208) },
            { "violet", Colors(0xe3b5ff, 0xa366f3, 0x7440d3, 0x411b91, 0xedd0ff, 0x230d4a) },
            { "navy", Colors(0x224a73, 0x12385f, 0x0c284a, 0x071c38, 0x4ea3dc, 0x031124) },
            { "green", Colors(0xa0ffd2, 0x30d58d, 0x0aa96b, 0x056344, 0xbcffe2, 0x023e2b) },
            { "cyan", Colors(0xb0fbff, 0x30d0dd, 0x089bab, 0x075e75, 0xd2ffff, 0x03323f) }
        };
        private static readonly float[] GradientLevels = { 0f, .18f, .74f, 1f };
        // Exact main_screen header02 material data; independent from all Home36 lower families.
        private readonly struct HeaderProfile
        {
            public readonly string Role;
            public readonly float Width, Height, Radius, Stroke, GlowBlur, GlowAlpha;
            public readonly float[] Stops;
            public readonly Color[] Face;
            public readonly Color RimTop, RimBottom, Glow;
            public HeaderProfile(string role, float width, float height, float radius, float[] stops, Color[] face,
                uint rimTop, uint rimBottom, float stroke, float glowBlur, uint glow, float glowAlpha)
            {
                Role = role; Width = width; Height = height; Radius = radius; Stops = stops; Face = face;
                Color[] edge = Colors(rimTop, rimBottom, glow);
                RimTop = edge[0]; RimBottom = edge[1]; Glow = edge[2];
                Stroke = stroke; GlowBlur = glowBlur; GlowAlpha = glowAlpha;
            }
        }
        private static readonly HeaderProfile[] HeaderProfiles = {
            new HeaderProfile("name", 195f, 44f, 22f,
                new[] { 0f, 0.18f, 0.5f, 0.82f, 1f }, Colors(0x092d67, 0x062d6d, 0x082d6c, 0x062a67, 0x0a2d68),
                0x2870ce, 0x0c61dc, 1.5f, 4f, 0x2f8fff, 0.42f),
            new HeaderProfile("level", 117f, 30f, 15f,
                new[] { 0f, 0.5f, 1f }, Colors(0x0c3173, 0x073781, 0x093b8d),
                0x134cad, 0x2a8cfb, 1.5f, 4f, 0x267fff, 0.4f),
            new HeaderProfile("team", 303f, 63f, 31.5f,
                new[] { 0f, 0.5f, 1f }, Colors(0x043e9f, 0x043486, 0x0940a2),
                0x1b68f3, 0x4087fc, 2f, 5f, 0x2393ff, 0.55f),
            new HeaderProfile("parents", 216f, 67f, 33.5f,
                new[] { 0f, 0.18f, 0.5f, 0.9f, 1f }, Colors(0x152c5a, 0x122a52, 0x092553, 0x0a357d, 0x0a357d),
                0x84b9fa, 0x1051ac, 1.5f, 4f, 0x248cff, 0.42f)
        };
        private enum SurfacePass { Face, Sheen, UpperGlaze, LowerDepth, HeaderFace }
        private Profile profile;
        private Color[] palette = Palettes["navy"];
        private bool configured;
        private string? headerReferenceRole;
        private Rect headerPaintRect;
        private HeaderProfile headerProfile;
        private Sprite? finish31Sprite;
        public override Texture mainTexture => finish31Sprite != null ? finish31Sprite.texture : base.mainTexture;
        private float sweep = -1f, previousFaceHeight = -1f;
        private Vector2 previousRoot = new Vector2(-1f, -1f);
        private RectTransform? profileNameText, profileLevelText;
        private Vector2 previousProfileSpan = new Vector2(-1f, -1f);
        private float profileRadiusHeight33;
        private readonly Text?[] profileLabels33 = new Text?[2];
        private readonly List<Vector2> contour = new List<Vector2>(80);
        private readonly List<Vector2> polygon = new List<Vector2>(96);
        private readonly List<Vector2> scratch = new List<Vector2>(96);
        private readonly List<int> ears = new List<int>(96);
        public string FamilyId => configured ? profile.Id : string.Empty;
        public int ContourVertexCount => contour.Count;
        public bool FaceCapacityFits { get; private set; } = true;

        public static bool TryFamily(string name, out string family)
        {
            switch (name)
            {
                case "Route0": family = "primary-walk"; return true;
                case "Route1": family = "primary-arena"; return true;
                case "Route2": case "Route3": family = "secondary"; return true;
                case "Care0": case "Care1": case "Care2": case "Care3": family = "care"; return true;
                case "HomeCarePanel25": family = "care-group"; return true;
                case "HomeNavigationPanel25": family = "navigation"; return true;
                case "ProfileCard": family = "profile-name"; return true;
                case "ProfileOptions": family = "profile"; return true;
                case "TeamButton": family = "team"; return true;
                case "NeedCard0": case "NeedCard1": case "NeedCard2": family = "need"; return true;
                default: family = string.Empty; return false;
            }
        }

        public void Configure(string family, string tone)
        {
            int index = Array.FindIndex(Profiles, value => value.Id == family);
            if (index < 0 || !Palettes.TryGetValue(tone, out Color[] colors))
                throw new ArgumentException("Unknown Home27 family or material role.");
            profile = Profiles[index]; palette = colors; configured = true; finish31Sprite = null; raycastTarget = false;
            headerReferenceRole = null;
            if (family == "profile-name" && transform.parent != null)
            {
                profileNameText = transform.parent.Find("Profile") as RectTransform;
                profileLevelText = transform.parent.Find("SyntheticBoundary") as RectTransform;
                profileLabels33[0] = profileNameText != null ? profileNameText.GetComponent<Text>() : null;
                profileLabels33[1] = profileLevelText != null ? profileLevelText.GetComponent<Text>() : null;
            }
            SetMaterialDirty();
            previousRoot = new Vector2(-1f, -1f); SetVerticesDirty();
        }

        /// <summary>Explicit header02 paint rect in parent top-left coordinates, y down; never changes the hit root.</summary>
        public void ConfigureHeaderReference(string role, Rect paintRect)
        {
            if (headerReferenceRole != null && headerReferenceRole == role && headerPaintRect == paintRect)
            { RefreshGeometry(Mathf.Max(0f, previousFaceHeight)); return; }
            int index = Array.FindIndex(HeaderProfiles, value => value.Role == role);
            if (index < 0) throw new ArgumentException("Unknown header02 reference role.", nameof(role));
            if (!(paintRect.width > 0f) || !(paintRect.height > 0f))
                throw new ArgumentException("Header02 paint rect must have positive dimensions.", nameof(paintRect));
            headerReferenceRole = role; headerPaintRect = paintRect; headerProfile = HeaderProfiles[index];
            configured = true; finish31Sprite = null; raycastTarget = false;
            profile = new Profile("header-" + role, headerProfile.Width / headerProfile.Height, 0f, 0f, 1f);
            sweep = -1f; previousRoot = new Vector2(-1f, -1f);
            SetMaterialDirty(); RefreshGeometry(0f);
        }

        /// <summary>Selected finish31 paint only; retains the original contour, roots and hit geometry.</summary>
        public void ApplyFinish31Chrome(string tone)
        {
            if (headerReferenceRole != null || !configured || profile.Id == "primary-walk" || profile.Id == "primary-arena" || profile.Id == "secondary") return;
            Color top = new Color32(11, 46, 85, 240), bottom = new Color32(6, 26, 55, 240);
            Color rim = new Color32(39, 123, 216, 255);
            if (profile.Id == "profile-name") top = bottom = new Color32(11, 46, 85, 245);
            if (profile.Id == "navigation") { top = new Color32(10, 37, 70, 240); bottom = new Color32(6, 21, 45, 240); }
            if (profile.Id == "care")
            {
                switch (tone)
                {
                    case "green": top = new Color32(24, 201, 120, 255); bottom = new Color32(3, 79, 59, 255); rim = new Color32(120, 255, 212, 255); break;
                    case "blue": top = new Color32(32, 121, 245, 255); bottom = new Color32(7, 45, 130, 255); rim = new Color32(119, 201, 255, 255); break;
                    case "cyan": top = new Color32(10, 195, 209, 255); bottom = new Color32(7, 84, 109, 255); rim = new Color32(155, 246, 255, 255); break;
                    case "violet": top = new Color32(154, 78, 241, 255); bottom = new Color32(56, 17, 123, 255); rim = new Color32(216, 181, 255, 255); break;
                    default: throw new ArgumentException("Unknown finish31 care role.");
                }
            }
            palette = new[] { top, Color.Lerp(top, bottom, .15f), Color.Lerp(top, bottom, .72f), bottom, rim, bottom };
            SetVerticesDirty();
        }

        public void SetFinish31Sprite(Sprite sprite)
        {
            if (sprite == null) throw new ArgumentNullException(nameof(sprite));
            if (!configured || (profile.Id != "care" && profile.Id != "care-group" && profile.Id != "navigation"))
                throw new InvalidOperationException("Finish31 sprites only paint care/navigation contours.");
            finish31Sprite = sprite; SetMaterialDirty(); SetVerticesDirty();
        }

        public void RefreshGeometry(float faceHeight)
        {
            if (!configured || !(transform.parent is RectTransform root)) return;
            Vector2 size = root.rect.size;
            if (headerReferenceRole != null)
            {
                if (size == previousRoot && faceHeight == previousFaceHeight) return;
                previousRoot = size; previousFaceHeight = faceHeight;
                // Reference paint can be smaller than the independently positioned >=48dp Button.
                // Never expand this plate to the hit area or merge the separate level badge.
                FaceCapacityFits = faceHeight <= headerPaintRect.height + 1f;
                rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(.5f, .5f);
                rectTransform.pivot = new Vector2(.5f, .5f);
                rectTransform.sizeDelta = headerPaintRect.size;
                rectTransform.anchoredPosition = new Vector2(headerPaintRect.x + (headerPaintRect.width - size.x) * .5f,
                    -(headerPaintRect.y + (headerPaintRect.height - size.y) * .5f));
                SetVerticesDirty(); return;
            }
            Vector2 profileSpan = Vector2.zero;
            if (profile.Id == "profile-name" && profileNameText != null && profileLevelText != null)
            {
                profileSpan = new Vector2(-profileNameText.anchoredPosition.y,
                    -profileLevelText.anchoredPosition.y + profileLevelText.rect.height);
                foreach (Text? label in profileLabels33)
                {
                    if (label == null || label.pixelsPerUnit <= 0f) continue;
                    var glyphs = label.cachedTextGenerator.verts;
                    if (glyphs.Count < 4) continue;
                    float unit = 1f / label.pixelsPerUnit;
                    Vector2 first = glyphs[0].position * unit;
                    Vector2 rounding = label.PixelAdjustPoint(first) - first;
                    for (int quad = 0; quad + 3 < glyphs.Count; quad += 4)
                    {
                        Vector3 a = glyphs[quad].position, b = glyphs[quad + 1].position, c = glyphs[quad + 2].position;
                        if (Vector3.Cross(b - a, c - a).sqrMagnitude < .00000001f) continue;
                        for (int corner = 0; corner < 4; corner++)
                        {
                            Vector3 local = glyphs[quad + corner].position * unit;
                            local.x += rounding.x; local.y += rounding.y;
                            float down = -root.InverseTransformPoint(label.transform.TransformPoint(local)).y;
                            profileSpan.x = Mathf.Min(profileSpan.x, down);
                            profileSpan.y = Mathf.Max(profileSpan.y, down);
                        }
                    }
                }
            }
            if (size == previousRoot && faceHeight == previousFaceHeight && profileSpan == previousProfileSpan) return;
            previousRoot = size; previousFaceHeight = faceHeight; previousProfileSpan = profileSpan;
            float width = size.x, height = size.y, x = 0f, y = 0f;
            bool contentFit = profile.Id == "secondary" || profile.Flare > 0f;
            if (contentFit)
                height = Mathf.Min(height - 2f, Mathf.Max(width / profile.Aspect, faceHeight / profile.SafeHeight));
            if (profile.Id == "care") { height -= 4f; width = Mathf.Min(width - 4f, height * profile.Aspect); }
            if (profile.Id == "profile" || profile.Id == "team") height = Mathf.Max(44f, Mathf.Min(height, width / profile.Aspect));
            if (profile.Id == "profile-name")
            { width -= size.y * .36f; height = Mathf.Max(44f, Mathf.Min(height, width / profile.Aspect)); x = size.x - width; }
            else x = (size.x - width) * .5f;
            y = (size.y - height) * .5f;
            profileRadiusHeight33 = height;
            if (profile.Id == "profile-name" && profileSpan.y > profileSpan.x)
            {
                // Keep the existing paint behind both glyph rows at every Canvas density.
                // Preserve x/width/radius/rim and native hit geometry; extend only its vertical span.
                float bottom = Mathf.Max(y + height, Mathf.Min(size.y, profileSpan.y + 4f));
                y = Mathf.Min(y, Mathf.Max(0f, profileSpan.x - 4f));
                height = bottom - y;
            }
            // The native background root covers only the care row. Browser care-panel also owns its 26px title.
            // Home33 parent already includes the measured care heading; no duplicate title slab.
            FaceCapacityFits = !contentFit || faceHeight <= height * profile.SafeHeight + 1f;
            rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(.5f, .5f);
            rectTransform.pivot = new Vector2(.5f, .5f);
            rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, width), Mathf.Max(0f, height));
            rectTransform.anchoredPosition = new Vector2(x + (width - size.x) * .5f, -(y + (height - size.y) * .5f));
            SetVerticesDirty();
        }

        public bool ContainsLocalPoint(Vector2 point, float tolerance)
        {
            if (contour.Count < 3) return false;
            Vector2 p = new Vector2(point.x - rectTransform.rect.xMin, rectTransform.rect.yMax - point.y);
            bool inside = false; float margin = Mathf.Max(0f, tolerance);
            for (int i = 0, previous = contour.Count - 1; i < contour.Count; previous = i++)
            {
                Vector2 a = contour[previous], b = contour[i], edge = b - a;
                if (edge.sqrMagnitude > .00000001f)
                {
                    float amount = Mathf.Clamp01(Vector2.Dot(p - a, edge) / edge.sqrMagnitude);
                    if ((p - (a + edge * amount)).sqrMagnitude <= margin * margin) return true;
                }
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        public void SetSweep(float value)
        {
            if (Mathf.Approximately(sweep, value)) return;
            sweep = value; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); contour.Clear();
            float width = rectTransform.rect.width, height = rectTransform.rect.height;
            if (!configured || width <= 4f || height <= 4f) return;
            if (headerReferenceRole != null) { PaintHeaderReference(mesh, width, height); return; }
            BuildContour(width, height);
            // Legacy sprite31 remains available to old consumers. Home36 uses Configure only,
            // so its face, soft bevel and sheen share one untextured contour mesh.
            if (finish31Sprite != null) { PaintFinish31Sprite(mesh, width, height); return; }
            Stroke(mesh, 4f, palette[4] * new Color(1f, 1f, 1f, .10f), 1.2f);
            for (int band = 0; band < 3; band++)
            {
                polygon.Clear(); polygon.AddRange(contour);
                Clip(new Vector2(0, 1), height * GradientLevels[band], true);
                Clip(new Vector2(0, 1), height * GradientLevels[band + 1], false);
                Fill(mesh, height, SurfacePass.Face);
            }
            polygon.Clear(); polygon.AddRange(contour);
            Clip(Vector2.up, height * .18f, false);
            Fill(mesh, height, SurfacePass.UpperGlaze);
            polygon.Clear(); polygon.AddRange(contour);
            Clip(Vector2.up, height - Mathf.Min(4f, height * .05f), true);
            Fill(mesh, height, SurfacePass.LowerDepth);
            Stroke(mesh, 1f, palette[4] * new Color(1f, 1f, 1f, .72f), 0f);
            Stroke(mesh, .55f, palette[4] * new Color(1f, 1f, 1f, .26f), 1.4f, true);
            if (sweep >= 0f && sweep <= 1f)
            {
                float skew = Mathf.Tan(20f * Mathf.Deg2Rad);
                float center = Mathf.Lerp(-width * .2f, width * 1.2f, sweep);
                float halfWidth = width * .05f;
                for (int half = 0; half < 2; half++)
                {
                    polygon.Clear(); polygon.AddRange(contour);
                    Vector2 normal = new Vector2(1f, -skew);
                    float middle = center - skew * height * .5f;
                    Clip(normal, middle + (half == 0 ? -halfWidth : 0f), true);
                    Clip(normal, middle + (half == 0 ? 0f : halfWidth), false);
                    Fill(mesh, height, SurfacePass.Sheen);
                }
            }
        }

        private void PaintHeaderReference(VertexHelper mesh, float width, float height)
        {
            float unit = height / headerProfile.Height;
            float radius = Mathf.Min(width * .5f, headerProfile.Radius * unit);
            Point(radius, 0f); Point(width - radius, 0f);
            Arc(new Vector2(width - radius, radius), radius, -90f);
            Point(width, height - radius); Arc(new Vector2(width - radius, height - radius), radius, 0f);
            Point(radius, height); Arc(new Vector2(radius, height - radius), radius, 90f);
            Point(0f, radius); Arc(new Vector2(radius, radius), radius, 180f);
            if (contour.Count > 1 && (contour[0] - contour[contour.Count - 1]).sqrMagnitude < .000001f)
                contour.RemoveAt(contour.Count - 1);
            float stroke = headerProfile.Stroke * unit;
            // Eight continuous feather strips approximate the reference blur without a new shader.
            float blur = headerProfile.GlowBlur * unit;
            for (int ring = 7; ring >= 0; ring--)
            {
                float inner = blur * ring * .25f, outer = blur * (ring + 1) * .25f;
                HeaderReferenceStroke(mesh, -stroke * .5f - outer, -stroke * .5f - inner,
                    HeaderGlowAlpha(outer, blur), HeaderGlowAlpha(inner, blur), true);
            }
            for (int band = 0; band + 1 < headerProfile.Stops.Length; band++)
            {
                polygon.Clear(); polygon.AddRange(contour);
                Clip(Vector2.up, height * headerProfile.Stops[band], true);
                Clip(Vector2.up, height * headerProfile.Stops[band + 1], false);
                Fill(mesh, height, SurfacePass.HeaderFace);
            }
            HeaderReferenceStroke(mesh, -stroke * .5f, stroke * .5f, 1f, 1f, false);
        }

        private Color HeaderGradient(float y)
        {
            for (int i = 1; i < headerProfile.Stops.Length; i++)
                if (y <= headerProfile.Stops[i])
                    return Color.Lerp(headerProfile.Face[i - 1], headerProfile.Face[i],
                        Mathf.InverseLerp(headerProfile.Stops[i - 1], headerProfile.Stops[i], y));
            return headerProfile.Face[headerProfile.Face.Length - 1];
        }

        private void HeaderReferenceStroke(VertexHelper mesh, float outer, float inner,
            float outerAlpha, float innerAlpha, bool glow)
        {
            for (int i = 0; i < contour.Count; i++)
            {
                int next = (i + 1) % contour.Count;
                Color a = glow ? headerProfile.Glow : Color.Lerp(headerProfile.RimTop, headerProfile.RimBottom,
                    contour[i].y / rectTransform.rect.height);
                Color b = glow ? headerProfile.Glow : Color.Lerp(headerProfile.RimTop, headerProfile.RimBottom,
                    contour[next].y / rectTransform.rect.height);
                int first = mesh.currentVertCount;
                mesh.AddVert(Local(InsetPoint(i, outer)), a * color * new Color(1f, 1f, 1f, outerAlpha), Vector2.zero);
                mesh.AddVert(Local(InsetPoint(next, outer)), b * color * new Color(1f, 1f, 1f, outerAlpha), Vector2.zero);
                mesh.AddVert(Local(InsetPoint(next, inner)), b * color * new Color(1f, 1f, 1f, innerAlpha), Vector2.zero);
                mesh.AddVert(Local(InsetPoint(i, inner)), a * color * new Color(1f, 1f, 1f, innerAlpha), Vector2.zero);
                mesh.AddTriangle(first, first + 2, first + 1); mesh.AddTriangle(first, first + 3, first + 2);
            }
        }

        private float HeaderGlowAlpha(float distance, float blur)
        {
            // CSS box-shadow blur radius is twice sigma. Bounded erfc approximation, no shader/texture.
            float x = distance / (blur * .5f * Mathf.Sqrt(2f));
            float t = 1f / (1f + .3275911f * x);
            float erfc = (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t -
                .284496736f) * t + .254829592f) * t * Mathf.Exp(-x * x);
            return headerProfile.GlowAlpha * .5f * erfc;
        }

        private void PaintFinish31Sprite(VertexHelper mesh, float width, float height)
        {
            Sprite sprite = finish31Sprite!;
            Rect source = sprite.rect; Vector4 border = sprite.border;
            float unit = sprite.pixelsPerUnit / 100f; // Existing Home CanvasScaler referencePixelsPerUnit=100.
            float left = border.x / unit, right = border.z / unit, top = border.w / unit, bottom = border.y / unit;
            float sx = left + right > width ? width / (left + right) : 1f;
            float sy = top + bottom > height ? height / (top + bottom) : 1f;
            float[] xs = { 0f, left * sx, width - right * sx, width };
            float[] ys = { 0f, top * sy, height - bottom * sy, height };
            float[] us = { source.xMin, source.xMin + border.x, source.xMax - border.z, source.xMax };
            float[] vs = { source.yMax, source.yMax - border.w, source.yMin + border.y, source.yMin };
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
            {
                float w = xs[x + 1] - xs[x], h = ys[y + 1] - ys[y];
                if (w <= 0f || h <= 0f) continue;
                polygon.Clear(); polygon.AddRange(contour);
                Clip(Vector2.right, xs[x], true); Clip(Vector2.right, xs[x + 1], false);
                Clip(Vector2.up, ys[y], true); Clip(Vector2.up, ys[y + 1], false);
                Fill(mesh, height, SurfacePass.Face, new Rect(xs[x], ys[y], w, h),
                    new Rect(us[x] / sprite.texture.width, vs[y] / sprite.texture.height,
                        (us[x + 1] - us[x]) / sprite.texture.width, (vs[y] - vs[y + 1]) / sprite.texture.height));
            }
        }

        private void BuildContour(float width, float height)
        {
            const float b = .8f;
            float radiusHeight = profile.Id == "profile-name" ? profileRadiusHeight33 : height;
            float radius = Mathf.Min(width * .5f - b, (radiusHeight - 2f * b) * profile.Radius);
            float inset = profile.Flare * (height - 2f * b);
            if (profile.Flare > 0f)
            {
                float y1 = b + (height - 2f * b) * profile.SideBegin, y2 = b + (height - 2f * b) * profile.SideEnd;
                Point(b + inset + radius, b); Point(width - b - inset - radius, b);
                Cubic(new Vector2(width - b - inset - radius * .32f, b),
                    new Vector2(width - b - inset - radius * .12f, b + radius * .28f), new Vector2(width - b - inset, y1));
                Point(width - b, y2);
                Cubic(new Vector2(width - b + radius * .04f, height - b - radius * .28f),
                    new Vector2(width - b - radius * .32f, height - b), new Vector2(width - b - radius, height - b));
                Point(b + radius, height - b);
                Cubic(new Vector2(b + radius * .32f, height - b), new Vector2(b - radius * .04f, height - b - radius * .28f), new Vector2(b, y2));
                Point(b + inset, y1);
                Cubic(new Vector2(b + inset + radius * .12f, b + radius * .28f),
                    new Vector2(b + inset + radius * .32f, b), new Vector2(b + inset + radius, b));
            }
            else
            {
                Point(b + radius, b); Point(width - b - radius, b);
                Arc(new Vector2(width - b - radius, b + radius), radius, -90f);
                Point(width - b, height - b - radius); Arc(new Vector2(width - b - radius, height - b - radius), radius, 0f);
                Point(b + radius, height - b); Arc(new Vector2(b + radius, height - b - radius), radius, 90f);
                Point(b, b + radius); Arc(new Vector2(b + radius, b + radius), radius, 180f);
            }
            if (contour.Count > 1 && (contour[0] - contour[contour.Count - 1]).sqrMagnitude < .000001f)
                contour.RemoveAt(contour.Count - 1);
        }

        private void Point(float x, float y)
        {
            Vector2 point = new Vector2(x, y);
            if (contour.Count == 0 || (point - contour[contour.Count - 1]).sqrMagnitude > .000001f) contour.Add(point);
        }
        private void Cubic(Vector2 first, Vector2 second, Vector2 end)
        {
            Vector2 start = contour[contour.Count - 1];
            for (int i = 1; i <= 16; i++)
            {
                float t = i / 16f, u = 1f - t;
                Vector2 p = u * u * u * start + 3f * u * u * t * first + 3f * u * t * t * second + t * t * t * end;
                Point(p.x, p.y);
            }
        }
        private void Arc(Vector2 center, float radius, float startDegrees)
        {
            for (int i = 1; i <= 16; i++)
            {
                float angle = (startDegrees + 90f * i / 16f) * Mathf.Deg2Rad;
                Point(center.x + Mathf.Cos(angle) * radius, center.y + Mathf.Sin(angle) * radius);
            }
        }

        private void Clip(Vector2 normal, float edge, bool keepGreater)
        {
            scratch.Clear(); if (polygon.Count == 0) return;
            Vector2 previous = polygon[polygon.Count - 1]; float priorDistance = Vector2.Dot(previous, normal) - edge;
            bool priorInside = keepGreater ? priorDistance >= 0f : priorDistance <= 0f;
            foreach (Vector2 current in polygon)
            {
                float distance = Vector2.Dot(current, normal) - edge;
                bool inside = keepGreater ? distance >= 0f : distance <= 0f;
                if (inside != priorInside) scratch.Add(Vector2.Lerp(previous, current, priorDistance / (priorDistance - distance)));
                if (inside) scratch.Add(current);
                previous = current; priorDistance = distance; priorInside = inside;
            }
            polygon.Clear();
            foreach (Vector2 point in scratch)
                if (polygon.Count == 0 || (point - polygon[polygon.Count - 1]).sqrMagnitude > .000001f) polygon.Add(point);
            if (polygon.Count > 1 && (polygon[0] - polygon[polygon.Count - 1]).sqrMagnitude < .000001f) polygon.RemoveAt(polygon.Count - 1);
        }

        private void Fill(VertexHelper mesh, float height, SurfacePass pass, Rect? paintCell = null, Rect? uvCell = null)
        {
            if (polygon.Count < 3) return;
            int first = mesh.currentVertCount; ears.Clear();
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 point = polygon[i]; Color tint = paintCell.HasValue ? Color.white : Gradient(point.y / height);
                if (pass == SurfacePass.HeaderFace) tint = HeaderGradient(point.y / height);
                if (pass == SurfacePass.Sheen)
                {
                    float width = rectTransform.rect.width, center = Mathf.Lerp(-width * .2f, width * 1.2f, sweep);
                    float centerAtY = center + Mathf.Tan(20f * Mathf.Deg2Rad) * (point.y - height * .5f);
                    tint = new Color(1f, .96f, .8f, .09f * Mathf.Sin(sweep * Mathf.PI) *
                        Mathf.Clamp01(1f - Mathf.Abs(point.x - centerAtY) / (width * .05f)));
                }
                if (pass == SurfacePass.UpperGlaze)
                    tint = new Color(1f, 1f, 1f, .18f * Mathf.Clamp01(1f - point.y / (height * .18f)));
                if (pass == SurfacePass.LowerDepth)
                {
                    tint = palette[5];
                    tint.a *= .55f * Mathf.Clamp01(1f - (height - point.y) / Mathf.Min(4f, height * .05f));
                }
                Vector2 uv = Vector2.zero;
                if (paintCell.HasValue && uvCell.HasValue)
                {
                    Rect cell = paintCell.Value, sourceUv = uvCell.Value;
                    uv = new Vector2(sourceUv.x + sourceUv.width * (point.x - cell.x) / cell.width,
                        sourceUv.y - sourceUv.height * (point.y - cell.y) / cell.height);
                }
                mesh.AddVert(Local(point), tint * color, uv); ears.Add(i);
            }
            // Preserve the sampled cubic/arc contour; never replace the reference with a convex hull.
            int remaining = polygon.Count * polygon.Count;
            while (ears.Count > 2 && remaining-- > 0)
            {
                bool found = false;
                for (int i = 0; i < ears.Count; i++)
                {
                    int a = ears[(i + ears.Count - 1) % ears.Count], b = ears[i], c = ears[(i + 1) % ears.Count];
                    if (Cross(polygon[b] - polygon[a], polygon[c] - polygon[b]) <= .000001f) continue;
                    bool contains = false;
                    foreach (int other in ears)
                        if (other != a && other != b && other != c && InTriangle(polygon[other], polygon[a], polygon[b], polygon[c]))
                        { contains = true; break; }
                    if (contains) continue;
                    mesh.AddTriangle(first + a, first + c, first + b); ears.RemoveAt(i); found = true; break;
                }
                if (!found) break;
            }
        }

        private void Stroke(VertexHelper mesh, float thickness, Color tint, float inward, bool upperLight = false)
        {
            for (int i = 0; i < contour.Count; i++)
            {
                int next = (i + 1) % contour.Count;
                Vector2 a = contour[i], b = contour[next];
                Color firstTint = tint, nextTint = tint;
                if (upperLight)
                {
                    firstTint.a *= Mathf.Lerp(1f, .15f, a.y / rectTransform.rect.height);
                    nextTint.a *= Mathf.Lerp(1f, .15f, b.y / rectTransform.rect.height);
                }
                int first = mesh.currentVertCount;
                mesh.AddVert(Local(InsetPoint(i, inward - thickness * .5f)), firstTint * color, Vector2.zero);
                mesh.AddVert(Local(InsetPoint(next, inward - thickness * .5f)), nextTint * color, Vector2.zero);
                mesh.AddVert(Local(InsetPoint(next, inward + thickness * .5f)), nextTint * color, Vector2.zero);
                mesh.AddVert(Local(InsetPoint(i, inward + thickness * .5f)), firstTint * color, Vector2.zero);
                mesh.AddTriangle(first, first + 2, first + 1); mesh.AddTriangle(first, first + 3, first + 2);
            }
        }
        private Vector2 InsetPoint(int index, float amount)
        {
            Vector2 point = contour[index];
            Vector2 incoming = (point - contour[(index + contour.Count - 1) % contour.Count]).normalized;
            Vector2 outgoing = (contour[(index + 1) % contour.Count] - point).normalized;
            Vector2 normal = new Vector2(-outgoing.y, outgoing.x);
            Vector2 join = (new Vector2(-incoming.y, incoming.x) + normal).normalized;
            return point + join * (amount / Mathf.Max(.5f, Vector2.Dot(join, normal)));
        }
        private Vector2 Local(Vector2 point) => new Vector2(rectTransform.rect.xMin + point.x, rectTransform.rect.yMax - point.y);
        private Color Gradient(float y)
        {
            if (y <= .18f) return Color.Lerp(palette[0], palette[1], y / .18f);
            if (y <= .74f) return Color.Lerp(palette[1], palette[2], (y - .18f) / .56f);
            return Color.Lerp(palette[2], palette[3], (y - .74f) / .26f);
        }
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
            Cross(b - a, p - a) >= -.000001f && Cross(c - b, p - b) >= -.000001f && Cross(a - c, p - c) >= -.000001f;
        private static Color[] Colors(params uint[] values)
        {
            var result = new Color[values.Length];
            for (int i = 0; i < values.Length; i++) result[i] = new Color32((byte)(values[i] >> 16), (byte)(values[i] >> 8), (byte)values[i], 255);
            return result;
        }
    }

    /// <summary>Bounded Home27 tracking for existing plain-text need/navigation words; glyphs are not scaled.</summary>
    [DisallowMultipleComponent]
    public sealed class HomeShape27TextTracking : BaseMeshEffect
    {
        private Text? label;
        private float tracking, availableWidth;
        private bool homeLarge;
        private readonly List<UIVertex> vertices = new List<UIVertex>(192);
        private readonly List<int> characterMap = new List<int>(32);
        private readonly List<int> inkCharacters = new List<int>(32);
        public bool Fits => !homeLarge || label == null || PreferredWidth(label) <= availableWidth + 1f;

        public static void Prepare(Text text, float width, bool largeHome, float boundedTracking = -.055f)
        {
            HomeShape27TextTracking effect = text.GetComponent<HomeShape27TextTracking>();
            if (effect == null && !largeHome) return;
            if (effect == null) effect = text.gameObject.AddComponent<HomeShape27TextTracking>();
            effect.label = text; effect.availableWidth = width; effect.homeLarge = largeHome;
            float next = largeHome && text.preferredWidth > width ? boundedTracking : 0f;
            text.horizontalOverflow = largeHome ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap;
            if (effect.tracking == next) return;
            effect.tracking = next; text.SetVerticesDirty();
        }

        public static void PrepareLettering(Text text, float em)
        {
            HomeShape27TextTracking effect = text.GetComponent<HomeShape27TextTracking>();
            if (effect == null) effect = text.gameObject.AddComponent<HomeShape27TextTracking>();
            effect.label = text; effect.homeLarge = false;
            if (effect.tracking == em) return;
            effect.tracking = em; text.SetVerticesDirty();
        }

        public static float PreferredWidth(Text text)
        {
            HomeShape27TextTracking effect = text.GetComponent<HomeShape27TextTracking>();
            return text.preferredWidth + (effect == null ? 0f : effect.tracking * text.fontSize * Mathf.Max(0, text.text.Length - 1));
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || label == null || tracking == 0f || string.IsNullOrEmpty(label.text)) return;
            int count = label.text.Length;
            vertices.Clear(); mesh.GetUIVertexStream(vertices);
            var source = label.cachedTextGenerator.verts;
            int quads = source.Count / 4;
            if (quads == 0) return;
            inkCharacters.Clear(); characterMap.Clear();
            for (int i = 0; i < count; i++) if (!char.IsWhiteSpace(label.text[i])) inkCharacters.Add(i);
            int ink = 0;
            for (int i = 0; i < quads; i++)
            {
                Vector3 a = source[i * 4].position, b = source[i * 4 + 1].position, c = source[i * 4 + 2].position;
                bool visible = Vector3.Cross(b - a, c - a).sqrMagnitude > .00000001f;
                characterMap.Add(visible && ink < inkCharacters.Count ? inkCharacters[ink++] : -1);
            }
            if (ink != inkCharacters.Count)
            {
                if (quads != count && quads != count + 1) return;
                characterMap.Clear(); for (int i = 0; i < quads; i++) characterMap.Add(i < count ? i : -1);
            }
            // Source glyph quads, including blank-space/trailing quads, repeat in each Shadow copy.
            // Translate whole ink glyphs; do not rescale contours or mistake a space for a visible letter.
            for (int i = 0; i < vertices.Count; i++)
            {
                int glyph = characterMap[(i / 6) % quads];
                if (glyph < 0) continue;
                int start = 0, end = count;
                var lines = label.cachedTextGenerator.lines;
                for (int line = 0; line < lines.Count; line++)
                {
                    int next = line + 1 < lines.Count ? lines[line + 1].startCharIdx : count;
                    if (glyph < lines[line].startCharIdx || glyph >= next) continue;
                    start = lines[line].startCharIdx; end = next;
                    while (end > start && char.IsWhiteSpace(label.text[end - 1])) end--;
                    break;
                }
                UIVertex vertex = vertices[i];
                vertex.position.x += (glyph - start - (end - start - 1) * .5f) * tracking * label.fontSize;
                vertices[i] = vertex;
            }
            mesh.Clear(); mesh.AddUIVertexTriangleStream(vertices);
        }
    }
}
