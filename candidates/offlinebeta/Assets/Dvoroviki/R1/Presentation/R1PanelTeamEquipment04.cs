#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private string equipment04Group = "module";
        private string journey04Region = "", journey04DecorFilter = "all";
        private static readonly Color32 Team04Paper = new Color32(24, 53, 82, 255),
            Team04Accent = new Color32(93, 196, 234, 255);

        private RectTransform Team04Card(string name, bool active = false)
        {
            Image image = Image(name, content!, active ? new Color32(30, 74, 103, 255) : Team04Paper);
            image.raycastTarget = false;
            var layout = image.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 10, 10); layout.spacing = 6;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            return image.rectTransform;
        }
        private Text Team04Text(string name, Transform parent, string value, int size, bool bold = false)
        {
            Text text = Label(name, parent, value, Mathf.RoundToInt(size * scale));
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.gameObject.AddComponent<LayoutElement>().minHeight = (size + 8) * scale;
            return text;
        }
        private Button Team04Button(string name, Transform parent, string caption, Action action, bool primary = false)
        {
            Button button = MakeButton(name, parent, caption, action);
            var element = button.gameObject.AddComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = 64 * scale; element.flexibleWidth = 1;
            if (primary) button.GetComponent<Image>().color = new Color32(34, 112, 177, 255);
            visibleButtons.Add(button); return button;
        }
        private RectTransform Team04Row(string name, Transform parent)
        {
            RectTransform row = Rect(name, parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8; layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            return row;
        }
        private RectTransform Team04HeroCard(ProfileState state, Hero hero, Action choose)
        {
            bool active = state.active_hero_id == hero.hero_id;
            RectTransform card = Team04Card("TeamHero-" + hero.hero_id, active);
            Team04Text("HeroStatus", card, active ? "АКТИВНЫЙ ГЕРОЙ · ПОСЛЕДНИЙ ПОЛУЧЕННЫЙ ВЫБОР" : "В ТВОЕЙ КОМАНДЕ", 12, true).color = Team04Accent;
            Team04Text("HeroName", card, HeroName(hero.archetype), 23, true);
            Team04Text("HeroLevel", card, "УРОВЕНЬ " + hero.level + "   ·   СТАДИЯ " + hero.stage, 16, true);
            Team04Text("HeroXp", card, "Накопленный опыт: " + hero.xp + " XP", 15);
            if (hero.level >= 1 && hero.level < 30)
            {
                long floor = 100 * (hero.level - 1) * (hero.level - 1), next = 100 * hero.level * hero.level;
                if (hero.xp >= floor && hero.xp < next)
                {
                    Image track = Image("HeroProgress", card, new Color32(13, 32, 53, 255)); track.raycastTarget = false;
                    track.gameObject.AddComponent<LayoutElement>().preferredHeight = 8 * scale;
                    Image fill = Image("Fill", track.transform, Team04Accent); fill.raycastTarget = false;
                    fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2((float)(hero.xp - floor) / (next - floor), 1);
                    fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
                    Team04Text("NextLevel", card, "До уровня " + (hero.level + 1) + ": " + (next - hero.xp) + " XP", 14);
                }
                else Team04Text("NextLevel", card, "Прогресс уточнится после обновления команды.", 14);
            }
            else if (hero.level == 30) Team04Text("NextLevel", card, "Достигнут высший уровень", 14);
            if (!active) Team04Button("Active-" + hero.archetype, card, "СДЕЛАТЬ АКТИВНЫМ", choose, true);
            return card;
        }
        private void Team04RecruitCard(ProfileState state, string archetype, TeamRecruitIntent intent, Action recruit)
        {
            RectTransform card = Team04Card("RecruitCard-" + archetype);
            Team04Text("RecruitName", card, HeroName(archetype), 20, true);
            bool eligible = intent.Eligible(state);
            if (state.heroes.Length >= 1 && state.heroes.Length <= 2)
            {
                long needed = state.heroes.Length == 1 ? 4 : 6;
                long best = state.heroes.Max(h => h.level);
                Team04Text("UnlockLevel", card, (best >= needed ? "✓ " : "○ ") + "Любой герой уровня " + needed + " · сейчас " + best, 15);
                Team04Text("UnlockDays", card, (state.meaningful_days >= 7 ? "✓ " : "○ ") + "Содержательных дней: " + state.meaningful_days + " / 7", 15);
                Team04Text("UnlockActivities", card, "Прогулки, истории и задачи. Дни не обязаны идти подряд.", 13);
            }
            if (eligible) Team04Button("Recruit-" + archetype, card, "ПОЗНАКОМИТЬСЯ", recruit, true);
            else Team04Text("UnlockExplanation", card, intent.Explanation(state), 14);
        }
        private void Journey04PurchasePrompt(E02DecorItem selected, Action confirm)
        {
            Begin("Купить «" + selected.title + "»?");
            var card = Team04Card("DecorPurchasePrompt");
            Team04Text("PurchaseTitle", card, selected.title, 22, true);
            Team04Text("PurchasePrice", card, "Потратить " + selected.price_sparks + " Искр?", 20, true);
            Team04Text("PurchaseNotice", card, "Списание произойдёт после подтверждения. Предмет не усиливает героя.", 15);
            ActionButton("E02ConfirmBuy", "Подтвердить покупку", confirm);
            ActionButton("E02CancelBuy", "Не покупать", ShowE02Decor);
        }
        private void Team04Slot(Equipment04Snapshot snapshot, E02Inventory inventory, string kind)
        {
            bool module = kind == "module";
            string? id = module ? snapshot.ModuleId : snapshot.TalismanId;
            RectTransform card = Team04Card(module ? "EquipmentModuleSlot" : "EquipmentTalismanSlot");
            Team04Text("SlotTitle", card, module ? "МОДУЛЬ" : "ТАЛИСМАН", 15, true).color = Team04Accent;
            string title = !snapshot.Known ? "Снаряжение не подтверждено" : id == null ? "Свободен" :
                inventory.items.First(item => item.item_id == id).title;
            Team04Text("SlotItem", card, title, 18, true);
            Team04Text("SlotState", card, snapshot.Known ? "По последнему полученному снимку" : "Обнови находки перед выбором", 12);
        }
    }
}
