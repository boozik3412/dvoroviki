#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>Public board observation only; never predicts a mark or owns a pending command.</summary>
    public sealed class ChalkBoardObservation
    {
        private object? connection, profile;
        private string matchId = "", key = "";
        private long generation = -1, revision = -1, self = -1;
        private string[] board = Array.Empty<string>();
        private int chosen = -1;
        public int LastConfirmed { get; private set; } = -1;
        public int PendingCell { get; private set; } = -1;
        public void Reset()
        {
            connection = profile = null; matchId = key = ""; generation = revision = self = -1;
            board = Array.Empty<string>(); chosen = LastConfirmed = PendingCell = -1;
        }
        public void Observe(ChalkTurnContext context, int selected)
        {
            MatchSnapshot? state = context.State;
            if (!ChalkTurnView.CurrentRecipient(context) || !ChalkTurnView.ValidBoard(state?.chalk))
            { Reset(); return; }
            string[] cells = state!.chalk!.board;
            bool same = ReferenceEquals(connection, context.Connection) && ReferenceEquals(profile, context.Profile) &&
                matchId == state.match_id && key == context.ProfileKey && self == state.self_seat && generation == context.Generation &&
                revision <= state.revision && board.Length == 25;
            if (!same) { LastConfirmed = PendingCell = chosen = -1; }
            else if (!board.SequenceEqual(cells))
            {
                int changed = -1, count = 0;
                for (int i = 0; i < 25; i++) if (board[i] != cells[i])
                { count++; if (board[i] == "empty" && (cells[i] == "x" || cells[i] == "o")) changed = i; else changed = -1; }
                // A skipped snapshot cannot identify the last move. Never guess from seat or clock.
                LastConfirmed = count == 1 ? changed : -1;
                chosen = PendingCell = -1;
            }
            if (!context.Connected || !context.Fresh) { chosen = PendingCell = -1; }
            else if (context.Pending)
                PendingCell = chosen >= 0 && cells[chosen] == "empty" ? chosen : -1;
            else
            {
                PendingCell = -1;
                chosen = selected >= 0 && selected < 25 && cells[selected] == "empty" ? selected : -1;
            }
            connection = context.Connection; profile = context.Profile; matchId = state.match_id; key = context.ProfileKey;
            generation = context.Generation; revision = state.revision; self = state.self_seat; board = (string[])cells.Clone();
        }
    }

    /// <summary>One responsive Chalk board and its visible cell states; no gameplay input or simulation.</summary>
    public sealed class ChalkBoardPresentation : MonoBehaviour
    {
        private Button[] cells = Array.Empty<Button>();
        private GridLayoutGroup? grid;
        private LayoutElement? height;
        private float textScale = 1, lastWidth = -1;
        public void Configure(Button[] values, float scale)
        {
            cells = values; textScale = scale; grid = GetComponent<GridLayoutGroup>(); height = GetComponent<LayoutElement>();
            Resize();
        }
        private void LateUpdate() { Resize(); }
        private void Resize()
        {
            if (grid == null || height == null) return;
            float width = ((RectTransform)transform).rect.width;
            if (width <= 0 || Math.Abs(width - lastWidth) < .1f) return;
            lastWidth = width;
            float size = Mathf.Max(1, (width - 16) / 5);
            grid.cellSize = new Vector2(size, size); grid.spacing = new Vector2(4, 4);
            height.preferredHeight = size * 5 + 16;
            foreach (Button cell in cells) if (cell != null)
            {
                Text text = cell.GetComponentInChildren<Text>();
                text.fontSize = Mathf.RoundToInt(Mathf.Min(28 * textScale, size * .68f));
            }
        }
        public static void Paint(Button cell, string mark, bool selected, bool pending, bool last, bool winning)
        {
            Image image = cell.GetComponent<Image>();
            Color background = winning ? new Color32(58, 125, 87, 255) :
                selected ? new Color32(224, 174, 73, 255) : pending ? new Color32(99, 85, 128, 255) :
                last ? new Color32(63, 99, 136, 255) : new Color32(25, 55, 83, 255);
            // Disabled occupied cells must remain legible; state never relies on button tint alone.
            image.color = background;
            ColorBlock colors = cell.colors;
            colors.normalColor = colors.selectedColor = Color.white;
            colors.highlightedColor = new Color(.92f, .96f, 1);
            colors.pressedColor = new Color(.8f, .88f, 1);
            colors.disabledColor = Color.white; cell.colors = colors;
            Text text = cell.GetComponentInChildren<Text>();
            text.text = mark == "empty" ? selected ? "✓" : pending ? "…" : "·" : ChalkTurnView.CellCaption(mark);
            text.fontStyle = mark == "empty" ? FontStyle.Normal : FontStyle.Bold;
            text.color = selected ? new Color32(21, 33, 51, 255) : Color.white;
            Transform border = cell.transform.Find("ConfirmedBorder");
            if (border != null) border.gameObject.SetActive(last && mark != "empty");
        }
    }
}
