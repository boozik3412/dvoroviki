using Dvoroviki.ChalkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public sealed class ChalkDuelCellView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Text label;
        [SerializeField] private Image background;
        [SerializeField] private Outline outline;
        [SerializeField] private int row;
        [SerializeField] private int column;
        private ChalkDuelPresenter presenter;

        public Button Button => button;
        public Text Label => label;
        public int Row => row;
        public int Column => column;
        public bool IsSelected { get; private set; }
        public bool IsWinning { get; private set; }
        public float TouchSize
        {
            get
            {
                RectTransform rect = (RectTransform)transform;
                float width = rect.rect.width > 0f ? rect.rect.width : rect.sizeDelta.x;
                float height = rect.rect.height > 0f ? rect.rect.height : rect.sizeDelta.y;
                return Mathf.Min(width, height);
            }
        }

        public void ConfigureReferences(Button valueButton, Text valueLabel, Image valueBackground, Outline valueOutline)
        {
            button = valueButton;
            label = valueLabel;
            background = valueBackground;
            outline = valueOutline;
        }

        public void Bind(ChalkDuelPresenter valuePresenter, int valueRow, int valueColumn)
        {
            presenter = valuePresenter;
            row = valueRow;
            column = valueColumn;
            button.onClick.RemoveListener(HandlePress);
            button.onClick.AddListener(HandlePress);
        }

        public void Render(Mark mark, bool selected, bool winning)
        {
            IsSelected = selected;
            IsWinning = winning;
            label.text = mark == Mark.Empty ? string.Empty : mark.ToString();
            label.color = mark == Mark.X
                ? new Color(0.35f, 0.78f, 1f)
                : mark == Mark.O
                    ? new Color(1f, 0.62f, 0.25f)
                    : Color.white;
            background.color = winning
                ? new Color(0.18f, 0.58f, 0.30f, 1f)
                : mark == Mark.Empty
                    ? new Color(0.12f, 0.18f, 0.28f, 1f)
                    : new Color(0.10f, 0.14f, 0.22f, 1f);
            outline.enabled = selected || winning;
            outline.effectColor = winning
                ? new Color(0.42f, 1f, 0.52f, 1f)
                : new Color(1f, 0.82f, 0.24f, 1f);
            outline.effectDistance = selected ? new Vector2(3f, -3f) : new Vector2(2f, -2f);
            button.interactable = true;
        }

        private void HandlePress()
        {
            if (presenter != null) presenter.SelectCell(row, column);
        }
    }
}
