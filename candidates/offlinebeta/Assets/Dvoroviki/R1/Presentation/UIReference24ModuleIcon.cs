#nullable enable
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>Reference icon inside existing module space; never changes caption geometry or callbacks.</summary>
    [DisallowMultipleComponent]
    public sealed class UIReference24ModuleIcon : MonoBehaviour
    {
        private Button? owner;
        private RectTransform bounds = null!;
        private Image image = null!;
        private Text? caption;
        private bool existingSlot;
        private Vector2 originalSlotSize;
        private Graphic[] legacy = Array.Empty<Graphic>();
        private bool[] legacyEnabled = Array.Empty<bool>();
        private Vector2 previousBounds = new Vector2(-1, -1);
        private string? previousCaption;
        private int previousFont = -1;

        public static void Attach(Button button, string module)
        {
            if (module != "move" && module != "impulse" && module != "shield" && module != "repair" && module != "dash") return;
            UIReference24ModuleIcon attached = button.GetComponent<UIReference24ModuleIcon>();
            if (attached != null && attached.owner == button && attached.image != null) return;
            Transform slot = button.transform.Find("Icon-" + module);
            Transform parent = slot != null ? slot : button.transform;
            Image? icon = null;
            Sprite sprite = Resources.Load<Sprite>("UiFinish31/modules/" + module) ?? Resources.Load<Sprite>("UiAutomaticsFinish26/modules/" + module);
            if (sprite != null)
            {
                if (icon == null)
                {
                    var node = new GameObject("UI24ModuleIcon", typeof(RectTransform), typeof(Image));
                    node.transform.SetParent(parent, false); icon = node.GetComponent<Image>();
                }
                icon.sprite = sprite; icon.preserveAspect = true; icon.raycastTarget = false;
            }
            else if (module != "dash") icon = UIReference24Visuals.Icon(parent, "UI24ModuleIcon", "auto-" + module, 40);
            if (icon == null) return; // Missing sprite leaves the legacy renderer/caption intact.
            UIReference24ModuleIcon skin = attached != null ? attached : button.gameObject.AddComponent<UIReference24ModuleIcon>();
            skin.owner = button; skin.image = icon; skin.bounds = (RectTransform)parent;
            skin.existingSlot = slot != null;
            if (skin.existingSlot) skin.originalSlotSize = skin.bounds.sizeDelta;
            skin.caption = slot == null ? button.GetComponentInChildren<Text>(true) : null;
            if (skin.existingSlot)
            {
                skin.legacy = parent.GetComponentsInChildren<Graphic>(true);
                skin.legacyEnabled = new bool[skin.legacy.Length];
                for (int i = 0; i < skin.legacy.Length; i++) skin.legacyEnabled[i] = skin.legacy[i].enabled;
            }
            skin.Place();
        }

        private void LateUpdate() => Place();
        // Dimension callbacks may run inside Canvas layout/graphic rebuild. Defer Graphic enable/disable to LateUpdate.
        private void OnRectTransformDimensionsChange() => previousBounds = new Vector2(-1, -1);

        private void Place()
        {
            if (owner == null || image == null) return;
            if (CanvasUpdateRegistry.IsRebuildingLayout() || CanvasUpdateRegistry.IsRebuildingGraphics()) return;
            Vector2 size = bounds.rect.size;
            Text? sizedCaption = caption != null ? caption : owner.transform.Find("ModuleName")?.GetComponent<Text>();
            string? text = sizedCaption != null ? sizedCaption.text : null;
            int font = sizedCaption != null ? sizedCaption.fontSize : 0;
            bool large = font >= 20;
            if (existingSlot)
            {
                Vector2 opticalSlot = large ? new Vector2(56, 56) : originalSlotSize;
                if (bounds.sizeDelta != opticalSlot) bounds.sizeDelta = opticalSlot;
                size = bounds.rect.size;
            }
            if (size == previousBounds && text == previousCaption && font == previousFont) return;
            previousBounds = size; previousCaption = text; previousFont = font;
            bool dedicated = caption != null && caption.alignment == TextAnchor.MiddleLeft && caption.rectTransform.offsetMin.x >= 64;
            float side = existingSlot ? Mathf.Min(large ? 56 : 45, Mathf.Min(size.x, size.y)) : dedicated ? large ? 56 : 45 : 40;
            bool fits = existingSlot ? side >= 36 : dedicated ? size.x >= 120 && size.y >= 64 : caption != null &&
                caption.alignment == TextAnchor.MiddleCenter && caption.preferredWidth + 104 <= size.x && size.y >= 52;
            if (image.enabled != fits) image.enabled = fits;
            RectTransform icon = image.rectTransform;
            icon.anchorMin = icon.anchorMax = new Vector2(existingSlot ? .5f : 0, .5f);
            icon.pivot = new Vector2(existingSlot ? .5f : 0, .5f);
            icon.anchoredPosition = existingSlot ? Vector2.zero : new Vector2(dedicated ? 10 : 8, 0);
            icon.sizeDelta = new Vector2(Mathf.Max(0, (dedicated || existingSlot) && !large ? Mathf.Min(43, side) : side), Mathf.Max(0, side));
            for (int i = 0; i < legacy.Length; i++)
                if (legacy[i] != null && legacy[i] != image && legacy[i].enabled != (!fits && legacyEnabled[i]))
                    legacy[i].enabled = !fits && legacyEnabled[i];
        }

        private void OnDestroy()
        {
            if (existingSlot && bounds != null) bounds.sizeDelta = originalSlotSize;
            for (int i = 0; i < legacy.Length; i++)
                if (legacy[i] != null && legacy[i] != image) legacy[i].enabled = legacyEnabled[i];
            if (image != null) Destroy(image.gameObject); // Only the icon object allocated by Attach, never the existing slot/renderer.
        }
    }
}
