#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.StoriesPuzzles.Client
{
    /// <summary>Presentation-only copies of the owner's prototype reference. No game state.</summary>
    public static class UiMvpVisual
    {
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        public static readonly Color Ink = new Color32(36, 52, 74, 255);
        public static readonly Color Paper = new Color32(255, 245, 229, 255);

        public static Sprite? Sprite(string name)
        {
            if (sprites.TryGetValue(name, out Sprite sprite)) return sprite;
            Texture2D texture = Resources.Load<Texture2D>("UiMvpPrototype/" + name);
            if (texture == null) return null;
            Rect rect = new Rect(0, 0, texture.width, texture.height);
            // Match reference-theme.css: the central 1/2.2 of the supplied surface.
            if (name.StartsWith("skin-", System.StringComparison.Ordinal))
                rect = new Rect(texture.width * (1f - 1f / 2.2f) / 2f, 0, texture.width / 2.2f, texture.height);
            sprite = UnityEngine.Sprite.Create(texture, rect, new Vector2(.5f, .5f), 100);
            sprites.Add(name, sprite);
            return sprite;
        }

        public static void Surface(Image image, string name = "skin-blue")
        {
            Sprite? skin = Sprite(name);
            if (skin == null) return; // Historical scenes without this optional asset stay usable.
            image.sprite = skin;
            image.color = Color.white;
        }

        public static Image Icon(Transform parent, string name, Vector2 size)
        {
            var child = new GameObject("Reference-" + name, typeof(RectTransform), typeof(Image));
            child.transform.SetParent(parent, false);
            Image image = child.GetComponent<Image>();
            image.sprite = Sprite(name); image.preserveAspect = true; image.raycastTarget = false;
            image.rectTransform.sizeDelta = size;
            return image;
        }
    }
}
