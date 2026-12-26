using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Client
{
    /// <summary>Explicitly temporary geometric stand-in, not accepted character art.</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class TemporaryImpulseSilhouette : MonoBehaviour
    {
        private void Awake()
        {
            if (transform.Find("TemporaryBody") != null) return;
            Piece("TemporaryBody", new Vector2(0.5f, 0.40f), new Vector2(0.44f, 0.40f), new Color(0.18f, 0.22f, 0.27f));
            Piece("TemporaryHead", new Vector2(0.5f, 0.76f), new Vector2(0.39f, 0.31f), new Color(0.25f, 0.29f, 0.35f));
            Piece("TemporaryEarLeft", new Vector2(0.27f, 0.94f), new Vector2(0.16f, 0.18f), new Color(0.25f, 0.29f, 0.35f));
            Piece("TemporaryEarRight", new Vector2(0.73f, 0.94f), new Vector2(0.16f, 0.18f), new Color(0.25f, 0.29f, 0.35f));
            Piece("TemporaryEyeLeft", new Vector2(0.42f, 0.77f), new Vector2(0.045f, 0.04f), Color.white);
            Piece("TemporaryEyeRight", new Vector2(0.58f, 0.77f), new Vector2(0.045f, 0.04f), Color.white);
            var labelObject = new GameObject("TemporaryDisclosure", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(transform, false);
            var labelRect = (RectTransform)labelObject.transform;
            labelRect.anchorMin = new Vector2(0f, 0f); labelRect.anchorMax = new Vector2(1f, 0.16f);
            labelRect.offsetMin = Vector2.zero; labelRect.offsetMax = Vector2.zero;
            Text label = labelObject.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 10; label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white; label.text = "INTERNAL / TEMPORARY";
            label.raycastTarget = false;
        }

        private void Piece(string name, Vector2 center, Vector2 size, Color color)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Image));
            child.transform.SetParent(transform, false);
            var rect = (RectTransform)child.transform;
            rect.anchorMin = center - size / 2f; rect.anchorMax = center + size / 2f;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            Image image = child.GetComponent<Image>(); image.color = color; image.raycastTarget = false;
        }
    }
}
