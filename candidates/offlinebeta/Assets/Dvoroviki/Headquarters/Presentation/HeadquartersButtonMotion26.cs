#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Client
{
    /// <summary>Home-only visual feedback. Never changes the Button rect, input or action policy.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class HeadquartersButtonMotion26 : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler, ICancelHandler, ISubmitHandler, IDeselectHandler
    {
        private HeadquartersB0View? owner;
        private Button? button;
        private HeadquartersButtonSheen26? sheen;
        private HeadquartersHomeShape27Graphic? homeShape;
        private Graphic? visibleFace;
        private readonly List<RectTransform> visuals = new List<RectTransform>();
        private readonly List<Vector3> visualScales = new List<Vector3>();
        private readonly List<Vector2> layoutPositions = new List<Vector2>();
        private readonly List<Vector2> lastPositions = new List<Vector2>();
        private bool held;
        private bool focused = true, paused;
        private bool hovering;
        private float hover;
        private float transitionFrom, transitionTo, transitionElapsed;
        private int pointer = int.MinValue;
        private float submitRemaining;
        private float compression;
        private float phase;
        private bool allowSheen;
        private bool translateVisual;
        private const float PressSeconds = .08f;
        private const float ReleaseSeconds = .16f;
        private const float PressScale = .975f;
        private const float SheenPeriod = 10f;
        private const float SheenSeconds = .85f;

        private bool CanAnimate => focused && !paused && owner != null && !owner.ReducedEffects && owner.HomeMotionAllowed &&
            button != null && button.isActiveAndEnabled && button.IsInteractable() &&
            visibleFace != null && visibleFace.isActiveAndEnabled && !visibleFace.canvasRenderer.cull &&
            visibleFace.color.a > 0f && visibleFace.canvasRenderer.GetInheritedAlpha() > 0f;

        public static void Install(Button target, HeadquartersB0View view, bool withSheen, int order)
        {
            if (!target.TryGetComponent(out HeadquartersButtonMotion26 motion))
                motion = target.gameObject.AddComponent<HeadquartersButtonMotion26>();
            motion.ResetVisual();
            motion.owner = view;
            motion.button = target;
            motion.allowSheen = withSheen && order >= 0 && order < 2;
            motion.translateVisual = order < 8 || order >= 12;
            motion.phase = SheenSeconds + (order % 2) * 5f;
            motion.visibleFace = null;
            motion.visuals.Clear(); motion.visualScales.Clear();
            motion.layoutPositions.Clear(); motion.lastPositions.Clear();
            foreach (Graphic image in target.GetComponentsInChildren<Graphic>(true))
            {
                if (image.gameObject == target.gameObject || image.raycastTarget || image is HeadquartersButtonSheen26) continue;
                if (image is Text && order >= 8 && order < 12) continue; // Navigation captions keep Nav08 inset.
                motion.visuals.Add(image.rectTransform);
                motion.visualScales.Add(image.rectTransform.localScale);
                motion.layoutPositions.Add(image.rectTransform.anchoredPosition); motion.lastPositions.Add(image.rectTransform.anchoredPosition);
                if (motion.visibleFace == null) motion.visibleFace = image;
            }
            Transform shapeNode = target.transform.Find("HomeShape27");
            motion.homeShape = shapeNode != null ? shapeNode.GetComponent<HeadquartersHomeShape27Graphic>() : null;
            if (motion.homeShape != null) motion.visibleFace = motion.homeShape;
            if (motion.homeShape != null && motion.sheen != null) motion.sheen.gameObject.SetActive(false);
            if (motion.allowSheen && motion.homeShape == null && motion.sheen == null)
            {
                var node = new GameObject("HomeSheen26", typeof(RectTransform), typeof(CanvasRenderer),
                    typeof(HeadquartersButtonSheen26));
                node.transform.SetParent(target.transform, false);
                Transform plate = target.transform.Find("HomePlate26");
                node.transform.SetSiblingIndex(plate != null ? plate.GetSiblingIndex() + 1 : 0);
                motion.sheen = node.GetComponent<HeadquartersButtonSheen26>();
                motion.sheen.raycastTarget = false;
                RectTransform rect = motion.sheen.rectTransform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            }
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || !CanAnimate || held) return;
            pointer = data.pointerId; held = true; submitRemaining = 0f;
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (data.pointerId != pointer) return;
            held = false; pointer = int.MinValue;
        }

        public void OnPointerEnter(PointerEventData data)
        {
            // StandaloneInputModule uses negative pointer IDs for mouse; touch does not hover.
            if (data.pointerId < 0 && CanAnimate) hovering = true;
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (data.pointerId == pointer || data.pointerId < 0) ResetVisual();
        }

        public void OnCancel(BaseEventData data) => ResetVisual();
        public void OnDeselect(BaseEventData data) => ResetVisual();

        public void OnSubmit(BaseEventData data)
        {
            if (!CanAnimate) return;
            submitRemaining = PressSeconds;
        }

        private void LateUpdate()
        {
            if (!CanAnimate) { ResetVisual(); return; }
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            bool pressing = held || submitRemaining > 0f;
            submitRemaining = Mathf.Max(0f, submitRemaining - dt);
            float previousCompression = compression, previousHover = hover;
            float target = pressing ? 1f : 0f;
            if (target != transitionTo)
            {
                transitionFrom = compression; transitionTo = target; transitionElapsed = 0f;
            }
            transitionElapsed += dt;
            float t = Mathf.Clamp01(transitionElapsed / (pressing ? PressSeconds : ReleaseSeconds));
            compression = Mathf.Lerp(transitionFrom, transitionTo, pressing ? t : ReleaseEase(t));
            hover = Mathf.MoveTowards(hover, hovering && !pressing ? 1f : 0f, dt / .14f);
            if (compression != 0f || hover != 0f || previousCompression != compression || previousHover != hover)
                ApplyVisualScale();
            // Only the two primary routes own a recurring glint; hidden/disabled Home never ticks it.
            if (allowSheen) phase = (phase + dt) % SheenPeriod;
            bool sweeping = allowSheen && phase < SheenSeconds && !pressing;
            if (homeShape != null) homeShape.SetSweep(sweeping ? phase / SheenSeconds : -1f);
            else if (sheen != null) sheen.SetSweep(sweeping ? phase / SheenSeconds : -1f);
        }

        private void ApplyVisualScale()
        {
            float scale = Mathf.Lerp(1f, PressScale, compression);
            Vector2 offset = translateVisual ? new Vector2(0f, -2f * compression + hover) : Vector2.zero;
            for (int i = 0; i < visuals.Count; i++)
            {
                RectTransform visual = visuals[i];
                if (visual == null) continue;
                // A layout pass can overwrite anchoredPosition while pressed. Treat that as a new base,
                // not as an animation offset to subtract; never restore a stale layout rectangle.
                Vector2 current = visual.anchoredPosition;
                if (!current.Equals(lastPositions[i])) layoutPositions[i] = current;
                visual.localScale = visualScales[i] * scale;
                visual.anchoredPosition = layoutPositions[i] + offset;
                lastPositions[i] = visual.anchoredPosition;
            }
        }

        private void ResetVisual()
        {
            held = false; hovering = false; pointer = int.MinValue; submitRemaining = 0f;
            transitionFrom = transitionTo = transitionElapsed = 0f;
            if (compression != 0f || hover != 0f)
            {
                compression = hover = 0f;
                ApplyVisualScale();
            }
            if (homeShape != null) homeShape.SetSweep(-1f);
            if (sheen != null) sheen.SetSweep(-1f);
        }

        private static float ReleaseEase(float x)
        {
            // Invert x of cubic-bezier(.2,.8,.2,1), then evaluate its y.
            if (x <= 0f || x >= 1f) return Mathf.Clamp01(x);
            float low = 0f, high = 1f;
            for (int i = 0; i < 12; i++)
            {
                float t = (low + high) * .5f, u = 1f - t;
                float value = 3f * u * u * t * .2f + 3f * u * t * t * .2f + t * t * t;
                if (value < x) low = t; else high = t;
            }
            float parameter = (low + high) * .5f, remaining = 1f - parameter;
            return 3f * remaining * remaining * parameter * .8f +
                3f * remaining * parameter * parameter + parameter * parameter * parameter;
        }

        private void OnApplicationFocus(bool hasFocus) { focused = hasFocus; if (!hasFocus) ResetVisual(); }
        private void OnApplicationPause(bool isPaused) { paused = isPaused; if (isPaused) ResetVisual(); }
        private void OnDisable() => ResetVisual();
    }

    /// <summary>Small clipped highlight inside a Home button; no texture, shader, mask or input target.</summary>
    public sealed class HeadquartersButtonSheen26 : MaskableGraphic
    {
        private float progress = -1f;
        private bool bevel;
        private Color bevelTint = Color.white;

        public void SetBevel(Color tint)
        {
            if (bevel && bevelTint == tint) return;
            bevel = true; bevelTint = tint; SetVerticesDirty();
        }
        private readonly List<Vector2> polygon = new List<Vector2>(8);
        private readonly List<Vector2> clipped = new List<Vector2>(8);

        public void SetSweep(float value)
        {
            if (Mathf.Approximately(progress, value)) return;
            progress = value; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (bevel) DrawBevel(mesh);
            if (progress < 0f || progress > 1f) return;
            Rect rect = rectTransform.rect;
            float inset = Mathf.Min(12f, rect.height * .25f);
            rect = new Rect(rect.x + inset, rect.y + inset, rect.width - inset * 2f, rect.height - inset * 2f);
            if (rect.width <= 0f || rect.height <= 0f) return;
            float halfWidth = rect.width * .05f;
            float skew = rect.height * .5f * Mathf.Tan(20f * Mathf.Deg2Rad);
            float center = Mathf.Lerp(rect.xMin - halfWidth - skew, rect.xMax + halfWidth + skew, progress);
            float peak = .09f * Mathf.Sin(progress * Mathf.PI);
            // Two feathered halves share a bright center; outer edges fade to zero alpha.
            for (int half = 0; half < 2; half++)
            {
                float left = half == 0 ? -halfWidth : 0f;
                float right = half == 0 ? 0f : halfWidth;
                polygon.Clear();
                polygon.Add(new Vector2(center + left - skew, rect.yMin));
                polygon.Add(new Vector2(center + right - skew, rect.yMin));
                polygon.Add(new Vector2(center + right + skew, rect.yMax));
                polygon.Add(new Vector2(center + left + skew, rect.yMax));
                ClipVertical(rect.xMin, true); ClipVertical(rect.xMax, false);
                if (polygon.Count < 3) continue;
                int first = mesh.currentVertCount;
                for (int i = 0; i < polygon.Count; i++)
                {
                    Vector2 point = polygon[i];
                    float centerAtY = center + skew * (2f * (point.y - rect.yMin) / rect.height - 1f);
                    float alpha = peak * Mathf.Clamp01(1f - Mathf.Abs(point.x - centerAtY) / halfWidth);
                    mesh.AddVert(point, new Color(1f, .96f, .8f, alpha), Vector2.zero);
                }
                for (int i = 1; i < polygon.Count - 1; i++) mesh.AddTriangle(first, first + i, first + i + 1);
            }
        }

        private void DrawBevel(VertexHelper mesh)
        {
            Rect rect = rectTransform.rect;
            if (rect.width < 32f || rect.height < 32f) return;
            float left = rect.xMin + 12f, right = rect.xMax - 12f;
            float top = rect.yMax - 7f, bottom = rect.yMin + 7f;
            Color highlight = new Color(bevelTint.r, bevelTint.g, bevelTint.b, .20f);
            Color transparent = new Color(bevelTint.r, bevelTint.g, bevelTint.b, 0f);
            AddGlaze(mesh, left, right, top - Mathf.Min(20f, rect.height * .32f), top,
                transparent, highlight);
            AddGlaze(mesh, left + 5f, right - 5f, top - 1f, top,
                new Color(1f, 1f, 1f, .30f), new Color(1f, 1f, 1f, .30f));
            AddGlaze(mesh, left, right, bottom, bottom + 4f,
                new Color(.005f, .015f, .04f, .32f), new Color(.005f, .015f, .04f, 0f));
        }

        private static void AddGlaze(VertexHelper mesh, float left, float right, float bottom, float top,
            Color lower, Color upper)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(new Vector2(left, bottom), lower, Vector2.zero);
            mesh.AddVert(new Vector2(right, bottom), lower, Vector2.zero);
            mesh.AddVert(new Vector2(right, top), upper, Vector2.zero);
            mesh.AddVert(new Vector2(left, top), upper, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2); mesh.AddTriangle(first, first + 2, first + 3);
        }

        private void ClipVertical(float edge, bool keepRight)
        {
            clipped.Clear();
            if (polygon.Count == 0) return;
            Vector2 previous = polygon[polygon.Count - 1];
            bool previousInside = keepRight ? previous.x >= edge : previous.x <= edge;
            foreach (Vector2 current in polygon)
            {
                bool inside = keepRight ? current.x >= edge : current.x <= edge;
                if (inside != previousInside)
                {
                    float t = (edge - previous.x) / (current.x - previous.x);
                    clipped.Add(new Vector2(edge, Mathf.Lerp(previous.y, current.y, t)));
                }
                if (inside) clipped.Add(current);
                previous = current; previousInside = inside;
            }
            polygon.Clear(); polygon.AddRange(clipped);
        }
    }
}
