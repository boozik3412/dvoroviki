#nullable enable
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private bool reference24Pending;

        private void QueueReference24Presentation() => reference24Pending = true;

        private void LateUpdate()
        {
            if (!IsOpen) return;
            bool changedContent = ContentFinish25FeedbackChanged();
            Text? savedCaption = autoStyle && page == "auto-local-draft20" && auto28Footer != null ?
                auto28Footer.Find("Draft20Save/Label")?.GetComponent<Text>() : null;
            bool changedSaveCaption = savedCaption != null && savedCaption.text != Auto31DraftSaveCaption;
            bool changedCounterWidth = false;
            if (RobotFocus32 && auto32BudgetValue != null && auto32ModuleValue != null)
            {
                LayoutElement budgetSize = auto32BudgetValue.GetComponent<LayoutElement>(), moduleSize = auto32ModuleValue.GetComponent<LayoutElement>();
                float budgetWidth = Mathf.Ceil(auto32BudgetValue.preferredWidth), moduleWidth = Mathf.Ceil(auto32ModuleValue.preferredWidth);
                changedCounterWidth = budgetSize.minWidth < budgetWidth || budgetSize.preferredWidth < budgetWidth ||
                    moduleSize.minWidth < moduleWidth || moduleSize.preferredWidth < moduleWidth;
            }
            if (!reference24Pending && !changedContent && !changedSaveCaption && !changedCounterWidth) return;
            reference24Pending = false;
            ApplyReference24Presentation();
            if (autoStyle) ApplyAutomaticsFinish26();
            if (ContentPage25) ApplyContentFinish25Presentation();
            Canvas.ForceUpdateCanvases();
            if (FitReference24PresentationText()) Canvas.ForceUpdateCanvases();
            // Help was synchronously revealed before Book's font/header/native-height reflow.
            // Reveal the same actual outcome again after the final composition, without changing text or puzzle state.
            if (changedContent && page == "puzzle" && contentNotice != null && !string.IsNullOrEmpty(contentNotice.text))
                RevealPuzzleHelp21();
            if (readingScrollRestore29.HasValue && scroll != null)
            { scroll.verticalNormalizedPosition = readingScrollRestore29.Value; readingScrollRestore29 = null; }
        }

        private bool FitReference24Save()
        {
            if (content == null) return false;
            foreach (Transform child in content)
            {
                if (!child.gameObject.activeSelf || child.name != "Draft20Save") continue;
                Text label = child.Find("Label").GetComponent<Text>();
                LayoutElement element = child.GetComponent<LayoutElement>();
                if (label == null || element == null || label.rectTransform.rect.width <= 0) return false;
                // Use the final actual label, including AutoPrimary's Bold, allocated wrap width and DPI.
                // The generic earlier Measure uses Normal and is not the Save feedback's live geometry.
                float padding = Mathf.Max(0, label.rectTransform.offsetMin.y - label.rectTransform.offsetMax.y);
                float required = Mathf.Max(element.minHeight, Mathf.Ceil(label.preferredHeight + padding + 4));
                if (element.preferredHeight >= required) return false;
                element.preferredHeight = required;
                return true;
            }
            return false;
        }

        private void ApplyReference24Presentation()
        {
            if (canvas == null || content == null) return;
            // Run once after the synchronous page composition, including SetAutomaticsStyle.
            // Keep font sizes, callbacks and state. Only the measured Save height is fitted separately.
            foreach (Image image in canvas.GetComponentsInChildren<Image>(false))
            {
                string name = image.name;
                if (name == "Background" || name == "Viewport") continue;
                Button button = image.GetComponent<Button>();
                if (button != null)
                {
                    // Puzzle cells and game boards retain their own semantic colors and geometry.
                    if (name.StartsWith("Cell", StringComparison.Ordinal)) continue;
                    string? skin = Reference24Surface(image.color, autoStyle, true);
                    if (skin != null && page == "auto-local-draft20")
                    {
                        const string modulePrefix = "Draft20Module-";
                        string[]? modules = draft20Blueprint?.modules;
                        if (name.StartsWith(modulePrefix, StringComparison.Ordinal) && modules != null &&
                            Array.IndexOf(modules, name.Substring(modulePrefix.Length)) >= 0)
                            skin = "ivory-selected";
                        if (name.StartsWith("Draft20Card-", StringComparison.Ordinal)) skin = "ivory-panel";
                        if (name == "Draft20Save" && draft21ExplicitSaveResult != Draft21ExplicitSaveResult.None)
                        {
                            bool saved = draft21ExplicitSaveResult == Draft21ExplicitSaveResult.Saved;
                            skin = saved ? "ivory-success" : "ivory-error";
                            Text label = button.GetComponentInChildren<Text>(true);
                            if (label != null) label.color = saved ? new Color32(39, 75, 50, 255) : new Color32(112, 46, 37, 255);
                        }
                    }
                    if (skin != null)
                    {
                        if (autoStyle) Auto26ButtonSurface(button, skin);
                        else UIReference24Visuals.ButtonSurface(button, skin);
                        bool mandatory = name == "Draft20Module-move" || name == "Draft20Module-impulse" ||
                            name == "AutoModule-move" || name == "AutoModule-impulse";
                        if (mandatory && skin == "ivory-selected")
                        {
                            // An installed required module is readable, while its existing edit guard stays disabled.
                            ColorBlock colors = button.colors; colors.disabledColor = Color.white; colors.fadeDuration = 0; button.colors = colors;
                        }
                    }
                    if (name.StartsWith("Draft20Module-", StringComparison.Ordinal) || name.StartsWith("AutoModule-", StringComparison.Ordinal))
                        UIReference24ModuleIcon.Attach(button, name.Substring(name.IndexOf('-') + 1));
                    continue;
                }
                bool panel = name == "AutomaticsBudget" || name == "AutomaticsStatus" ||
                    name == "AutomaticsLive3DFrame" || name == "AutomaticsResult" || name == "AutoReceipt" ||
                    name.StartsWith("AutoCard", StringComparison.Ordinal) || name == "Seat0" || name == "Seat1" ||
                    name == "Team0" || name == "Team1";
                if (!panel) continue; // Leave tracks, fills, module drawings, inputs and board markers alone.
                string? panelSkin = name == "AutomaticsLive3DFrame" ? "navy-panel" :
                    Reference24Surface(image.color, autoStyle, false);
                if (panelSkin != null)
                {
                    if (autoStyle) Auto26Surface(image, panelSkin);
                    else UIReference24Visuals.Surface(image, panelSkin);
                }
            }
        }

        private static string? Reference24Surface(Color color, bool workshop, bool button)
        {
            // Map only known presentation colors. Unknown/error/selection semantics remain intact.
            Color32 value = color;
            if (value.r == 25 && value.g == 66 && value.b == 112) return "navy-button";
            if (!workshop) return null;
            if (value.r == 34 && value.g == 91 && value.b == 218) return "cobalt-primary";
            if (value.r == 217 && value.g == 232 && value.b == 255) return "ivory-selected";
            if (value.r == 255 && value.g == 224 && value.b == 209) return "ivory-error";
            if (value.r == 232 && value.g == 240 && value.b == 216) return "ivory-success";
            if (value.r == 247 && value.g == 238 && value.b == 220) return button ? "ivory-button" : "ivory-panel";
            return null;
        }
    }
}
