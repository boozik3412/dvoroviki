#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private sealed class ProgramCard07Text
        {
            public string Rendered = string.Empty;
            public string Condition = string.Empty, Action = string.Empty, Details = string.Empty;
            public float Scale = -1;
        }

        // Presentation strings only, never a second blueprint or a source of game decisions.
        private readonly Dictionary<Text, ProgramCard07Text> programCard07Text = new Dictionary<Text, ProgramCard07Text>();

        private bool FitReference24PresentationText()
        {
            bool cardsChanged = FitProgramCards07();
            bool autoChanged = FitAutomaticsFinish26();
            bool contentChanged = FitContentFinish25();
            bool readingChanged = FitReadingFinish25();
            bool saveChanged = FitReference24Save();
            return cardsChanged || autoChanged || contentChanged || readingChanged || saveChanged;
        }

        private bool FitProgramCards07()
        {
            if (content == null) return false;
            var stale = new List<Text>();
            foreach (Text old in programCard07Text.Keys)
                if (old == null || !old.gameObject.activeInHierarchy) stale.Add(old);
            foreach (Text old in stale) programCard07Text.Remove(old);
            bool changed = false, allocated = false;
            var rows = new List<Transform>();
            foreach (Transform child in content) rows.Add(child);
            if (RobotFocus32 && auto32CommandGroup != null)
                foreach (Transform child in auto32CommandGroup) rows.Add(child);
            foreach (Transform child in rows)
            {
                if (!child.gameObject.activeSelf || !ProgramCard07Identity(child.name, out int index, out bool localCard)) continue;
                Transform bodyNode = child.Find(localCard ? "Label" : "ProgramCard");
                if (bodyNode == null || !bodyNode.TryGetComponent<Text>(out Text body) || !body.gameObject.activeSelf) continue;
                if (!child.TryGetComponent<LayoutElement>(out LayoutElement element)) continue;
                if (!programCard07Text.TryGetValue(body, out ProgramCard07Text state) || body.text != state.Rendered)
                {
                    if (!TryProgramCard07Text(body.text, index, localCard, out ProgramCard07Text parsed)) continue;
                    state = parsed; programCard07Text[body] = state;
                }
                // Layout also calls this after a viewport resize; settle the parent width first.
                if (!allocated) { Canvas.ForceUpdateCanvases(); allocated = true; }
                if (state.Scale != scale)
                {
                    int conditionSize = Mathf.RoundToInt(11 * scale), actionSize = Mathf.RoundToInt((RobotFocus32 || ArenaProgram29 ? 15 : 17) * scale);
                    state.Rendered = "<size=" + conditionSize.ToString(CultureInfo.InvariantCulture) + ">" + state.Condition + "</size>\n" +
                        "<size=" + actionSize.ToString(CultureInfo.InvariantCulture) + "><b><color=#145AD1>→ " + state.Action + "</color></b></size>";
                    if (state.Details.Length > 0)
                        state.Rendered += "\n<size=" + Mathf.RoundToInt(14 * scale).ToString(CultureInfo.InvariantCulture) + "><color=#973426>" + state.Details + "</color></size>";
                    state.Scale = scale; changed = true;
                }
                body.supportRichText = true; body.text = state.Rendered;
                body.alignment = TextAnchor.UpperLeft; body.horizontalOverflow = HorizontalWrapMode.Wrap;
                body.verticalOverflow = VerticalWrapMode.Overflow;
                float column = RobotFocus32 || ArenaProgram29 ? 28 : 32, left = 12 + column + 10;
                RectTransform textRect = body.rectTransform;
                textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(left, RobotFocus32 || ArenaProgram29 ? 6 : 8); textRect.offsetMax = new Vector2(-12, RobotFocus32 || ArenaProgram29 ? -6 : -8);

                Transform badgeNode = child.Find("ProgramOrderBadge07");
                Image badge;
                if (badgeNode == null) { badge = Image("ProgramOrderBadge07", child, Color.white); changed = true; }
                else if (!badgeNode.TryGetComponent<Image>(out badge)) continue;
                if (RobotFocus32) UIReference24Visuals.Surface(badge, state.Details.Length == 0 ? "cobalt-primary" : "ivory-error");
                else Auto26Surface(badge, state.Details.Length == 0 ? "cobalt-primary" : "ivory-error");
                badge.raycastTarget = false; badge.transform.SetAsFirstSibling();

                Transform numberNode = child.Find(localCard ? "ProgramOrder07" : "Order");
                Text number;
                if (numberNode == null)
                {
                    number = Label("ProgramOrder07", child, (index + 1).ToString(CultureInfo.InvariantCulture), Mathf.RoundToInt(24 * scale));
                    changed = true;
                }
                else if (!numberNode.TryGetComponent<Text>(out number)) continue;
                number.font = BookFont28("Rubik-900"); number.fontSize = Mathf.RoundToInt((RobotFocus32 || ArenaProgram29 ? 20 : 24) * scale); number.fontStyle = FontStyle.Normal;
                number.color = state.Details.Length == 0 ? new Color32(255, 255, 255, 255) : new Color32(151, 52, 38, 255);
                number.alignment = TextAnchor.MiddleCenter; number.raycastTarget = false;
                float numberHeight = Mathf.Ceil(Mathf.Max(RobotFocus32 || ArenaProgram29 ? 28 : 32, number.preferredHeight + 4));
                ProgramCard07Top(number.rectTransform, column, numberHeight);
                ProgramCard07Top(badge.rectTransform, column, numberHeight);

                if (textRect.rect.width <= 0) continue;
                // Measure the live rich-text label at its actual allocated column and Canvas DPI.
                // Includes all original validation/unreachable-card text; nothing is elided.
                float textHeight = body.preferredHeight;
                if (!localCard && child.name.StartsWith("AutoCard", StringComparison.Ordinal))
                {
                    // Replay highlights can switch Normal/Bold without rebuilding this page.
                    // Reserve both measured states while keeping the existing highlight untouched.
                    FontStyle originalStyle = body.fontStyle;
                    body.fontStyle = FontStyle.Normal; textHeight = Mathf.Max(textHeight, body.preferredHeight);
                    body.fontStyle = FontStyle.Bold; textHeight = Mathf.Max(textHeight, body.preferredHeight);
                    body.fontStyle = originalStyle;
                }
                float required = Mathf.Max(Mathf.Max(RobotFocus32 || ArenaProgram29 ? scale > 1.25f ? 60 : 44 : scale > 1.25f ? 84 : 57, element.minHeight),
                    Mathf.Ceil(Mathf.Max(textHeight, numberHeight) + (RobotFocus32 || ArenaProgram29 ? 12 : 16) + 4));
                if (Mathf.Abs(element.preferredHeight - required) > .1f)
                { element.preferredHeight = required; changed = true; }
            }
            return changed;
        }

        private static void ProgramCard07Top(RectTransform rect, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(12, -8); rect.sizeDelta = new Vector2(width, height);
        }

        private static bool ProgramCard07Identity(string name, out int index, out bool localCard)
        {
            localCard = name == "Draft20Card-0" || name == "Draft20Card-1";
            index = name == "Draft20Card-1" || name == "AutoEditCard1" || name == "AutoCard1" ? 1 : 0;
            return localCard || name == "AutoEditCard0" || name == "AutoEditCard1" || name == "AutoCard0" || name == "AutoCard1";
        }

        private static bool TryProgramCard07Text(string raw, int index, bool localCard, out ProgramCard07Text state)
        {
            state = new ProgramCard07Text();
            // Only the current known generated plain caption is split. Unknown/rich input stays as authored.
            if (raw.IndexOf('<') >= 0 || raw.IndexOf('>') >= 0) return false;
            string caption = raw;
            if (localCard)
            {
                string prefix = (index + 1).ToString(CultureInfo.InvariantCulture) + ". ";
                if (!caption.StartsWith(prefix, StringComparison.Ordinal)) return false;
                caption = caption.Substring(prefix.Length);
            }
            int arrow = caption.IndexOf('→');
            if (arrow < 0) return false;
            state.Condition = caption.Substring(0, arrow).TrimEnd(' ', '\r', '\n');
            string tail = caption.Substring(arrow + 1).TrimStart(' ');
            int newline = tail.IndexOf('\n');
            state.Action = newline < 0 ? tail : tail.Substring(0, newline).TrimEnd('\r');
            state.Details = newline < 0 ? string.Empty : tail.Substring(newline + 1);
            return state.Condition.Length > 0 && state.Action.Length > 0;
        }
    }
}
