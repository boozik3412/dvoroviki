#nullable enable
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed class CareNeedMeter : MonoBehaviour
    {
        private Text? title, valueText;
        private Image? fill;
        public void Bind(string caption, long? actualValue, bool current, Font font, float scale, Color color)
        {
            if (title == null)
            {
                title = TextChild("NeedName", font);
                valueText = TextChild("NeedValue", font);
                Image track = ImageChild("NeedTrack", transform, new Color32(12, 33, 63, 255));
                Top(track.rectTransform, 12, 72, 12, scale);
                fill = ImageChild("NeedFill", track.transform, color);
                fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            }
            bool known = actualValue.HasValue && actualValue.Value >= 0 && actualValue.Value <= 100;
            title.text = caption; title.fontSize = Mathf.RoundToInt(18 * scale);
            valueText!.text = known ? actualValue!.Value + " / 100" + (current ? "" : " · ранее") : "— · нет данных";
            valueText.fontSize = Mathf.RoundToInt(14 * scale);
            Top(title.rectTransform, 12, 8, 30, scale); Top(valueText.rectTransform, 12, 40, 28, scale);
            Top((RectTransform)fill!.transform.parent, 12, 78, 12, scale);
            fill.enabled = known; fill.color = current ? color : new Color(color.r, color.g, color.b, .45f);
            // Unknown/out-of-range is not clamped into an invented empty/full need.
            fill.rectTransform.anchorMax = new Vector2(known ? actualValue!.Value / 100f : 0, 1);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            var layout = GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 104 * scale;
        }
        private Text TextChild(string name, Font font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(transform, false);
            Text text = go.GetComponent<Text>(); text.font = font; text.color = new Color32(244, 248, 255, 255);
            text.alignment = TextAnchor.UpperLeft; text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Wrap;
            return text;
        }
        private static Image ImageChild(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>(); image.color = color; image.raycastTarget = false; return image;
        }
        private static void Top(RectTransform rect, float inset, float y, float height, float scale)
        {
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = new Vector2(1, 1); rect.pivot = new Vector2(.5f, 1);
            rect.anchoredPosition = new Vector2(0, -y * scale); rect.sizeDelta = new Vector2(-2 * inset * scale, height * scale);
        }
    }
}
