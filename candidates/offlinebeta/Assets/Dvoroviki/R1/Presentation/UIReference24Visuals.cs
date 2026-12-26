#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>UI24 raster surfaces only. Owns no routes, state, input or save operations.</summary>
    public static class UIReference24Visuals
    {
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private static readonly HashSet<string> missing = new HashSet<string>();

        public static Sprite? Sprite(string name, bool surface = true)
        {
            string path = "UiReference24/" + (surface ? "skins/" : "icons/") + name;
            if (sprites.TryGetValue(path, out Sprite cached) && cached != null) return cached;
            Sprite sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
            {
                if (missing.Add(path)) Debug.LogWarning("UI24_RESOURCE_MISSING " + path);
                return null;
            }
            sprites[path] = sprite;
            return sprite;
        }

        public static bool Surface(Image image, string name)
        {
            Sprite? sprite = Sprite(name);
            if (sprite == null) return false; // A missing optional skin never removes an existing control.
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.preserveAspect = false;
            image.pixelsPerUnitMultiplier = 1;
            image.color = Color.white;
            return true;
        }

        public static void ButtonSurface(Button button, string name)
        {
            Image image = button.GetComponent<Image>();
            if (image == null || !Surface(image, name)) return;
            // Preserve the target Graphic, navigation, listeners and interactable policy.
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(.94f, .98f, 1f, 1f);
            colors.pressedColor = new Color(.65f, .76f, .92f, 1f);
            colors.selectedColor = new Color(.87f, .95f, 1f, 1f);
            colors.disabledColor = new Color(.58f, .62f, .69f, .82f);
            colors.fadeDuration = .08f;
            button.colors = colors;
        }

        public static Image? Icon(Transform parent, string childName, string resource, float size)
        {
            Sprite? sprite = Sprite(resource, false);
            if (sprite == null) return null;
            Transform existing = parent.Find(childName);
            Image image;
            if (existing != null) image = existing.GetComponent<Image>();
            else
            {
                var child = new GameObject(childName, typeof(RectTransform), typeof(Image));
                child.transform.SetParent(parent, false);
                image = child.GetComponent<Image>();
            }
            if (image == null) return null;
            image.sprite = sprite;
            image.color = Color.white;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(size, size);
            return image;
        }
    }
}
