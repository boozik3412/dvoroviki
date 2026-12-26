#nullable enable
using System;
using System.Collections.Generic;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private static readonly Color32 Competition05Paper = new Color32(24, 53, 82, 255),
            Competition05Accent = new Color32(93, 196, 234, 255);
        private RectTransform Competition05Card(string name, bool selected = false)
        {
            Image image = Image(name, content!, selected ? new Color32(30, 74, 103, 255) : Competition05Paper);
            image.raycastTarget = false;
            var layout = image.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 10, 10); layout.spacing = 6;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            return image.rectTransform;
        }
        private Text Competition05Text(string name, Transform parent, string value, int size, bool bold = false)
        {
            Text text = Label(name, parent, value, Mathf.RoundToInt(size * scale));
            text.supportRichText = false; text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.gameObject.AddComponent<LayoutElement>().minHeight = (size + 8) * scale;
            return text;
        }
        private Button Competition05Button(string name, Transform parent, string caption, Action action, bool primary = false)
        {
            Button button = MakeButton(name, parent, caption, action);
            var element = button.gameObject.AddComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = 64 * scale; element.flexibleWidth = 1;
            Text text = button.GetComponentInChildren<Text>(); text.supportRichText = false;
            if (primary) { button.GetComponent<Image>().color = new Color32(34, 112, 177, 255); text.fontStyle = FontStyle.Bold; }
            visibleButtons.Add(button); return button;
        }
        private RectTransform Competition05Row(string name, Transform parent)
        {
            RectTransform row = Rect(name, parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8; layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            return row;
        }
        private void Competition05EntryCards(string selected, string currentInput, Action<string> changed, Action find, Action joinByCode)
        {
            RectTransform findCard = Competition05Card("FindMatchCard", true);
            Competition05Text("FindTitle", findCard, "НАЙТИ ИГРУ", 20, true);
            Competition05Text("FindSelection", findCard, selected, 16);
            Competition05Text("FindHint", findCard, "Подберём подходящую ожидающую комнату. Если такой нет — создадим новую. Код для поиска не нужен.", 14);
            Competition05Button("CreateLobbyRoom", findCard, "НАЙТИ ИГРУ", find, true);
            RectTransform joinCard = Competition05Card("CodeJoinCard");
            Competition05Text("CodeJoinTitle", joinCard, "ЕСТЬ КОД КОМНАТЫ?", 19, true);
            Competition05Text("CodeJoinHint", joinCard, "Выбери ту же игру и число участников, затем введи код от знакомого.", 14);
            InputField room = Input("RoomCode", "Код комнаты", currentInput);
            room.transform.SetParent(joinCard, false);
            room.textComponent.supportRichText = false;
            room.onValueChanged.AddListener(value => changed(value));
            Competition05Button("JoinLobbyRoom", joinCard, "ВОЙТИ ПО КОДУ", joinByCode, true);
        }
        private void Competition05Scopes(string selected, Transform parent)
        {
            Competition05Text("ScopeHelp", parent, "МАСШТАБЫ · другой выбирается в «Моих сообществах»", 12, true);
            string[] scopes = { "home", "yard", "school", "district", "city", "country" };
            RectTransform? row = null;
            for (int i = 0; i < scopes.Length; i++)
            {
                if (i % 2 == 0) row = Competition05Row("RankingScopeRow" + i / 2, parent);
                Text label = Competition05Text("Scope-" + scopes[i], row!,
                    (selected == scopes[i] ? "✓ " : "") + ScopeName(scopes[i]), 14, selected == scopes[i]);
                label.GetComponent<LayoutElement>().flexibleWidth = 1;
                if (selected == scopes[i]) label.color = Competition05Accent;
            }
        }
        private IEnumerable<(LeaderboardRow Row, RectTransform Card)> Competition05PublishedRows(Leaderboard board)
        {
            // Defense in depth: a suppressed response with stray payload rows still creates no row UI.
            if (!R1RankingPresentation.ShowRows(board)) yield break;
            int rowNumber = 0;
            foreach (LeaderboardRow row in board.rows)
            {
                RectTransform card = Competition05Card("PublishedRankingRow-" + rowNumber++);
                Competition05Text("Rank", card, row.rank.ToString(), 23, true);
                Competition05Text("Alias", card, row.alias, 18, true);
                Competition05Text("Score", card, row.score_rounded + " очков", 18);
                yield return (row, card); // Preserve server order/rank/ties; no local positions or sample counts.
            }
        }
    }
}
