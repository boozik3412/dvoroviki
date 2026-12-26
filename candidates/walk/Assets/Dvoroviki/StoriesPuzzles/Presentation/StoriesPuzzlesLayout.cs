#nullable enable
using System;
using UnityEngine;

namespace Dvoroviki.StoriesPuzzles.Client
{
    /// <summary>Small local overlay layout; top-left logical coordinates, not a new shared UI framework.</summary>
    public sealed class StoriesPuzzlesLayout
    {
        public StoriesPuzzlesLayout(int width, int height, Rect safeArea, float textScale)
        {
            if (width <= 0 || height <= 0 || textScale < 1f || textScale > 1.5f ||
                float.IsNaN(textScale)) throw new ArgumentOutOfRangeException(nameof(width));
            Width = width; Height = height; SafeArea = safeArea; TextScale = textScale;
            Panel = new Rect(safeArea.x + 8f, safeArea.y + 8f,
                safeArea.width - 16f, safeArea.height - 16f);
        }

        public int Width { get; }
        public int Height { get; }
        public Rect SafeArea { get; }
        public float TextScale { get; }
        public Rect Panel { get; }
        public bool Fits => SafeArea.xMin >= 0f && SafeArea.yMin >= 0f &&
            SafeArea.xMax <= Width && SafeArea.yMax <= Height &&
            Panel.width >= 288f && Panel.height >= 500f;
        public Rect Header => new Rect(Panel.x + 8f, Panel.y + 8f, Panel.width - 76f, TextScale > 1.25f ? 80f : 52f);
        public Rect Close => new Rect(Panel.xMax - 60f, Panel.y + 8f, 52f, 52f);
        public Rect Footer => new Rect(Panel.x + 8f, Panel.yMax - (TextScale > 1.25f ? 96f : 64f), Panel.width - 16f, TextScale > 1.25f ? 88f : 56f);
        public Rect FooterHalf(int index)
        {
            if (index < 0 || index > 1) throw new ArgumentOutOfRangeException(nameof(index));
            float width = (Footer.width - 6f) / 2f;
            return new Rect(Footer.x + index * (width + 6f), Footer.y, width, Footer.height);
        }
        public Rect StoryBody => new Rect(Panel.x + 8f, Header.yMax + 8f,
            Panel.width - 16f, Footer.y - Header.yMax - 16f);
        public Rect Prompt => new Rect(Panel.x + 8f, Panel.y + 68f, Panel.width - 16f, 50f);
        public Rect FactualOption(int index)
        {
            if (index < 0 || index > 2) throw new ArgumentOutOfRangeException(nameof(index));
            float height = TextScale > 1.25f ? 96f : 64f;
            return new Rect(Panel.x + 8f, Panel.y + 124f + index * (height + 6f),
                Panel.width - 16f, height);
        }
        public Rect Explanation
        {
            get
            {
                Rect last = FactualOption(2);
                float top = last.yMax + 8f;
                return new Rect(Panel.x + 8f, top, Panel.width - 16f,
                    Mathf.Max(48f, Footer.y - top - 8f));
            }
        }
        public Rect PersonalPrompt => new Rect(Panel.x + 8f, Panel.y + 82f, Panel.width - 16f, 80f);
        public Rect PersonalInput => new Rect(Panel.x + 8f, Panel.y + 176f, Panel.width - 16f, 60f);
        public Rect PersonalNotice => new Rect(Panel.x + 8f, Panel.y + 250f, Panel.width - 16f, 80f);
        public Rect StoryCatalogButton(int index)
        {
            if (index < 0 || index >= 3) throw new ArgumentOutOfRangeException(nameof(index));
            float top = Panel.y + 78f;
            float height = (Footer.y - top - 24f) / 3f;
            return new Rect(Panel.x + 8f, top + index * (height + 8f),
                Panel.width - 16f, height);
        }
        public Rect CatalogButton(int index)
        {
            if (index < 0 || index >= 6) throw new ArgumentOutOfRangeException(nameof(index));
            float width = (Panel.width - 22f) / 2f;
            float top = Panel.y + 78f;
            float height = (Footer.y - top - 24f) / 3f;
            return new Rect(Panel.x + 8f + (index % 2) * (width + 6f),
                top + (index / 2) * (height + 8f), width, height);
        }
        public Rect PuzzleBoard => new Rect(Panel.x + 8f, Panel.y + 68f, Panel.width - 16f, 190f);
        public Rect PuzzleCommands => new Rect(Panel.x + 8f, Panel.y + 264f, Panel.width - 16f, 50f);
        public Rect CommandButton(int index) => RowButton(index, 4, Panel.y + 320f,
            TextScale > 1.25f ? 64f : 56f);
        public Rect ActionButton(int index) => RowButton(index, 3, Panel.y + 390f,
            TextScale > 1.25f ? 64f : 56f);
        public Rect HelpButton(int index) => RowButton(index, 3, Panel.y + 460f,
            TextScale > 1.25f ? 64f : 56f);
        public Rect PuzzleFeedback => new Rect(Panel.x + 8f, Panel.y + 530f,
            Panel.width - 16f, Mathf.Max(48f, Footer.y - Panel.y - 538f));

        public bool MeetsTouchTargets()
        {
            if (!Fits || Close.width < 48f || Footer.height < 48f) return false;
            for (int i = 0; i < 4; i++)
                if (CommandButton(i).width < 48f || CommandButton(i).height < 48f)
                    return false;
            for (int i = 0; i < 3; i++)
                if (FactualOption(i).height < 48f || ActionButton(i).width < 48f ||
                    HelpButton(i).width < 48f || StoryCatalogButton(i).height < 48f ||
                    StoryCatalogButton(i).yMax > Footer.y) return false;
            for (int i = 0; i < 6; i++)
                if (CatalogButton(i).width < 48f || CatalogButton(i).height < 48f ||
                    CatalogButton(i).yMax > Footer.y) return false;
            return PuzzleFeedback.yMax <= Footer.y && Explanation.yMax <= Footer.y;
        }

        private Rect RowButton(int index, int count, float y, float height)
        {
            if (index < 0 || index >= count) throw new ArgumentOutOfRangeException(nameof(index));
            float width = (Panel.width - 16f - (count - 1) * 6f) / count;
            return new Rect(Panel.x + 8f + index * (width + 6f), y, width, height);
        }
    }
}
