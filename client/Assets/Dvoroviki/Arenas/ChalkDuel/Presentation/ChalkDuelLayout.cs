using System;
using UnityEngine;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public readonly struct ChalkDuelLayoutMetrics
    {
        public ChalkDuelLayoutMetrics(
            Rect safeRect,
            Rect titleRect,
            Rect modeRect,
            Rect statusRect,
            Rect reactionRect,
            Rect gridRect,
            Rect selectionRect,
            Rect confirmRect,
            Rect resultRect,
            Rect controlsRect,
            float cellSize,
            int bodyFontSize,
            int titleFontSize,
            float textScale,
            bool fits)
        {
            SafeRect = safeRect;
            TitleRect = titleRect;
            ModeRect = modeRect;
            StatusRect = statusRect;
            ReactionRect = reactionRect;
            GridRect = gridRect;
            SelectionRect = selectionRect;
            ConfirmRect = confirmRect;
            ResultRect = resultRect;
            ControlsRect = controlsRect;
            CellSize = cellSize;
            BodyFontSize = bodyFontSize;
            TitleFontSize = titleFontSize;
            TextScale = textScale;
            Fits = fits;
        }

        public Rect SafeRect { get; }
        public Rect TitleRect { get; }
        public Rect ModeRect { get; }
        public Rect StatusRect { get; }
        public Rect ReactionRect { get; }
        public Rect GridRect { get; }
        public Rect SelectionRect { get; }
        public Rect ConfirmRect { get; }
        public Rect ResultRect { get; }
        public Rect ControlsRect { get; }
        public float CellSize { get; }
        public int BodyFontSize { get; }
        public int TitleFontSize { get; }
        public float TextScale { get; }
        public bool Fits { get; }
    }

    public static class ChalkDuelLayout
    {
        public const float ReferenceWidth = 390f;
        public const float MinimumTouchSize = 48f;
        public const int BaseFontSize = 18;
        public const float LargeTextScale = 1.5f;
        public const float CellSpacing = 6f;

        public static ChalkDuelLayoutMetrics Calculate(Vector2 screenSize, Rect safeArea, int boardSize, float textScale)
        {
            if (screenSize.x <= 0f || screenSize.y <= 0f) throw new ArgumentOutOfRangeException(nameof(screenSize));
            if (safeArea.width <= 0f || safeArea.height <= 0f) throw new ArgumentOutOfRangeException(nameof(safeArea));
            if (boardSize != 3 && boardSize != 5) throw new ArgumentOutOfRangeException(nameof(boardSize));

            float widthScale = screenSize.x / ReferenceWidth;
            Rect safe = new Rect(
                safeArea.x / widthScale,
                safeArea.y / widthScale,
                safeArea.width / widthScale,
                safeArea.height / widthScale);
            float scale = Mathf.Clamp(textScale, 1f, LargeTextScale);
            float large = (scale - 1f) / (LargeTextScale - 1f);
            int bodyFontSize = Mathf.Max(BaseFontSize, Mathf.RoundToInt(BaseFontSize * scale));
            int titleFontSize = Mathf.RoundToInt(Mathf.Lerp(24f, 27f, large));

            const float margin = 10f;
            float gap = Mathf.Lerp(4f, 3f, large);
            float titleHeight = Mathf.Lerp(56f, 68f, large);
            float modeHeight = Mathf.Lerp(72f, 94f, large);
            float statusHeight = Mathf.Lerp(44f, 30f, large);
            float reactionHeight = Mathf.Lerp(48f, 64f, large);
            float selectionHeight = Mathf.Lerp(36f, 32f, large);
            const float confirmHeight = 48f;
            float resultHeight = Mathf.Lerp(56f, 62f, large);
            float controlsHeight = Mathf.Lerp(56f, 64f, large);

            float contentWidth = Mathf.Max(MinimumTouchSize, safe.width - margin * 2f);
            float fixedHeight = margin * 2f + titleHeight + modeHeight + statusHeight + reactionHeight +
                selectionHeight + confirmHeight + resultHeight + controlsHeight + gap * 8f;
            float maximumGrid = Mathf.Max(0f, safe.height - fixedHeight);
            float widthCell = (contentWidth - CellSpacing * (boardSize - 1)) / boardSize;
            float heightCell = (maximumGrid - CellSpacing * (boardSize - 1)) / boardSize;
            float availableCellSize = Mathf.Min(96f, widthCell, heightCell);
            float cellSize = Mathf.Max(MinimumTouchSize, availableCellSize);
            float gridSize = cellSize * boardSize + CellSpacing * (boardSize - 1);

            float top = safe.yMax - margin;
            Rect title = TakeTop(ref top, safe.center.x, contentWidth, titleHeight, gap);
            Rect mode = TakeTop(ref top, safe.center.x, contentWidth, modeHeight, gap);
            Rect status = TakeTop(ref top, safe.center.x, contentWidth, statusHeight, gap);
            Rect reaction = TakeTop(ref top, safe.center.x, contentWidth, reactionHeight, gap);
            Rect grid = TakeTop(ref top, safe.center.x, gridSize, gridSize, gap);
            Rect selection = TakeTop(ref top, safe.center.x, contentWidth, selectionHeight, gap);
            Rect confirm = TakeTop(ref top, safe.center.x, contentWidth, confirmHeight, gap);
            Rect result = TakeTop(ref top, safe.center.x, contentWidth, resultHeight, gap);
            Rect controls = TakeTop(ref top, safe.center.x, contentWidth, controlsHeight, 0f);
            bool fits = availableCellSize >= MinimumTouchSize && controls.yMin >= safe.yMin + margin - 0.01f;

            return new ChalkDuelLayoutMetrics(
                safe,
                title,
                mode,
                status,
                reaction,
                grid,
                selection,
                confirm,
                result,
                controls,
                cellSize,
                bodyFontSize,
                titleFontSize,
                scale,
                fits);
        }

        private static Rect TakeTop(ref float top, float centerX, float width, float height, float gap)
        {
            var result = new Rect(centerX - width * 0.5f, top - height, width, height);
            top = result.yMin - gap;
            return result;
        }
    }
}
