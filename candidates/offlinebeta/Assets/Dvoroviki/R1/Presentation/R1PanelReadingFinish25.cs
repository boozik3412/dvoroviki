#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private RectTransform? readingFooter25, readingPager25;
        private Text? readingBody25;
        private float? readingScrollRestore29;
        private Button? readingDecrease29, readingIncrease29;
        private RectTransform? readingToolbar31;

        private void ResetReadingFinish25()
        {
            if (readingFooter25 != null)
            { readingFooter25.gameObject.SetActive(false); Destroy(readingFooter25.gameObject); }
            readingFooter25 = readingPager25 = null; readingBody25 = null; readingScrollRestore29 = null;
            readingDecrease29 = readingIncrease29 = null;
            if (readingToolbar31 != null) { readingToolbar31.gameObject.SetActive(false); Destroy(readingToolbar31.gameObject); }
            readingToolbar31 = null;
        }

        private void PrepareReadingFinish25()
        {
            if (page != "story-page" || content == null || safeRoot == null || readingFooter25 != null) return;
            Transform bodyNode = content.Find("ReadingStoryBody20");
            Transform next = content.Find("StoryNext"), catalogueButton = content.Find("ReadingCatalogue");
            if (bodyNode == null || next == null || catalogueButton == null || !bodyNode.TryGetComponent<Text>(out Text body)) return;
            readingBody25 = body;
            // Keep the exact original story text and the native Text ILayoutElement. No cached height on the body.
            RectTransform paper = Rect("ReadingPaper25", content);
            paper.SetSiblingIndex(bodyNode.GetSiblingIndex());
            var paperLayout = paper.gameObject.AddComponent<VerticalLayoutGroup>();
            paperLayout.padding = new RectOffset(0, 0, 12, 18); paperLayout.spacing = 18;
            paperLayout.childControlWidth = paperLayout.childControlHeight = true;
            paperLayout.childForceExpandWidth = true; paperLayout.childForceExpandHeight = false;
            bodyNode.SetParent(paper, false);
            Transform controls = content.Find("ReadingSizeControls29");
            if (controls != null)
            {
                readingToolbar31 = (RectTransform)controls; controls.SetParent(safeRoot, false);
                Image rule = Image("ReadingRule31", readingToolbar31, BookGold28); rule.raycastTarget = false;
                rule.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                rule.rectTransform.anchorMin = Vector2.zero; rule.rectTransform.anchorMax = new Vector2(1, 0);
                rule.rectTransform.pivot = new Vector2(.5f, 1); rule.rectTransform.anchoredPosition = new Vector2(0, -8);
                rule.rectTransform.sizeDelta = new Vector2(0, 1);
            }
            body.font = BookFontForText28("Lora-400", body.text); body.fontStyle = FontStyle.Normal;
            body.color = ContentInk25; body.lineSpacing = 1.55f;
            body.fontSize = Mathf.RoundToInt(18 * readingTextPercent20 / 100f * scale);
            body.alignment = TextAnchor.UpperLeft;

            if (story != null && story.Id == "STORY-001" && storyPage == 0)
            {
                Sprite sprite = Resources.Load<Sprite>("UiPolish28/book/book-bridge");
                if (sprite != null)
                {
                    Image art = Image("BookFrontispiece28", paper, Color.white); art.sprite = sprite; art.preserveAspect = true; art.raycastTarget = false;
                    art.transform.SetAsFirstSibling(); art.gameObject.AddComponent<LayoutElement>().preferredHeight = scale > 1.25f ? 64 : 80;
                }
            }
            readingFooter25 = Rect("ReadingFooter25", safeRoot);
            var footerLayout = readingFooter25.gameObject.AddComponent<VerticalLayoutGroup>();
            footerLayout.padding = new RectOffset(16, 16, 8, 8); footerLayout.spacing = 8;
            footerLayout.childControlWidth = footerLayout.childControlHeight = true;
            footerLayout.childForceExpandWidth = true; footerLayout.childForceExpandHeight = false;
            readingPager25 = Rect("ReadingPager25", readingFooter25);
            var pagerLayout = readingPager25.gameObject.AddComponent<HorizontalLayoutGroup>();
            pagerLayout.spacing = 8; pagerLayout.childControlWidth = pagerLayout.childControlHeight = true;
            pagerLayout.childForceExpandWidth = true; pagerLayout.childForceExpandHeight = false;
            Transform previous = content.Find("StoryPrevious");
            if (previous != null)
            { previous.Find("Label").GetComponent<Text>().text = "Назад"; AttachReadingButton25(previous, readingPager25); }
            AttachReadingButton25(next, readingPager25);
            catalogueButton.SetParent(readingFooter25, false);
            catalogueButton.Find("Label").GetComponent<Text>().text = "К историям";
            // Original Button objects, IDs, listeners, view guards and visibleButtons order remain intact.
        }

        private static void AttachReadingButton25(Transform button, Transform parent)
        {
            button.SetParent(parent, false);
            LayoutElement element = button.GetComponent<LayoutElement>();
            element.minWidth = 0; element.preferredWidth = 1; element.flexibleWidth = 1;
        }

        private bool FitReadingFinish25()
        {
            if (page != "story-page" || readingFooter25 == null || readingPager25 == null || scroll == null) return false;
            if (readingBody25 != null) readingBody25.fontSize = Mathf.RoundToInt(18 * readingTextPercent20 / 100f * scale);
            if (readingDecrease29 != null) readingDecrease29.interactable = !busy && readingPreferencesWritable20 && readingTextPercent20 > 78;
            if (readingIncrease29 != null) readingIncrease29.interactable = !busy && readingPreferencesWritable20 && readingTextPercent20 < 150;
            Transform? controls = readingToolbar31 != null ? readingToolbar31 : content!.Find("ReadingSizeControls29");
            if (controls != null)
            {
                Canvas.ForceUpdateCanvases(); float controlsHeight = scale > 1.25f ? 68 : 52;
                foreach (Button button in controls.GetComponentsInChildren<Button>(false))
                {
                    StyleBookButton28(button);
                    FitContentElement25(button.GetComponent<LayoutElement>(), button.transform.Find("Label").GetComponent<Text>(), controlsHeight, 20);
                    controlsHeight = Mathf.Max(controlsHeight, button.GetComponent<LayoutElement>().preferredHeight);
                }
                Transform status = controls.Find("ReadingSizeStatus29");
                if (status != null)
                {
                    Text label = status.GetComponent<Text>();
                    FitContentElement25(status.GetComponent<LayoutElement>(), label, 32 * scale, 8);
                    controlsHeight = Mathf.Max(controlsHeight, status.GetComponent<LayoutElement>().preferredHeight);
                }
                controls.GetComponent<LayoutElement>().preferredHeight = controlsHeight;
            }
            // Set the final safe-area width before measuring the two existing pager labels.
            readingFooter25.anchorMin = Vector2.zero; readingFooter25.anchorMax = new Vector2(1, 0);
            readingFooter25.pivot = new Vector2(.5f, 0);
            readingFooter25.sizeDelta = new Vector2(0, readingFooter25.sizeDelta.y);
            Canvas.ForceUpdateCanvases();
            float floor = scale > 1.25f ? 68 : 52;
            foreach (Button button in readingFooter25.GetComponentsInChildren<Button>(false))
            {
                StyleBookButton28(button);
                Text label = button.transform.Find("Label").GetComponent<Text>();
                label.fontSize = Mathf.RoundToInt(15 * scale);
                FitContentElement25(button.GetComponent<LayoutElement>(), label, floor, 24);
            }
            Canvas.ForceUpdateCanvases();
            float height = Mathf.Ceil(LayoutUtility.GetPreferredHeight(readingFooter25));
            float noticeHeight = notice != null && !string.IsNullOrEmpty(notice.text) ? notice.rectTransform.rect.height : 0;
            float bottom = noticeHeight + 8;
            bool changed = Mathf.Abs(readingFooter25.rect.height - height) > .1f ||
                Mathf.Abs(scroll.viewport.offsetMin.y - (bottom + height + 8)) > .1f;
            readingFooter25.anchoredPosition = new Vector2(0, bottom);
            readingFooter25.sizeDelta = new Vector2(0, height);
            Vector2 minimum = scroll.viewport.offsetMin; minimum.y = bottom + height + 8; scroll.viewport.offsetMin = minimum;
            return changed;
        }
    }
}
