#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>Automatics-only visual response. The Button alone owns input and gameplay activation.</summary>
    [DisallowMultipleComponent]
    public sealed class AutomaticsPressFeedback26 : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IPointerEnterHandler, IPointerExitHandler, ICancelHandler, ISubmitHandler, IDeselectHandler
    {
        // Optional host policy seam; no account setting, schema, PlayerPrefs or device probe is created.
        public static Func<bool>? ReducedMotionRequested { get; set; }
        public bool ReduceMotion { get; set; }
        public bool PresentationEnabled { get; set; } = true;
        private Button owner = null!;
        private readonly List<RectTransform> visuals = new List<RectTransform>();
        private readonly List<Vector3> originalScales = new List<Vector3>();
        private readonly List<Vector2> lastPositions = new List<Vector2>();
        private readonly List<Vector2> layoutPositions = new List<Vector2>();
        private bool down, primary, hover, previousPressed, focused, paused;
        private int pointer;
        private float amount, hoverAmount, submitUntil, transitionFrom, transitionTime;
        private RectTransform? sheenRoot, sheenBand;
        private Image? sheenImage;
        private Texture2D? sheenTexture;
        private Sprite? sheenSprite;
        private Image? materialRoot, materialPlate;
        private Sprite? desiredPlate;
        private Color desiredPlateTint = Color.white, legacyColor, legacyCanvasTint;
        private bool materialBound, legacyCullTransparent;
        private Graphic? legacyTarget;
        private BaseMeshEffect[] legacyDecoration = Array.Empty<BaseMeshEffect>();
        private bool[] legacyDecorationEnabled = Array.Empty<bool>();
        private bool Reduced => ReduceMotion || ReducedMotionRequested?.Invoke() == true;

        public static bool BindMaterialPlate(Image source, Sprite? sprite, Color tint)
        {
            AutomaticsPressFeedback26 effect = source.GetComponent<AutomaticsPressFeedback26>();
            if (sprite == null || !source.enabled)
            { if (effect != null) effect.RestoreMaterialPlate(true); return false; }
            if (effect == null) effect = source.gameObject.AddComponent<AutomaticsPressFeedback26>();
            return effect.BindMaterial(source, sprite, tint);
        }

        public static void RestoreMaterialPlate(Image source)
        {
            AutomaticsPressFeedback26 effect = source.GetComponent<AutomaticsPressFeedback26>();
            if (effect != null) effect.RestoreMaterialPlate(true);
        }

        private bool BindMaterial(Image source, Sprite sprite, Color tint)
        {
            RestoreMaterialPlate(false);
            PresentationEnabled = true;
            materialRoot = source; desiredPlate = sprite; desiredPlateTint = tint;
            owner = source.GetComponent<Button>();
            legacyColor = source.color; legacyCanvasTint = source.canvasRenderer.GetColor();
            legacyCullTransparent = source.canvasRenderer.cullTransparentMesh;
            legacyTarget = owner != null ? owner.targetGraphic : null;
            Color nativeTint = legacyTarget != null ? legacyTarget.canvasRenderer.GetColor() : legacyCanvasTint;
            legacyDecoration = source.GetComponents<BaseMeshEffect>();
            legacyDecorationEnabled = new bool[legacyDecoration.Length];
            for (int i = 0; i < legacyDecoration.Length; i++)
            { legacyDecorationEnabled[i] = legacyDecoration[i].enabled; legacyDecoration[i].enabled = false; }
            if (materialPlate == null)
            {
                var node = new GameObject("Auto26MaterialPlate", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                node.transform.SetParent(source.transform, false); node.GetComponent<LayoutElement>().ignoreLayout = true;
                materialPlate = node.GetComponent<Image>();
            }
            materialPlate.transform.SetAsFirstSibling(); materialPlate.gameObject.SetActive(true);
            materialPlate.sprite = sprite; materialPlate.type = Image.Type.Sliced;
            materialPlate.color = tint * MaterialAuthoredTint(legacyColor); materialPlate.raycastTarget = false; materialPlate.preserveAspect = false;
            materialPlate.fillCenter = true; materialPlate.pixelsPerUnitMultiplier = 1;
            RectTransform rect = materialPlate.rectTransform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(-12, -12); rect.offsetMax = new Vector2(12, 12);
            // Keep the original enabled raycast Graphic and rectangle. Only its superseded pixels disappear.
            source.color = Color.clear; source.canvasRenderer.cullTransparentMesh = false;
            source.CrossFadeColor(Color.white, 0, true, true);
            if (owner != null) owner.targetGraphic = materialPlate;
            materialPlate.CrossFadeColor(nativeTint, 0, true, true);
            materialBound = true; PlaceSheenOnCurrentSurface(); return true;
        }

        private void RestoreMaterialPlate(bool discard)
        {
            ResetVisuals();
            if (materialBound && materialRoot != null)
            {
                Color nativeTint = materialPlate != null ? materialPlate.canvasRenderer.GetColor() : legacyCanvasTint;
                materialRoot.color = legacyColor; materialRoot.canvasRenderer.cullTransparentMesh = legacyCullTransparent;
                materialRoot.CrossFadeColor(legacyCanvasTint, 0, true, true);
                if (owner != null && owner.targetGraphic == materialPlate)
                {
                    owner.targetGraphic = legacyTarget;
                    if (legacyTarget != null) legacyTarget.CrossFadeColor(nativeTint, 0, true, true);
                }
                for (int i = 0; i < legacyDecoration.Length; i++)
                    if (legacyDecoration[i] != null) legacyDecoration[i].enabled = legacyDecorationEnabled[i];
            }
            materialBound = false;
            if (materialPlate != null) materialPlate.gameObject.SetActive(false);
            if (discard) desiredPlate = null;
            PlaceSheenOnCurrentSurface();
        }

        private void OnEnable()
        {
            focused = Application.isFocused;
            if (desiredPlate != null && materialRoot != null && materialRoot.enabled)
                BindMaterial(materialRoot, desiredPlate, desiredPlateTint);
        }

        private void LateUpdate()
        {
            if (!materialBound)
            {
                if (desiredPlate != null && materialRoot != null && materialRoot.enabled) BindMaterial(materialRoot, desiredPlate, desiredPlateTint);
                return;
            }
            if (materialRoot == null || materialPlate == null) return;
            if (materialPlate.gameObject.activeSelf != materialRoot.enabled) materialPlate.gameObject.SetActive(materialRoot.enabled);
            if (!materialRoot.enabled || materialRoot.color == Color.clear) return;
            // Replay may author a new semantic panel color without rebuilding this page.
            legacyColor = materialRoot.color;
            materialPlate.color = desiredPlateTint * MaterialAuthoredTint(legacyColor);
            materialRoot.color = Color.clear;
        }

        private static Color MaterialAuthoredTint(Color value)
        {
            Color32 authored = value;
            return authored.r == 247 && authored.g == 238 && authored.b == 220 ? Color.white : value;
        }

        public static void Attach(Button button, bool primary)
        {
            AutomaticsPressFeedback26 effect = button.GetComponent<AutomaticsPressFeedback26>();
            if (effect == null) effect = button.gameObject.AddComponent<AutomaticsPressFeedback26>();
            effect.owner = button; effect.primary = primary; effect.PresentationEnabled = true;
        }

        private void Awake() => focused = Application.isFocused;

        private bool Available => focused && !paused && PresentationEnabled && owner != null && owner.isActiveAndEnabled && owner.gameObject.activeInHierarchy && owner.IsInteractable() &&
            (materialRoot == null || materialRoot.enabled);

        private void Capture()
        {
            Restore();
            foreach (Transform child in transform)
            {
                if (!child.gameObject.activeSelf || child.name == "Auto26Sheen" || !(child is RectTransform rect)) continue;
                if (child.GetComponentInChildren<Graphic>(false) == null) continue;
                visuals.Add(rect); originalScales.Add(rect.localScale);
                lastPositions.Add(rect.anchoredPosition); layoutPositions.Add(rect.anchoredPosition);
            }
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (!Available || data.button != PointerEventData.InputButton.Left || down) return;
            Capture(); down = true; pointer = data.pointerId;
        }
        public void OnPointerUp(PointerEventData data) { if (down && pointer == data.pointerId) down = false; }
        public void OnPointerEnter(PointerEventData data)
        {
            if (!Available || data.pointerId >= 0 || down) return;
            Capture(); hover = true; pointer = data.pointerId;
        }
        public void OnPointerExit(PointerEventData data) { if (pointer == data.pointerId) ResetVisuals(); }
        public void OnCancel(BaseEventData data) => ResetVisuals();
        public void OnDeselect(BaseEventData data) => ResetVisuals();
        public void OnSubmit(BaseEventData data)
        {
            if (!Available) return;
            Capture(); submitUntil = Time.unscaledTime + .08f;
            // Never Invoke/Execute/Use the event: the existing Button still activates exactly once.
        }

        private void Update()
        {
            if (!Available) { ResetVisuals(); return; }
            bool pressed = down || Time.unscaledTime < submitUntil;
            if (Reduced)
            {
                Restore(); amount = hoverAmount = transitionFrom = transitionTime = 0; previousPressed = false;
                if (sheenRoot != null) sheenRoot.gameObject.SetActive(false);
                return; // Existing Button ColorTint remains the static pressed/focus feedback.
            }
            float target = pressed ? 1 : 0;
            if (pressed != previousPressed)
            { transitionFrom = amount; transitionTime = 0; previousPressed = pressed; }
            transitionTime += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(transitionTime / (pressed ? .08f : .16f));
            amount = Mathf.Lerp(transitionFrom, target, 1 - Mathf.Pow(1 - progress, 3));
            hoverAmount = Mathf.MoveTowards(hoverAmount, hover && !pressed ? 1 : 0, Time.unscaledDeltaTime / .14f);
            float eased = amount;
            for (int i = 0; i < visuals.Count; i++)
            {
                if (visuals[i] == null) continue;
                Vector2 current = visuals[i].anchoredPosition;
                // Retain the exact latest layout origin. Repeated (origin + delta) - delta accumulates float residue.
                // A different externally written position becomes the new origin, including subpixel layout changes.
                Vector2 origin = current.Equals(lastPositions[i]) ? layoutPositions[i] : current;
                layoutPositions[i] = origin;
                Vector2 offset = Vector2.down * (2 * eased) + Vector2.up * (hoverAmount * (1 - eased));
                visuals[i].localScale = originalScales[i] * Mathf.Lerp(1, .975f, eased);
                visuals[i].anchoredPosition = origin + offset;
                lastPositions[i] = visuals[i].anchoredPosition;
            }
            if (!pressed && !hover && amount == 0 && hoverAmount == 0) Restore();
            UpdateSheen(pressed);
        }

        private void CreateSheen()
        {
            Image surface = materialBound && materialPlate != null && owner.targetGraphic == materialPlate ? materialPlate : owner.GetComponent<Image>();
            if (surface == null || surface.sprite == null) return;
            var maskObject = new GameObject("Auto26Sheen", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskObject.transform.SetParent(surface.transform, false); sheenRoot = maskObject.GetComponent<RectTransform>();
            sheenRoot.anchorMin = Vector2.zero; sheenRoot.anchorMax = Vector2.one;
            sheenRoot.offsetMin = sheenRoot.offsetMax = Vector2.zero;
            Image clip = maskObject.GetComponent<Image>(); clip.sprite = surface.sprite; clip.type = Image.Type.Sliced;
            clip.raycastTarget = false; maskObject.GetComponent<Mask>().showMaskGraphic = false;
            sheenTexture = new Texture2D(32, 1, TextureFormat.RGBA32, false);
            sheenTexture.name = "Auto26SheenGradient"; sheenTexture.wrapMode = TextureWrapMode.Clamp; sheenTexture.filterMode = FilterMode.Bilinear;
            var pixels = new Color[32];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(1, 1, 1, Mathf.Pow(Mathf.Sin(i * Mathf.PI / 31), 2));
            sheenTexture.SetPixels(pixels); sheenTexture.Apply();
            sheenSprite = Sprite.Create(sheenTexture, new Rect(0, 0, 32, 1), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            var bandObject = new GameObject("Band", typeof(RectTransform), typeof(Image)); bandObject.transform.SetParent(sheenRoot, false);
            sheenBand = bandObject.GetComponent<RectTransform>(); sheenImage = bandObject.GetComponent<Image>();
            sheenImage.sprite = sheenSprite; sheenImage.raycastTarget = false;
            sheenBand.localRotation = Quaternion.Euler(0, 0, -20);
        }

        private void PlaceSheenOnCurrentSurface()
        {
            if (sheenRoot == null || owner == null) return;
            Image surface = materialBound && materialPlate != null && owner.targetGraphic == materialPlate ? materialPlate : owner.GetComponent<Image>();
            if (surface == null) return;
            sheenRoot.SetParent(surface.transform, false);
            sheenRoot.anchorMin = Vector2.zero; sheenRoot.anchorMax = Vector2.one;
            sheenRoot.offsetMin = sheenRoot.offsetMax = Vector2.zero;
            sheenRoot.GetComponent<Image>().sprite = surface.sprite;
        }

        private void UpdateSheen(bool pressed)
        {
            float stagger = Mathf.Abs(gameObject.name.GetHashCode() % 7) * .7f;
            float phase = Mathf.Repeat(Time.unscaledTime - stagger, 9);
            bool sweep = primary && !pressed && phase < 1.15f;
            if (!sweep) { if (sheenRoot != null) sheenRoot.gameObject.SetActive(false); return; }
            if (sheenRoot == null) CreateSheen();
            if (sheenRoot == null || sheenBand == null || sheenImage == null) return;
            sheenRoot.gameObject.SetActive(true);
            RectTransform surface = (RectTransform)sheenRoot.parent;
            float progress = phase / 1.15f, width = surface.rect.width;
            sheenBand.sizeDelta = new Vector2(width * .12f, surface.rect.height * 3);
            sheenBand.anchoredPosition = new Vector2(Mathf.Lerp(-width * .7f, width * .7f, progress), 0);
            sheenImage.color = new Color(1, 1, 1, .13f * Mathf.Sin(progress * Mathf.PI));
        }

        private void Restore()
        {
            for (int i = 0; i < visuals.Count; i++) if (visuals[i] != null)
            {
                visuals[i].localScale = originalScales[i];
                Vector2 current = visuals[i].anchoredPosition;
                if (current.Equals(lastPositions[i])) visuals[i].anchoredPosition = layoutPositions[i];
            }
            visuals.Clear(); originalScales.Clear(); lastPositions.Clear(); layoutPositions.Clear();
        }
        private void ResetVisuals()
        {
            down = hover = previousPressed = false; submitUntil = 0; amount = hoverAmount = transitionFrom = transitionTime = 0; Restore();
            if (sheenRoot != null) sheenRoot.gameObject.SetActive(false);
        }
        private void OnDisable() => RestoreMaterialPlate(false);
        private void OnApplicationFocus(bool hasFocus) { focused = hasFocus; if (!hasFocus) ResetVisuals(); }
        private void OnApplicationPause(bool isPaused) { paused = isPaused; if (isPaused) ResetVisuals(); }
        private void OnDestroy()
        {
            RestoreMaterialPlate(true);
            if (sheenSprite != null) Destroy(sheenSprite);
            if (sheenTexture != null) Destroy(sheenTexture);
        }
    }
}
