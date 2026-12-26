#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private readonly ChalkBoardObservation chalkBoardObservation = new ChalkBoardObservation();
        private string arenaStage = "";
        private static readonly Color32 ArenaPaper = new Color32(24, 53, 82, 255),
            ArenaAccent = new Color32(93, 196, 234, 255), ArenaGold = new Color32(240, 190, 92, 255);

        private void ArenaBegin(string title, string stage, string route)
        {
            bool reset = page != route || arenaStage != stage;
            arenaStage = stage; page = route; Begin(title, reset);
        }
        private RectTransform ArenaCard(string name)
        {
            Image image = Image(name, content!, ArenaPaper); image.raycastTarget = false;
            var group = image.gameObject.AddComponent<VerticalLayoutGroup>();
            group.padding = new RectOffset(12, 12, 10, 10); group.spacing = 6;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = true; group.childForceExpandHeight = false;
            return image.rectTransform;
        }
        private Text ArenaText(string name, Transform parent, string value, int size, bool bold = false)
        {
            Text text = Label(name, parent, value, Mathf.RoundToInt(size * scale));
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.gameObject.AddComponent<LayoutElement>().minHeight = (size + 8) * scale;
            return text;
        }
        private RectTransform ArenaRow(string name, Transform parent)
        {
            RectTransform row = Rect(name, parent);
            var group = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            group.spacing = 8; group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = true; group.childForceExpandHeight = false;
            return row;
        }
        private Button ArenaRowButton(string name, Transform parent, string caption, Action action, bool localReplay = false)
        {
            Button button = MakeButton(name, parent, caption, action, localReplay);
            var item = button.gameObject.AddComponent<LayoutElement>();
            item.minHeight = item.preferredHeight = 66 * scale; item.flexibleWidth = 1;
            visibleButtons.Add(button);
            return button;
        }
        private Button ArenaPrimary(string name, string caption, Action action)
        {
            Button button = ActionButton(name, caption, action);
            button.GetComponent<Image>().color = new Color32(34, 112, 177, 255);
            button.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
            return button;
        }
        private Button[] ArenaChalkBoard(Action<int> chosen)
        {
            RectTransform root = Rect("ChalkBoard", content!);
            var grid = root.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 5;
            grid.spacing = new Vector2(4, 4); grid.childAlignment = TextAnchor.UpperCenter;
            float cell = Mathf.Max(1, (safeRoot!.rect.width - 48) / 5);
            grid.cellSize = new Vector2(cell, cell);
            root.gameObject.AddComponent<LayoutElement>().preferredHeight = 5 * cell + 16;
            var cells = new Button[25];
            for (int i = 0; i < cells.Length; i++)
            {
                int index = i;
                Button button = MakeButton("Cell" + i, root, "·", () => chosen(index));
                visibleButtons.Add(button); cells[i] = button;
                RectTransform border = Rect("ConfirmedBorder", button.transform); Stretch(border);
                for (int edge = 0; edge < 4; edge++)
                {
                    Image line = Image("Edge" + edge, border, ArenaAccent); line.raycastTarget = false;
                    RectTransform rect = line.rectTransform;
                    rect.anchorMin = edge == 0 || edge == 2 ? Vector2.zero : edge == 1 ? new Vector2(0, 1) : new Vector2(1, 0);
                    rect.anchorMax = edge < 2 ? new Vector2(1, edge) : new Vector2(edge - 2, 1);
                    rect.pivot = edge == 1 ? new Vector2(.5f, 1) : edge == 3 ? new Vector2(1, .5f) : Vector2.zero;
                    rect.sizeDelta = edge < 2 ? new Vector2(0, 3) : new Vector2(3, 0);
                    rect.anchoredPosition = Vector2.zero;
                }
                border.gameObject.SetActive(false);
            }
            root.gameObject.AddComponent<ChalkBoardPresentation>().Configure(cells, scale);
            return cells;
        }
        private static string ArenaAwardState(string state) => state switch
        {
            "granted" => "Награда подтверждена. Можно посмотреть, сколько опыта получили герои.",
            "zero" => "За этот раунд опыт не начислен. Можно сыграть ещё.",
            "ineligible" => "Этот раунд без награды. Новая игра остаётся доступна.",
            "pending_policy" => "Награда ещё ожидает подтверждения. Итог раунда сохранён.",
            _ => "Начисление пока не подтверждено. Итог и награда показываются отдельно."
        };
        private void ArenaReceipt(Receipt receipt)
        {
            RectTransform card = ArenaCard("ArenaAward");
            ArenaText("AwardTitle", card, receipt.reward_state == "granted" ? "НАГРАДА ПОДТВЕРЖДЕНА" :
                receipt.reward_state == "zero" ? "РАУНД ЗАВЕРШЁН" : "ОЖИДАЕМ НАГРАДУ", 19, true);
            ArenaText("AwardStatus", card, ArenaAwardState(receipt.reward_state), 16);
            if (receipt.reward_state == "granted")
                ArenaText("AwardAmounts", card, "Опыт героев: +" + receipt.xp_delta + "\nИскры: +" + receipt.sparks_delta, 18, true);
            ArenaText("AwardReplayNotice", card, "Просмотр результата и повтора не начисляет награду ещё раз.", 14);
        }
    }
}
