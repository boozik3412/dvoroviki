#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1E02Session? e02;
        private string gearHero = "";
        private R1E02Session E02 => e02 ??= new R1E02Session(local!, api!, codec!, relative =>
        {
            if (!relative.EndsWith(".json", StringComparison.Ordinal)) throw new System.IO.InvalidDataException("Frozen JSON source required.");
            return Resources.Load<TextAsset>("R1Content/" + relative.Substring(0, relative.Length - 5)).bytes;
        });
        private bool E02Header(string title, Action repaint)
        {
            Begin(title);
            if (credentials == null)
            {
                Paragraph("Старые локальные данные доступны в штабе. Для экспедиции, находок и покупок нужен свой серверный профиль.");
                ActionButton("E02Connect", "Подключить свой профиль", () => Run(async () => { await ConnectProfile(); await E02.Refresh(credentials!, lifetime.Token); profile = local!.CachedProfile; repaint(); })); return false;
            }
            if (E02.Offline) Paragraph("Сохранённый снимок. Свежесть кошелька и находок пока не подтверждена сетью.", 14);
            ActionButton("E02Refresh", "Обновить подтверждённые данные", () => Run(async () => { await E02.Refresh(credentials!, lifetime.Token); profile = local!.CachedProfile; repaint(); }));
            ActionButton("E02Reconnect", "Обновить вход в этот профиль", () => Run(async () => { await ConnectProfile(); await E02.Refresh(credentials!, lifetime.Token); profile = local!.CachedProfile; repaint(); }));
            if (E02.HasPending)
            {
                Paragraph("Есть недоставленное действие. Сначала проверим именно его, без нового списания или новой выдачи.", 14);
            }
            // Remains reachable even when a response is lost after this screen
            // was built; the original command bytes/ID are never replaced.
            ActionButton("E02Retry", E02.HasPending ? "Доставить исходное действие" : "Проверить сохранённые действия", () => Run(async () => { if (E02.HasPending) await E02.Retry(credentials!, lifetime.Token); else await E02.Refresh(credentials!, lifetime.Token); profile = local!.CachedProfile; repaint(); }));
            if (E02.LastError.Length > 0) Paragraph(R1ApiException.UserMessage(E02.LastError), 14);
            return true;
        }
        private void ShowExpeditions()
        {
            page = "expeditions";
            if (!E02Header("Экспедиции · путь команды", ShowExpeditions)) return;
            var overview = Team04Card("JourneyOverview");
            Team04Text("JourneyTitle", overview, "КОМАНДА ОТПРАВЛЯЕТСЯ В ПУТЬ", 20, true);
            Team04Text("JourneyHint", overview, "Выбери регион, открой доступное событие и сохрани находки для героев или штаба.", 15);
            Team04Button("MeasuredWalk", overview, "Измеренная прогулка", ShowMeasuredWalk, true);
            Team04Button("ExpeditionTeam", overview, "Моя команда", ShowTeam);
            ActionButton("E02Inventory", "Находки и снаряжение", ShowE02Inventory);
            ActionButton("E02Decor", "Обстановка штаба", ShowE02Decor);
            if (E02.State == null)
            { Paragraph("Обнови экспедицию, чтобы увидеть полученные регионы и доступные события."); return; }
            Team04Text("JourneyProgress", overview, "Подтверждённый прогресс: " + E02.State.total_weighted_progress, 16, true);
            Team04Text("JourneyProgressHint", overview, "Это общий прогресс занятий. Физические шаги измеряются отдельно.", 13);
            if (E02.State.unmapped_activity_receipts > 0)
                Paragraph("Некоторые прежние результаты ещё не связаны с этим путём. Они сохранены и не добавлены к региону наугад.", 14);
            Func<bool> regionsView = CaptureSocialView();
            E02RegionState[] regions = E02.State.regions.OrderBy(item => item.order).ToArray();
            if (!regions.Any(item => item.region_id == journey04Region))
                journey04Region = (regions.FirstOrDefault(item => item.state == "unlocked") ?? regions.FirstOrDefault())?.region_id ?? "";
            foreach (E02RegionState region in regions)
            {
                string id = region.region_id;
                bool selected = id == journey04Region;
                var card = Team04Card("Region-" + id, selected);
                Team04Text("RegionTitle", card, region.order + ". " + region.title, 20, true);
                Team04Text("RegionStatus", card, region.state == "locked" ? "ПОКА ЗАКРЫТ · сначала предыдущий регион" :
                    region.state == "completed" ? "РЕГИОН ПРОЙДЕН" : region.state == "unlocked" ? "РЕГИОН ОТКРЫТ" : "Состояние уточняется", 13, true);
                Team04Text("RegionProgress", card, "Прогресс региона: " + region.progress +
                    " · завершено событий " + region.nodes.Count(node => node.state == "resolved") + " / " + region.nodes.Length, 14);
                Team04Button("RegionView-" + id, card, selected ? "К событиям региона" : "Посмотреть события", () =>
                {
                    if (!regionsView()) return; journey04Region = id; ShowExpeditions();
                    Transform? target = content!.Find("SelectedRegion"); if (target != null) Reveal(target);
                });
            }
            E02RegionState? current = regions.FirstOrDefault(item => item.region_id == journey04Region);
            if (current == null) return;
            Team04Text("SelectedRegion", content!, "СОБЫТИЯ · " + current.title, 19, true);
            foreach (E02NodeState node in current.nodes.OrderBy(item => item.order))
            {
                E02NodeState selected = node;
                var card = Team04Card("Node-" + node.node_id, node.state == "available" || node.state == "opened");
                Team04Text("NodeTitle", card, "СОБЫТИЕ " + node.order, 18, true);
                string status = node.state == "available" ? "МОЖНО ОТКРЫТЬ" :
                    node.state == "opened" ? "СОБЫТИЕ НАЧАТО" : node.state == "resolved" ? "НАХОДКА СОХРАНЕНА" :
                    node.state == "locked_region" ? "Сначала пройди предыдущий регион" :
                    node.state == "locked_previous" ? "Сначала закончи предыдущее событие" : "Нужно больше прогресса";
                Team04Text("NodeStatus", card, status, 15, true);
                Team04Text("NodeThreshold", card, "Порог прогресса: " + node.threshold, 13);
                if (node.state == "available" && !E02.HasPending)
                    Team04Button("E02Open-" + node.order + "-" + current.order, card, "ОТКРЫТЬ СОБЫТИЕ", () => Run(async () =>
                    { await E02.Open(selected.node_id, credentials!, lifetime.Token); profile = local!.CachedProfile; ShowE02Event(E02.CurrentEvent!); }), true);
                else if (node.state == "opened" || node.state == "resolved")
                    Team04Button("E02Read-" + node.order + "-" + current.order, card,
                        node.state == "resolved" ? "Перечитать событие" : "ПРОДОЛЖИТЬ", () => Run(async () =>
                            ShowE02Event(await E02.ReadEvent(selected.runtime_event_id, null, credentials!, lifetime.Token))), node.state == "opened");
            }
        }
        private void ShowE02Event(E02Event value)
        {
            page = "e02-event"; if (!E02Header(value.title, () => ShowE02Event(E02.CurrentEvent ?? value))) return;
            var intro = Team04Card("EventIntro");
            Team04Text("EventEditorial", intro, "СЮЖЕТ В РАЗРАБОТКЕ", 12, true);
            Team04Text("EventTitle", intro, value.title, 22, true);
            Team04Text("EventState", intro, value.state == "resolved" ? "Событие завершено · можно перечитать" : "Выбери ответ после чтения", 14);
            foreach (E02Panel panel in value.panels.OrderBy(item => item.order))
            {
                var pageCard = Team04Card("EventPanel-" + panel.order);
                Team04Text("EventText", pageCard, panel.text, 18);
            }
            if (value.state == "resolved")
            {
                var result = Team04Card("EventOutcome", true);
                Team04Text("OutcomeTitle", result, "СОБЫТИЕ ЗАВЕРШЕНО", 19, true);
                Team04Text("OutcomeText", result, value.outcome_text, 18);
                if (!string.IsNullOrWhiteSpace(value.story_fragment))
                    Team04Text("StoryFragment", result, value.story_fragment!, 17);
                foreach (E02EventFind find in value.finds)
                {
                    var card = Team04Card("EventFind-" + find.item_id);
                    Team04Text("FindTitle", card, find.title, 19, true);
                    Team04Text("FindState", card, find.already_owned ? "Уже есть в твоих находках" : "Сохранено в журнале находок", 14);
                }
                Team04Text("RereadHint", content!, "Перечитывай с другим ответом — находка и опыт не начислятся повторно.", 14);
                foreach (E02Reply choice in value.reply_variants)
                {
                    long order = choice.order;
                    ActionButton("E02RereadChoice-" + order, "Перечитать: " + choice.text, () => Run(async () =>
                        ShowE02Event(await E02.ReadEvent(value.runtime_event_id, order, credentials!, lifetime.Token))));
                }
            }
            else
            {
                Team04Text("EventChoiceTitle", content!, "ТВОЙ ОТВЕТ", 18, true);
                foreach (E02Reply choice in value.reply_variants)
                {
                    long order = choice.order;
                    if (!E02.HasPending) ActionButton("E02Resolve-" + order, choice.text, () => Run(async () =>
                    {
                        await E02.Resolve(value.runtime_event_id, order, credentials!, lifetime.Token); profile = local!.CachedProfile;
                        ShowE02Event(await E02.ReadEvent(value.runtime_event_id, null, credentials!, lifetime.Token));
                    }));
                }
            }
            ActionButton("E02EventInventory", "К находкам и снаряжению", ShowE02Inventory);
            ActionButton("E02EventBack", "К регионам", ShowExpeditions);
        }
        private void ShowE02Inventory()
        {
            page = "e02-inventory"; if (!E02Header("Снаряжение и находки", ShowE02Inventory)) return;
            if (E02.Inventory == null || profile == null)
            { Paragraph("Обнови находки, чтобы увидеть снаряжение героев."); return; }
            R1E02Session session = E02;
            E02Inventory inventory = session.Inventory!;
            ProfileState shownProfile = profile;
            Func<bool> inventoryView = CaptureSocialView();
            var intro = Team04Card("EquipmentOverview");
            Team04Text("EquipmentTitle", intro, "СНАРЯЖЕНИЕ ГЕРОЕВ", 22, true);
            Team04Text("EquipmentHint", intro, "Модуль и талисман занимают разные слоты. Предметы не дают преимущества в соревнованиях.", 15);
            Team04Text("EquipmentFreshness", intro, session.HasPending ? "Ждём подтверждение прежнего действия. Можно рассмотреть находки." :
                session.Offline || !session.Ready ? "Последние сохранённые данные. Обнови находки перед изменением." :
                "Показан последний полученный комплект. Перед изменением проверим его ещё раз.", 14);
            if (!shownProfile.heroes.Any(hero => hero.hero_id == gearHero)) gearHero = shownProfile.active_hero_id;
            foreach (Hero hero in shownProfile.heroes)
            {
                string selected = hero.hero_id;
                Team04Button("E02GearHero-" + hero.archetype, intro,
                    (gearHero == selected ? "СМОТРИМ · " : "") + HeroName(hero.archetype), () =>
                    { if (!inventoryView()) return; gearHero = selected; ShowE02Inventory(); });
            }
            string selectedHero = gearHero;
            Hero? selectedOwner = shownProfile.heroes.SingleOrDefault(hero => hero.hero_id == selectedHero);
            Equipment04Snapshot shown = Equipment04Snapshot.Read(shownProfile, inventory, selectedHero);
            Team04Text("EquipmentHero", content!, selectedOwner == null ? "Герой уточняется" : "КОМПЛЕКТ · " + HeroName(selectedOwner.archetype), 18, true);
            Team04Slot(shown, inventory, "module");
            Team04Slot(shown, inventory, "talisman");
            bool canChange = shown.Known && session.Ready && !session.Offline && !session.HasPending;
            if (!shown.Known)
                Paragraph("Сервер ещё не подтвердил оба слота этого героя. Обнови находки; предметы и ожидающие действия сохранены.", 14);

            void ChangeGear(string kind, string? itemId)
            {
                if (!inventoryView()) return;
                Run(async () =>
                {
                    SocialRequest request = CaptureSocialRequest(); request.Require();
                    if (!inventoryView() || !ReferenceEquals(e02, session) || gearHero != selectedHero)
                        throw new SocialContextExpiredException();
                    if (!shown.Known || !session.Ready || session.Offline || session.HasPending)
                    {
                        ShowE02Inventory(); feedback = "Сначала обнови находки или дождись подтверждения прежнего действия."; PublishFeedback(); return;
                    }
                    await session.Refresh(request.Credentials, request.Token);
                    request.Require();
                    if (!inventoryView() || !ReferenceEquals(e02, session) || gearHero != selectedHero)
                        throw new SocialContextExpiredException();
                    // Strict paired-codec authenticated GET, never equipment inferred from owned inventory or cache.
                    ProfileState fresh = await request.Api.GetProfileAsync(request.Credentials, request.Token);
                    request.Require();
                    TeamProfileReadback.Require(fresh, request.Credentials.ProfileKey, Math.Max(shown.Revision, profile!.revision), WireContractPin.Sha256);
                    request.Local.SaveSnapshot(fresh); profile = fresh;
                    if (!shown.TryChange(fresh, session.Inventory, session.Ready, session.Offline, session.HasPending,
                        kind, itemId, out string? module, out string? talisman))
                    {
                        ShowE02Inventory(); feedback = "Комплект или находки изменились. Ничего не отправлено — выбери предмет заново."; PublishFeedback(); return;
                    }
                    request.Require();
                    if (!inventoryView() || !ReferenceEquals(e02, session) || gearHero != selectedHero)
                        throw new SocialContextExpiredException();
                    await session.Equip(selectedHero, module, talisman, request.Credentials, request.Token);
                    request.Require();
                    if (!inventoryView() || !ReferenceEquals(e02, session) || gearHero != selectedHero)
                        throw new SocialContextExpiredException();
                    profile = request.Local.CachedProfile; ShowE02Inventory();
                });
            }

            if (canChange && shown.ModuleId != null)
                ActionButton("E02ClearModule", "Снять модуль · талисман останется", () => ChangeGear("module", null));
            if (canChange && shown.TalismanId != null)
                ActionButton("E02ClearTalisman", "Снять талисман · модуль останется", () => ChangeGear("talisman", null));
            var groups = Team04Card("InventoryGroups");
            Team04Text("FindsTitle", groups, "ТВОИ НАХОДКИ · " + inventory.items.Length, 18, true);
            string[] categories = { "module", "talisman", "decor", "journal" };
            UnityEngine.RectTransform? categoryRow = null;
            for (int category = 0; category < categories.Length; category++)
            {
                string group = categories[category];
                if (category % 2 == 0) categoryRow = Team04Row("EquipmentGroupRow" + category / 2, groups);
                string chosen = group;
                bool InGroup(E02Item item) => group == "journal" ? item.kind != "module" && item.kind != "talisman" && item.kind != "decor" : item.kind == group;
                string title = group == "module" ? "Модули" : group == "talisman" ? "Талисманы" : group == "decor" ? "Для штаба" : "Журнал";
                int count = inventory.items.Count(InGroup);
                Team04Button("EquipmentGroup-" + group, categoryRow!, (equipment04Group == group ? "✓ " : "") + title + " · " + count, () =>
                { if (!inventoryView()) return; equipment04Group = chosen; ShowE02Inventory(); });
            }
            bool SelectedGroup(E02Item item) => equipment04Group == "journal" ?
                item.kind != "module" && item.kind != "talisman" && item.kind != "decor" : item.kind == equipment04Group;
            E02Item[] items = inventory.items.Where(SelectedGroup).OrderBy(item => item.title, StringComparer.Ordinal).ToArray();
            if (items.Length == 0) Paragraph("В этой группе пока нет находок. Они появятся после событий экспедиции.", 15);
            foreach (E02Item item in items)
            {
                string id = item.item_id, kind = item.kind;
                bool equipped = shown.Known && (shown.ModuleId == id || shown.TalismanId == id);
                var card = Team04Card("EquipmentItem-" + id, equipped);
                Team04Text("ItemTitle", card, item.title, 19, true);
                Team04Text("ItemState", card, equipped ? "В КОМПЛЕКТЕ ЭТОГО ГЕРОЯ" :
                    kind == "module" ? "Модуль · твоя находка" : kind == "talisman" ? "Талисман · твоя находка" :
                    kind == "decor" ? "Для обстановки штаба" : "Сохранено в журнале", 13);
                if ((kind == "module" || kind == "talisman") && !equipped && canChange)
                    Team04Button("E02Equip-" + id, card, "НАДЕТЬ", () => ChangeGear(kind, id), true);
            }
            ActionButton("E02InventoryRegions", "К экспедиции", ShowExpeditions);
            ActionButton("E02InventoryDecor", "Обстановка штаба", ShowE02Decor);
        }
        private void ShowE02Decor()
        {
            page = "e02-decor"; if (!E02Header("Обстановка штаба", ShowE02Decor)) return;
            if (E02.Decor == null || profile == null)
            { Paragraph("Обнови предметы и кошелёк, чтобы увидеть обстановку штаба."); return; }
            var overview = Team04Card("DecorOverview");
            Team04Text("DecorTitle", overview, "ОБУСТРОЙ СВОЙ ШТАБ", 22, true);
            Team04Text("Wallet", overview, "ИСКРЫ · " + profile.sparks, 20, true);
            Team04Text("DecorHint", overview, "Твои предметы остаются с тобой. Покупка за Искры подтверждается отдельно.", 15);
            Team04Text("DecorEditorial", overview, "Изображения предметов рабочие. Финальное оформление ещё не принято.", 13);
            Team04Text("DecorState", overview, E02.HasPending ? "Ждём подтверждение прежнего действия. Повторная покупка не запускается." :
                E02.Offline ? "Показаны последние полученные предметы и цены." : "Принадлежность и размещение показаны по полученным данным.", 14);
            Func<bool> decorView = CaptureSocialView();
            foreach (string filter in new[] { "all", "owned", "placed" })
            {
                string chosen = filter;
                string caption = filter == "all" ? "Все предметы" : filter == "owned" ? "Мои предметы" : "В штабе";
                Team04Button("DecorFilter-" + filter, overview, (journey04DecorFilter == filter ? "✓ " : "") + caption, () =>
                { if (!decorView()) return; journey04DecorFilter = chosen; ShowE02Decor(); });
            }
            if (E02.Headquarters?.placements.Length == 0) Paragraph("В штабе ещё ничего не размещено.", 15);
            if (E02.Headquarters == null) Paragraph("Размещение предметов ещё не получено. Обнови данные, чтобы увидеть их места.", 14);
            int shown = 0;
            foreach (E02DecorItem item in E02.Decor.items)
            {
                E02DecorItem selected = item;
                bool placed = E02.Headquarters?.placements.Any(value => value.item_id == item.item_id) == true;
                if (journey04DecorFilter == "owned" && !item.owned || journey04DecorFilter == "placed" && !placed) continue;
                shown++;
                var card = Team04Card("DecorItem-" + item.item_id, placed);
                Team04Text("DecorName", card, item.title, 20, true);
                Team04Text("DecorPlacement", card, PlacementName(item.placement ?? ""), 14);
                string state = !item.owned ? "ЕЩЁ НЕ ТВОЙ" : E02.Headquarters == null ? "ТВОЙ ПРЕДМЕТ · размещение уточняется" :
                    placed ? "УЖЕ В ШТАБЕ" : "ТВОЙ ПРЕДМЕТ · можно поставить";
                Team04Text("DecorOwnership", card, state, 14, true);
                if (!item.owned) Team04Text("DecorPrice", card, "Цена: " + item.price_sparks + " Искр", 18, true);
                if (E02.HasPending) continue;
                if (!item.owned) Team04Button("E02Buy-" + item.item_id, card, "КУПИТЬ ЗА " + item.price_sparks + " ИСКР", () =>
                    Journey04PurchasePrompt(selected, () => Run(async () =>
                    { await E02.Purchase(selected.item_id, credentials!, lifetime.Token); profile = local!.CachedProfile; feedback = "Сервер подтвердил покупку. Повтор запроса не списывает Искры снова."; ShowE02Decor(); })), true);
                else if (!placed) Team04Button("E02Place-" + item.item_id, card, "ПОСТАВИТЬ В ШТАБЕ", () => Run(async () =>
                { await E02.Place(selected.item_id, selected.placement!, credentials!, lifetime.Token); ShowE02Decor(); }), true);
                else Team04Button("E02Remove-" + item.item_id, card, "Убрать с места · оставить себе", () => Run(async () =>
                { await E02.Remove(selected.item_id, credentials!, lifetime.Token); ShowE02Decor(); }));
            }
            if (shown == 0) Paragraph("В выбранной группе пока нет предметов.", 15);
            ActionButton("E02DecorInventory", "К находкам и снаряжению", ShowE02Inventory);
            ActionButton("E02DecorBack", "К экспедиции", ShowExpeditions);
            ActionButton("DecorTeam", "К команде", ShowTeam);
        }
        private static string PlacementName(string value) => value switch { "floor" => "на пол", "wall" => "на стену", "shelf" => "на полку", "ceiling" => "под потолок", _ => value };
    }
}
