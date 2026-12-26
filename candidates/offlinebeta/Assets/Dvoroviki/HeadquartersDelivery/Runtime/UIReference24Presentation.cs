#nullable enable
using System;
using System.Collections.Generic;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.R1.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    /// <summary>Skin the existing HQ Canvas after scene Awake; never constructs a second UI.</summary>
    [DisallowMultipleComponent]
    public sealed class UIReference24Presentation : MonoBehaviour
    {
        private HeadquartersB0View? view;
        private static WeakReference<UIReference24Presentation>? reducedMotionOwner;
        private Func<bool>? ownedReducedMotionPolicy;
        private Func<bool>? previousReducedMotionPolicy;
        private Transform? canvas;
        private readonly Image?[] routeIcons = new Image?[4];
        private readonly Text?[] routeLabels = new Text?[4];
        private readonly float[] previousWidths = new float[4];
        private readonly int[] previousFonts = new int[4];
        private readonly string?[] previousCaptions = new string?[4];
        private readonly float[] previousGlyphLeft = new float[4];
        private readonly bool[] previousGlyphReady = new bool[4];
        private TextGenerator? routeGlyphs;
        private float previousScale = -1;
        private Vector2 narrowWalkRootSize, narrowWalkCaptionSize, narrowWalkSettledPosition;
        private int narrowWalkFontSize, narrowWalkWaitFrames;
        private bool narrowWalkPlacementChecked;
        private readonly List<Vector2> narrowWalkOriginalInk = new List<Vector2>();
        private Vector2 narrowWalkPlacementDelta;
        private bool narrowWalkPlacementFound;
        private readonly Button?[] homeButtons = new Button?[14];
        private readonly Graphic?[] homePlates = new Graphic?[14];
        private Graphic? profilePlate;
        private HeadquartersHomeShape27Graphic? headerLevelPlate02;
        private readonly Dictionary<Image, Color> plateOriginalFills = new Dictionary<Image, Color>();
        private readonly Dictionary<Image, bool> plateOriginalCull = new Dictionary<Image, bool>();
        private readonly Dictionary<GameObject, bool> plateOldGlazes = new Dictionary<GameObject, bool>();
        private readonly List<Graphic> ownedPlates = new List<Graphic>();
        private readonly List<HeadquartersHomeShape27Graphic> homeShapes = new List<HeadquartersHomeShape27Graphic>();
        private Button? profilePlateButton;
        private readonly string[] homeButtonSkins = new string[14];
        private readonly string?[] displayedSkins = new string?[14];
        private Image? feedbackSurface;
        private Text? statusLabel, reactionLabel;
        private string? feedbackSkin;
        private bool homeChromeApplied;
        private bool homeTypography28Ready;
        private readonly Dictionary<Text, Shadow> homeLowerEdges28 = new Dictionary<Text, Shadow>();
        private readonly Dictionary<Text, Shadow> homeDeepEdges28 = new Dictionary<Text, Shadow>();
        private readonly Dictionary<string, Sprite> homeSprites = new Dictionary<string, Sprite>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (HeadquartersB0View candidate in root.GetComponentsInChildren<HeadquartersB0View>(true))
                    Install(candidate);
        }

        public static UIReference24Presentation Install(HeadquartersB0View target)
        {
            if (!target.TryGetComponent<UIReference24Presentation>(out UIReference24Presentation skin))
                skin = target.gameObject.AddComponent<UIReference24Presentation>();
            skin.view = target;
            skin.BindReducedMotionPolicy(true);
            skin.ApplyHomeTypography28();
            skin.Apply();
            return skin;
        }

        private void BindReducedMotionPolicy(bool replaceOwner)
        {
            if (view == null || !isActiveAndEnabled || ownedReducedMotionPolicy != null) return;
            if (reducedMotionOwner != null && reducedMotionOwner.TryGetTarget(out UIReference24Presentation prior) &&
                prior != null && prior != this)
            {
                if (!replaceOwner) return;
                prior.ReleaseReducedMotionPolicy();
            }
            previousReducedMotionPolicy = AutomaticsPressFeedback26.ReducedMotionRequested;
            var weakView = new WeakReference<HeadquartersB0View>(view);
            Func<bool>? fallback = previousReducedMotionPolicy;
            // Capture only a weak Unity owner; preserve an existing host reduction override.
            ownedReducedMotionPolicy = () =>
                (weakView.TryGetTarget(out HeadquartersB0View target) && target != null && target.ReducedEffects) ||
                fallback?.Invoke() == true;
            AutomaticsPressFeedback26.ReducedMotionRequested = ownedReducedMotionPolicy;
            reducedMotionOwner = new WeakReference<UIReference24Presentation>(this);
        }

        private void ReleaseReducedMotionPolicy()
        {
            if (ownedReducedMotionPolicy == null) return;
            if (ReferenceEquals(AutomaticsPressFeedback26.ReducedMotionRequested, ownedReducedMotionPolicy))
                AutomaticsPressFeedback26.ReducedMotionRequested = previousReducedMotionPolicy;
            if (reducedMotionOwner != null && reducedMotionOwner.TryGetTarget(out UIReference24Presentation owner) &&
                ReferenceEquals(owner, this)) reducedMotionOwner = null;
            ownedReducedMotionPolicy = null; previousReducedMotionPolicy = null;
        }

        private void OnEnable() => BindReducedMotionPolicy(false);
        private void OnDisable() => ReleaseReducedMotionPolicy();

        private void ApplyHomeTypography28()
        {
            if (view == null) return;
            Font walk = Resources.Load<Font>("UiPolish28Home/Fonts/RubikItalic-900");
            Font arena = Resources.Load<Font>("UiPolish28Home/Fonts/Rubik-800");
            Font secondary = Resources.Load<Font>("UiPolish28Home/Fonts/Rubik-700");
            Font compact = Resources.Load<Font>("UiPolish28Home/Fonts/RobotoCondensed-600");
            homeTypography28Ready = walk != null && arena != null && secondary != null && compact != null;
            if (homeTypography28Ready) view.ConfigureHomeRouteTypefaces(walk, arena, secondary, compact, 22, 20, 18);
        }

        private void Apply()
        {
            if (view == null) return;
            canvas = view.transform.Find("HeadquartersB0Canvas");
            if (canvas == null) return;
            Surface("ProfileCard", "navy-panel");
            Surface("NeedCard0", "navy-panel"); Surface("NeedCard1", "navy-panel"); Surface("NeedCard2", "navy-panel");
            Surface("CarePanel", "navy-panel"); Surface("MorePanel", "navy-panel"); Surface("ProfilePanel", "navy-panel");
            string[] routes = { "gold-primary", "cobalt-primary", "orange-story", "violet-button" };
            string[] icons = { "walk", "arena", "stories", "tasks" };
            for (int i = 0; i < 4; i++)
            {
                Button? route = Button("Route" + i, routes[i]);
                Button("Care" + i, i == 3 ? "violet-button" : "navy-button");
                Button("Nav" + i, "navy-panel");
                if (route == null) continue;
                routeLabels[i] = route.GetComponentInChildren<Text>(true);
                routeIcons[i] = UIReference24Visuals.Icon(route.transform, "UI24RouteIcon", icons[i], 24);
            }
            foreach (string name in new[] { "ProfileOptions", "TeamButton", "CareLauncher", "MoreLauncher",
                "CareClose", "MoreClose", "ProfileClose", "Profile0", "Profile1", "Text100", "Text150", "Reveal", "Retry" })
                Button(name, "navy-button");
            for (int i = 0; i < 4; i++)
            {
                RememberHomeButton(i, "Route" + i, routes[i]);
                RememberHomeButton(4 + i, "Care" + i, i == 3 ? "violet-button" : "navy-button");
                RememberHomeButton(8 + i, "Nav" + i, "navy-panel");
            }
            RememberHomeButton(12, "ProfileOptions", "navy-button");
            RememberHomeButton(13, "TeamButton", "navy-button");
            Transform feedbackNode = canvas.Find("HomeFeedbackPanel25");
            feedbackSurface = feedbackNode != null ? feedbackNode.GetComponent<Image>() : null;
            Transform statusNode = canvas.Find("Status"), reactionNode = canvas.Find("Reaction");
            statusLabel = statusNode != null ? statusNode.GetComponent<Text>() : null;
            reactionLabel = reactionNode != null ? reactionNode.GetComponent<Text>() : null;
            homeChromeApplied = false;
            feedbackSkin = null;
            previousScale = -1;
            LayoutIcons();
            RefreshHomeStates();
        }

        private void ApplyHeaderAssets02()
        {
            Sprite Load(string role) => Resources.Load<Sprite>("UiHeader02/icons/" + role) ??
                throw new InvalidOperationException("Exact main_screen Header02 decoration missing: " + role);
            view!.ConfigureHeaderReferenceAssets02(Load("portrait-main"), Load("pencil"), Load("parents-lock"),
                Load("team-portrait-back"), Load("team-portrait-middle"), Load("team-portrait-front"),
                Load("logo-main-reference"), Load("team-people"));
        }

        private void Surface(string name, string skin)
        {
            Transform child = canvas!.Find(name);
            if (child != null && child.TryGetComponent(out Image image))
            {
                if (view != null && view.IsHomePresentation && name == "ProfileCard")
                {
                    image.sprite = null; image.color = new Color(1f, 1f, 1f, 0f);
                    image.canvasRenderer.cullTransparentMesh = false;
                }
                else if (view != null && view.IsHomePresentation) HomeSurface(image, skin);
                else UIReference24Visuals.Surface(image, skin);
            }
        }

        private Button? Button(string name, string skin)
        {
            Transform child = canvas!.Find(name);
            if (child == null || !child.TryGetComponent(out Button button)) return null;
            UIReference24Visuals.ButtonSurface(button, skin);
            return button;
        }

        private void LateUpdate()
        {
            LayoutIcons();
            RefreshHomeStates();
            RefreshShapeGeometry();
            FitNarrowWalkPlacement();
            RefreshPlateTints();
        }

        private void FitNarrowWalkPlacement()
        {
            Text? label = routeLabels[0];
            if (view == null || !view.IsHomePresentation || view.TextScale <= 1.25f || label == null) return;
            var hit = (RectTransform)label.transform.parent;
            if (hit.rect.width >= 160f || label.text != "Гулять") return;
            Transform shapeNode = hit.Find("HomeShape27");
            if (shapeNode == null) return;
            var shape = shapeNode.GetComponent<HeadquartersHomeShape27Graphic>();
            if (shape == null || shape.FamilyId != "primary-walk" || shape.ContourVertexCount < 3 ||
                label.transform.localScale != Vector3.one || shape.transform.localScale != Vector3.one) return;
            RectTransform caption = label.rectTransform;
            bool changed = narrowWalkRootSize != hit.rect.size || narrowWalkCaptionSize != caption.rect.size ||
                narrowWalkFontSize != label.fontSize || narrowWalkSettledPosition != caption.anchoredPosition;
            if (changed)
            {
                narrowWalkRootSize = hit.rect.size; narrowWalkCaptionSize = caption.rect.size;
                narrowWalkFontSize = label.fontSize; narrowWalkSettledPosition = caption.anchoredPosition;
                narrowWalkPlacementChecked = false; narrowWalkWaitFrames = 2;
            }
            if (narrowWalkWaitFrames > 0) { narrowWalkWaitFrames--; return; }
            if (narrowWalkPlacementChecked) return;
            // Work from completed post-tracking/post-shadow triangle vertices, never a text bounding box.
            Mesh mesh = label.canvasRenderer.GetMesh();
            if (mesh == null || mesh.vertexCount <= 4) return;
            Vector3[] vertices = mesh.vertices; int[] indices = mesh.triangles;
            var used = new HashSet<int>(); var ink = new List<Vector2>();
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < .00000001f) continue;
                for (int corner = 0; corner < 3; corner++)
                    if (used.Add(indices[i + corner]))
                        ink.Add(shape.rectTransform.InverseTransformPoint(caption.TransformPoint(vertices[indices[i + corner]])));
            }
            if (ink.Count <= 4) return;
            narrowWalkOriginalInk.Clear(); narrowWalkOriginalInk.AddRange(ink);
            narrowWalkPlacementDelta = Vector2.zero; narrowWalkPlacementFound = false;
            bool Fits(Vector2 translation)
            {
                Vector3 worldOffset = hit.TransformVector(new Vector3(translation.x, translation.y, 0f));
                Vector2 offset = shape.rectTransform.InverseTransformVector(worldOffset);
                foreach (Vector2 point in ink)
                {
                    Vector2 moved = point + offset;
                    if (!shape.ContainsLocalPoint(moved, 2f)) return false;
                    Vector2 inHit = hit.InverseTransformPoint(shape.rectTransform.TransformPoint(moved));
                    if (!hit.rect.Contains(inHit)) return false;
                }
                return true;
            }
            narrowWalkPlacementChecked = true;
            if (Fits(Vector2.zero)) { narrowWalkPlacementFound = true; return; }
            // One deterministic translation from RUN06's720post-effect vertices and68contour points.
            // Whole-word offsets preserve every glyph outline, spacing and reading order. No search.
            if (label.fontSize != 40) return;
            var shift = new Vector2(1f, -10f);
            if (!Fits(shift)) return; // New geometry still fails closed under the unchanged2UI-unit criterion.
            narrowWalkPlacementDelta = shift; narrowWalkPlacementFound = true;
            caption.anchoredPosition += shift;
            narrowWalkSettledPosition = caption.anchoredPosition;
        }

        private void RememberHomeButton(int index, string name, string normalSkin)
        {
            Transform child = canvas!.Find(name);
            homeButtons[index] = child != null ? child.GetComponent<Button>() : null;
            homeButtonSkins[index] = normalSkin;
            displayedSkins[index] = null;
        }

        private void RefreshHomeStates()
        {
            if (view == null || !view.IsHomePresentation) return;
            if (!homeChromeApplied)
            {
                // C08Navigation enables Home after sceneLoaded Install. Bind on that actual
                // presentation transition, not only during the earlier non-Home installation.
                ApplyHeaderAssets02();
                foreach (string name in new[] { "ProfileCard", "NeedCard0", "NeedCard1", "NeedCard2",
                    "CarePanel", "MorePanel", "ProfilePanel", "HomeCarePanel25", "HomeNavigationPanel25" })
                    Surface(name, "navy-panel");
                string[] careNames = { "care-food", "care-play", "care-wash", "care-rest" };
                string[] navNames = { "nav-home", "nav-adventures", "nav-games", "nav-friends" };
                string[] routeNames = { "walk", "arena", "stories", "tasks" };
                string[] needNames = { "need-food", "need-energy", "need-mood" };
                for (int i = 0; i < 4; i++)
                {
                    ReplaceHomeIcon("Care" + i + "/Reference-" + careNames[i], careNames[i]);
                    ReplaceHomeIcon("Nav" + i + "/Reference-" + navNames[i], navNames[i]);
                    Sprite? routeSprite = HomeSprite("icons/" + routeNames[i]);
                    if (routeIcons[i] != null && routeSprite != null) routeIcons[i]!.sprite = routeSprite;
                }
                for (int i = 0; i < 3; i++) ReplaceHomeIcon("Reference-" + needNames[i], needNames[i]);
                foreach (string name in new[] { "CareClose", "MoreClose", "ProfileClose", "Profile0", "Profile1", "Text100", "Text150", "Reveal", "Retry" })
                    Surface(name, "navy-button");
                ApplyHomeMaterialDepth();
                if (profilePlateButton != null) HeadquartersButtonMotion26.Install(profilePlateButton, view, false, 14);
                for (int i = 0; i < homeButtons.Length; i++)
                    if (homeButtons[i] != null)
                        HeadquartersButtonMotion26.Install(homeButtons[i]!, view, i < 2, i);
                homeChromeApplied = true;
            }
            for (int i = 0; i < homeButtons.Length; i++)
            {
                Button? button = homeButtons[i];
                if (button == null) continue;
                bool enabled = button.IsInteractable();
                bool inStrip = i >= 4 && i < 12;
                bool transparentStrip = inStrip && homePlates[i] == null;
                string skin = inStrip ? (enabled ? "strip-active" : "strip-disabled") :
                    enabled ? homeButtonSkins[i] : "navy-disabled";
                if (displayedSkins[i] == skin) continue;
                Image surface = button.GetComponent<Image>();
                if (inStrip) { surface.sprite = null; surface.color = Color.white; }
                else if (!HomeSurface(surface, skin)) continue;
                if (homePlates[i] != null) surface.color = new Color(1f, 1f, 1f, 0f);
                if (homePlates[i] != null) homePlates[i]!.color = enabled ? Color.white : new Color32(158, 183, 208, 255);
                displayedSkins[i] = skin;
                // One common strip, four original hit targets; tint is only transient interaction feedback.
                ColorBlock colors = button.colors;
                colors.normalColor = transparentStrip ? Color.clear : Color.white;
                colors.highlightedColor = transparentStrip ? new Color(.65f, .84f, 1f, .12f) : new Color(.94f, .98f, 1f, 1f);
                colors.pressedColor = transparentStrip ? new Color(.65f, .84f, 1f, .22f) : new Color(.93f, .93f, .93f, 1f);
                colors.selectedColor = transparentStrip ? new Color(.65f, .84f, 1f, .16f) : new Color(.87f, .95f, 1f, 1f);
                colors.disabledColor = transparentStrip ? Color.clear : Color.white;
                button.colors = colors;
                foreach (Image decoration in button.GetComponentsInChildren<Image>(true))
                    if (decoration != surface && !decoration.raycastTarget)
                        decoration.color = enabled ? Color.white : new Color32(158, 183, 208, 255);
                Text? caption = button.GetComponentInChildren<Text>(true);
                if (caption != null)
                    caption.color = !enabled ? new Color32(199, 222, 244, 255) :
                        i == 0 ? homeTypography28Ready ? new Color32(64, 32, 9, 255) : new Color32(55, 38, 0, 255) :
                        i == 8 ? new Color32(255, 219, 99, 255) : i >= 9 && i <= 11 ? new Color32(142, 188, 246, 255) : new Color32(245, 249, 255, 255);
            }
            if (feedbackSurface == null) return;
            string next = view.HomeFeedbackIsError ? "error" : view.HomeFeedbackIsConfirmed ? "confirmed" : "pending";
            if (feedbackSkin == next) return;
            // Transient confirmed care uses a neutral bubble; idle status visibility is owned by the view.
            // Errors retain their stronger treatment; text and save-state ownership stay in the view.
            if (!HomeSurface(feedbackSurface, next == "error" ? "navy-error" : "navy-panel")) return;
            feedbackSurface.color = new Color(1f, 1f, 1f, next == "error" ? 1f : .88f);
            feedbackSkin = next;
            Color copy = view.HomeFeedbackIsError ? new Color32(255, 218, 210, 255) : new Color32(245, 249, 255, 255);
            if (statusLabel != null) statusLabel.color = copy;
            if (reactionLabel != null) reactionLabel.color = new Color32(199, 222, 244, 255);
        }

        private void ApplyHomeMaterialDepth()
        {
            // Reference-led material depth on existing surfaces, without another raycast layer.
            for (int i = 0; i < homeButtons.Length; i++)
            {
                Button? button = homeButtons[i];
                if (button == null) continue;
                if (i < 8 || i >= 12)
                {
                    if (!button.TryGetComponent(out Shadow depth)) depth = button.gameObject.AddComponent<Shadow>();
                    depth.effectColor = new Color(.015f, .035f, .075f, .72f);
                    depth.effectDistance = new Vector2(0f, -3f); depth.useGraphicAlpha = true;
                    string plate = i == 0 ? "gold" : i == 1 ? "cobalt" :
                        i == 2 ? "orange" : i == 3 || i == 7 ? "violet" :
                        i == 4 ? "green" : i == 5 ? "blue" : i == 6 ? "cyan" : "navy";
                    homePlates[i] = HomePlateAt(button.transform, plate);
                    if (homePlates[i] == null)
                        HomeBevelAt(button.transform, i == 0 ? new Color(1f, .96f, .65f) : new Color(.62f, .87f, 1f));
                }
                Text? caption = button.GetComponentInChildren<Text>(true);
                if (caption == null) continue;
                Shadow? textDepth = null;
                foreach (Shadow effect in caption.GetComponents<Shadow>())
                    if (effect.GetType() == typeof(Shadow)) { textDepth = effect; break; }
                if (textDepth == null) textDepth = caption.gameObject.AddComponent<Shadow>();
                textDepth.effectColor = i == 0 ? new Color(1f, .96f, .55f, .65f) : new Color(.01f, .025f, .06f, .8f);
                textDepth.effectDistance = i == 0 ? new Vector2(0f, 1f) : new Vector2(0f, -1f);
                textDepth.useGraphicAlpha = true;
                if (i >= 12)
                {
                    textDepth.effectColor = new Color32(0, 22, 51, 204);
                    textDepth.effectDistance = new Vector2(0f, -6f); // Fixed four-reference-pixel text unit.
                }
                if (homeTypography28Ready && i < 4)
                {
                    if (i == 0)
                    {
                        textDepth.effectColor = new Color32(255, 238, 178, 255);
                        textDepth.effectDistance = new Vector2(0f, 1f);
                        if (!homeLowerEdges28.TryGetValue(caption, out Shadow warmLower) || warmLower == null)
                        {
                            warmLower = caption.gameObject.AddComponent<Shadow>(); homeLowerEdges28[caption] = warmLower;
                        }
                        warmLower.effectColor = new Color32(248, 187, 44, 255);
                        warmLower.effectDistance = Vector2.zero; warmLower.enabled = false; warmLower.useGraphicAlpha = true;
                        if (!caption.TryGetComponent(out Outline walkOutline)) walkOutline = caption.gameObject.AddComponent<Outline>();
                        walkOutline.effectColor = new Color32(60, 28, 7, 255);
                        walkOutline.effectDistance = new Vector2(.55f, .55f); walkOutline.useGraphicAlpha = true;
                    }
                    else
                    {
                        if (!caption.TryGetComponent(out Outline letteringOutline))
                            letteringOutline = caption.gameObject.AddComponent<Outline>();
                        letteringOutline.effectColor = new Color32(11, 32, 94, 255);
                        letteringOutline.effectDistance = new Vector2(.55f, .55f);
                        letteringOutline.useGraphicAlpha = true;
                        textDepth.effectColor = new Color32(24, 52, 92, 255);
                        textDepth.effectDistance = new Vector2(0f, -1f);
                        if (!homeDeepEdges28.TryGetValue(caption, out Shadow deepEdge) || deepEdge == null)
                        {
                            deepEdge = caption.gameObject.AddComponent<Shadow>(); homeDeepEdges28[caption] = deepEdge;
                        }
                        deepEdge.effectColor = new Color32(8, 18, 58, 85);
                        // Shadow copies the previous2px extrusion too: use1px here so the deepest layer is3px, not5px.
                        deepEdge.effectDistance = Vector2.zero; deepEdge.enabled = false; deepEdge.useGraphicAlpha = true;
                    }
                }
            }
            foreach (string name in new[] { "ProfileCard", "HomeCarePanel25", "HomeNavigationPanel25", "NeedCard0", "NeedCard1", "NeedCard2" })
            {
                Transform surface = canvas!.Find(name);
                if (surface == null) continue;
                if (!name.StartsWith("NeedCard", StringComparison.Ordinal))
                {
                    if (!surface.TryGetComponent(out Shadow depth)) depth = surface.gameObject.AddComponent<Shadow>();
                    depth.effectColor = new Color(.005f, .025f, .06f, .7f);
                    depth.effectDistance = new Vector2(0f, -2f); depth.useGraphicAlpha = true;
                }
                Graphic? plate = HomePlateAt(surface, "navy");
                if (plate == null) HomeBevelAt(surface, new Color(.45f, .8f, 1f));
                if (name == "ProfileCard")
                {
                    profilePlate = plate; profilePlateButton = surface.GetComponent<Button>();
                }
            }
        }

        private Graphic? HomePlateAt(Transform parent, string name)
        {
            Graphic plate;
            if (HeadquartersHomeShape27Graphic.TryFamily(parent.name, out string family))
            {
                Transform existingShape = parent.Find("HomeShape27");
                HeadquartersHomeShape27Graphic shape;
                if (existingShape != null) shape = existingShape.GetComponent<HeadquartersHomeShape27Graphic>();
                else
                {
                    var node = new GameObject("HomeShape27", typeof(RectTransform), typeof(CanvasRenderer),
                        typeof(HeadquartersHomeShape27Graphic));
                    node.transform.SetParent(parent, false); node.transform.SetAsFirstSibling();
                    shape = node.GetComponent<HeadquartersHomeShape27Graphic>();
                    ownedPlates.Add(shape); homeShapes.Add(shape);
                }
                shape.Configure(family, name == "cobalt" ? "blue" : name);
                string headerRole = parent.name == "ProfileCard" ? "name" :
                    parent.name == "TeamButton" ? "team" : parent.name == "ProfileOptions" ? "parents" : string.Empty;
                if (headerRole.Length != 0 && view != null)
                    shape.ConfigureHeaderReference(headerRole, view.HeaderPaintRect02(headerRole));
                if (parent.name == "ProfileCard" && view != null)
                {
                    if (headerLevelPlate02 == null)
                    {
                        var levelNode = new GameObject("HomeHeaderLevelShape02", typeof(RectTransform),
                            typeof(CanvasRenderer), typeof(HeadquartersHomeShape27Graphic));
                        levelNode.transform.SetParent(parent, false); levelNode.transform.SetSiblingIndex(1);
                        headerLevelPlate02 = levelNode.GetComponent<HeadquartersHomeShape27Graphic>();
                        headerLevelPlate02.Configure("profile-name", "navy");
                        ownedPlates.Add(headerLevelPlate02); homeShapes.Add(headerLevelPlate02);
                    }
                    headerLevelPlate02.ConfigureHeaderReference("level", view.HeaderPaintRect02("level"));
                    headerLevelPlate02.RefreshGeometry(view.HeaderInkHeight02("level"));
                }
                // Home36 U01 Configure owns the common procedural face/bevel palette.
                // Keep legacy Finish31 sprite assets available without painting over this finish.
                shape.RefreshGeometry(ShapeFaceHeight(shape)); plate = shape;
                Transform oldPlate = parent.Find("HomePlate26");
                if (oldPlate != null && !plateOldGlazes.ContainsKey(oldPlate.gameObject))
                { plateOldGlazes.Add(oldPlate.gameObject, oldPlate.gameObject.activeSelf); oldPlate.gameObject.SetActive(false); }
            }
            else
            {
                Sprite? sprite = HomeSprite("materials/" + name);
                if (sprite == null) return null;
                Transform existing = parent.Find("HomePlate26");
                Image image;
                if (existing != null) image = existing.GetComponent<Image>();
                else
                {
                    var node = new GameObject("HomePlate26", typeof(RectTransform), typeof(Image));
                    node.transform.SetParent(parent, false); node.transform.SetAsFirstSibling();
                    image = node.GetComponent<Image>(); ownedPlates.Add(image);
                }
                image.sprite = sprite; image.type = Image.Type.Sliced; image.fillCenter = true;
                image.pixelsPerUnitMultiplier = 1f; image.preserveAspect = false;
                RectTransform rect = image.rectTransform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(-12f, -12f); rect.offsetMax = new Vector2(12f, 12f);
                plate = image;
            }
            plate.color = Color.white; plate.raycastTarget = false;
            // Keep the original graphic as the hit/transition target, with only its old fill invisible.
            // CanvasRenderer tint is independent of this vertex alpha and is mirrored on the child.
            if (parent.TryGetComponent(out Image original))
            {
                if (!plateOriginalFills.ContainsKey(original)) plateOriginalFills.Add(original, original.color);
                if (!plateOriginalCull.ContainsKey(original))
                    plateOriginalCull.Add(original, original.canvasRenderer.cullTransparentMesh);
                original.canvasRenderer.cullTransparentMesh = false;
                original.color = new Color(1f, 1f, 1f, 0f);
            }

            Transform oldGlaze = parent.Find("HomeMaterial26");
            if (oldGlaze != null)
            {
                if (!plateOldGlazes.ContainsKey(oldGlaze.gameObject))
                    plateOldGlazes.Add(oldGlaze.gameObject, oldGlaze.gameObject.activeSelf);
                oldGlaze.gameObject.SetActive(false);
            }
            return plate;
        }

        private float ShapeFaceHeight(HeadquartersHomeShape27Graphic shape)
        {
            if (view != null && shape.FamilyId.StartsWith("header-", StringComparison.Ordinal))
                return view.HeaderInkHeight02(shape.FamilyId.Substring(7));
            for (int i = 0; i < routeLabels.Length; i++)
            {
                Text? label = routeLabels[i]; Image? icon = routeIcons[i];
                if (label == null || label.transform.parent != shape.transform.parent) continue;
                return Mathf.Max(label.preferredHeight,
                    icon != null && icon.isActiveAndEnabled ? icon.rectTransform.rect.height : 0f);
            }
            return 0f;
        }

        private void RefreshShapeGeometry()
        {
            foreach (HeadquartersHomeShape27Graphic shape in homeShapes)
                if (shape != null)
                {
                    if (view != null && shape.FamilyId.StartsWith("header-", StringComparison.Ordinal))
                    {
                        string role = shape.FamilyId.Substring(7);
                        shape.ConfigureHeaderReference(role, view.HeaderPaintRect02(role));
                    }
                    shape.RefreshGeometry(ShapeFaceHeight(shape));
                }
        }

        private void RefreshPlateTints()
        {
            // The original Button remains the sole transition/input owner. Mirror its current fade
            // so the opaque child plate keeps pressed/focus feedback even with motion disabled.
            for (int i = 0; i < homePlates.Length; i++)
                if (homePlates[i] != null && homeButtons[i] != null)
                    homePlates[i]!.canvasRenderer.SetColor(homeButtons[i]!.targetGraphic.canvasRenderer.GetColor());
            if (profilePlate != null && profilePlateButton != null)
                profilePlate.canvasRenderer.SetColor(profilePlateButton.targetGraphic.canvasRenderer.GetColor());
            if (headerLevelPlate02 != null && profilePlateButton != null)
                headerLevelPlate02.canvasRenderer.SetColor(profilePlateButton.targetGraphic.canvasRenderer.GetColor());
        }

        private static void HomeBevelAt(Transform parent, Color tint)
        {
            Transform existing = parent.Find("HomeMaterial26");
            HeadquartersButtonSheen26 material;
            if (existing != null) material = existing.GetComponent<HeadquartersButtonSheen26>();
            else
            {
                var node = new GameObject("HomeMaterial26", typeof(RectTransform), typeof(CanvasRenderer),
                    typeof(HeadquartersButtonSheen26));
                node.transform.SetParent(parent, false); node.transform.SetAsFirstSibling();
                material = node.GetComponent<HeadquartersButtonSheen26>();
                RectTransform rect = material.rectTransform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            }
            material.raycastTarget = false; material.SetBevel(tint);
        }

        private Sprite? HomeSprite(string resource)
        {
            if (homeSprites.TryGetValue(resource, out Sprite cached) && cached != null) return cached;
            // Exact Home29 glossy navigation overrides; the accepted earlier sprites remain fallbacks.
            Sprite loaded = Resources.Load<Sprite>("UiFinish31Home/" + resource);
            if (loaded == null) loaded = Resources.Load<Sprite>("UiRevision29Home/" + resource);
            if (loaded == null) loaded = Resources.Load<Sprite>("UiFinish26Home/" + resource);
            if (loaded == null) loaded = Resources.Load<Sprite>("UiFinish25Home/" + resource);
            if (loaded == null) return null;
            homeSprites[resource] = loaded;
            return loaded;
        }

        private bool HomeSurface(Image image, string name)
        {
            Sprite? sprite = HomeSprite("skins/" + name);
            if (sprite == null) return UIReference24Visuals.Surface(image, name);
            image.sprite = sprite; image.type = Image.Type.Sliced;
            image.fillCenter = true; image.preserveAspect = false;
            image.pixelsPerUnitMultiplier = 1f; image.color = Color.white;
            return true;
        }

        private void ReplaceHomeIcon(string path, string resource)
        {
            Transform child = canvas!.Find(path);
            if (child == null || !child.TryGetComponent<Image>(out Image image)) return;
            Sprite? sprite = HomeSprite("icons/" + resource);
            if (sprite == null) return;
            image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
        }

        private void LayoutIcons()
        {
            if (view == null || canvas == null) return;
            bool scaleChanged = view.TextScale != previousScale;
            previousScale = view.TextScale;
            for (int i = 0; i < routeLabels.Length; i++)
            {
                Text? label = routeLabels[i]; Image? icon = routeIcons[i];
                if (label == null || icon == null) continue;
                var button = (RectTransform)label.transform.parent;
                if (view.IsHomePresentation)
                {
                    icon.gameObject.SetActive(view.HomeRouteIconVisible(i));
                    icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, .5f);
                    icon.rectTransform.pivot = new Vector2(0f, .5f);
                    float iconSide = i == 1 ? 24f : i == 0 ? 28f : 26f;
                    icon.rectTransform.sizeDelta = new Vector2(iconSide, iconSide);
                    // Do not stomp an active child-only press offset every frame.
                    if (previousWidths[i] != button.rect.width || previousFonts[i] != label.fontSize || scaleChanged)
                        icon.rectTransform.anchoredPosition = new Vector2(button.rect.width * (i == 1 ? .06f : .075f), 0f);
                    previousWidths[i] = button.rect.width; previousFonts[i] = label.fontSize;
                    continue;
                }
                float width = button.rect.width;
                bool glyphReady = TryGlyphLeft(label, button, out float glyphLeft);
                if (!scaleChanged && previousWidths[i] == width && previousFonts[i] == label.fontSize &&
                    previousCaptions[i] == label.text && previousGlyphReady[i] == glyphReady && previousGlyphLeft[i] == glyphLeft) continue;
                previousWidths[i] = width; previousFonts[i] = label.fontSize; previousCaptions[i] = label.text;
                previousGlyphReady[i] = glyphReady; previousGlyphLeft[i] = glyphLeft;
                // Large text and narrow routes keep every pixel of the original caption space.
                // The caption RectTransform is never narrowed, including during a scale transition:
                // HQ's synchronous VisibleTextFits guard must see its original measured geometry.
                // Test actual generated glyphs, including the current pivot/alignment/DPI and pixel rounding.
                // 6 edge +24 icon +4 clear pixels; never narrow the original caption to make it fit.
                bool fits = view.TextScale <= 1.25f && glyphReady && glyphLeft - button.rect.xMin >= 34;
                icon.gameObject.SetActive(fits);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0, .5f);
                icon.rectTransform.pivot = new Vector2(0, .5f);
                icon.rectTransform.anchoredPosition = new Vector2(6, 0);
            }
        }

        private bool TryGlyphLeft(Text label, RectTransform button, out float left)
        {
            left = 0;
            if (label.font == null || string.IsNullOrEmpty(label.text)) return false;
            routeGlyphs ??= new TextGenerator();
            if (!routeGlyphs.Populate(label.text, label.GetGenerationSettings(label.rectTransform.rect.size))) return false;
            var vertices = routeGlyphs.verts;
            if (vertices.Count == 0) return false;
            float unit = 1 / label.pixelsPerUnit;
            Vector2 first = vertices[0].position * unit;
            Vector2 rounding = label.PixelAdjustPoint(first) - first;
            left = float.PositiveInfinity;
            // Unity6 uGUI Text.OnPopulateMesh renders every vertex; there is no trailing-quad exclusion.
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 point = vertices[i].position * unit;
                point.x += rounding.x; point.y += rounding.y;
                point = button.InverseTransformPoint(label.rectTransform.TransformPoint(point));
                left = Mathf.Min(left, point.x);
            }
            return !float.IsInfinity(left) && !float.IsNaN(left);
        }

        private void OnDestroy()
        {
            ReleaseReducedMotionPolicy();
            foreach (Shadow edge in homeLowerEdges28.Values)
                if (edge != null) { edge.enabled = false; Destroy(edge); }
            foreach (Shadow edge in homeDeepEdges28.Values)
                if (edge != null) { edge.enabled = false; Destroy(edge); }
            foreach (KeyValuePair<Image, bool> original in plateOriginalCull)
                if (original.Key != null) original.Key.canvasRenderer.cullTransparentMesh = original.Value;
            foreach (KeyValuePair<Image, Color> original in plateOriginalFills)
                if (original.Key != null) original.Key.color = original.Value;
            foreach (KeyValuePair<GameObject, bool> original in plateOldGlazes)
                if (original.Key != null) original.Key.SetActive(original.Value);
            foreach (Graphic plate in ownedPlates)
                if (plate != null) { plate.gameObject.SetActive(false); Destroy(plate.gameObject); }
            (routeGlyphs as System.IDisposable)?.Dispose();
        }
    }
}
