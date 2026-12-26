#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Security;
using Dvoroviki.R1.Client;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private NearbyCodeGame? nearby;
        private R1LocalProfile? nearbyOwner;
        private bool nearbyCompletionAttempted, nearbyMemorySaved;

        private void ShowNearbyStart()
        {
            page = "nearby"; Begin("Разделённый код");
            if (!ReferenceEquals(local, nearbyOwner))
            {
                nearby?.ConcealCard(); nearby = null; nearbyOwner = null;
                nearbyCompletionAttempted = nearbyMemorySaved = false;
            }
            Paragraph("Соберите общий код на одном устройстве", 20);
            Paragraph("Каждый увидит только свою часть. Запомните карточки, закройте их и вместе восстановите порядок шести символов. Имена и аккаунты гостей не нужны.", 16);
            Paragraph("Это совместная игра без XP, Искр, шагов и сезонных очков.", 14);
            if (nearby != null)
            {
                NearbyCodeGame saved = nearby;
                NearbyButton("NearbyContinue", saved.Solved ? "Посмотреть итог раунда" : "Продолжить раунд · " + saved.Guests + " участников", () =>
                {
                    if (!ReferenceEquals(nearby, saved)) return;
                    if (saved.Solved) ShowNearbyResult();
                    else if (saved.Ready) ShowNearbyAnswer(); else ShowNearbyPass();
                });
                Paragraph("Выбор другого состава ниже начинает новый раунд. Сохранённый итог прошлого остаётся на устройстве.", 14);
            }
            for (int count = 2; count <= 6; count++)
            {
                int guests = count;
                NearbyButton("Nearby" + count, count + " участников", () =>
                {
                    nearby?.ConcealCard(); nearby = new NearbyCodeGame(guests, Environment.TickCount);
                    nearbyOwner = local; nearbyCompletionAttempted = nearbyMemorySaved = false;
                    feedbackState.Information("nearby-pass", string.Empty);
                    feedbackState.Information("nearby-answer", string.Empty);
                    ShowNearbyPass();
                });
            }
        }

        private Button NearbyButton(string name, string caption, Action action)
        {
            long view = socialViewGeneration;
            R1LocalProfile? owner = local;
            NearbyCodeGame? round = nearby;
            return FlowButton(name, caption, () =>
            {
                if (view == socialViewGeneration && ReferenceEquals(local, owner) && ReferenceEquals(nearby, round)) action();
            });
        }
        private bool NearbyRoundCurrent => nearby != null && ReferenceEquals(local, nearbyOwner);

        private void ShowNearbyPass()
        {
            if (!NearbyRoundCurrent) { ShowNearbyStart(); return; }
            if (nearby!.Ready) { ShowNearbyAnswer(); return; }
            page = "nearby-pass"; Begin("Передай устройство");
            NearbyCodeGame round = nearby; R1LocalProfile? owner = local;
            long view = socialViewGeneration;
            Paragraph("Карточка " + (round.NextGuest + 1) + " / " + round.Guests, 20);
            Text cover = Paragraph("Передайте устройство следующему участнику закрытым.", 16);
            cover.GetComponent<LayoutElement>().minHeight = 96 * scale;
            Text clue = Paragraph(string.Empty, 24); clue.gameObject.name = "NearbyPrivateClue";
            clue.alignment = TextAnchor.MiddleCenter;
            clue.GetComponent<LayoutElement>().minHeight = 180 * scale;
            NearbyPrivateCardGuard guard = clue.gameObject.AddComponent<NearbyPrivateCardGuard>();
            Button reveal = NearbyButton("RevealPrivateCard", "Показать мою карточку", () => guard.Reveal());
            Button pass = NearbyButton("HidePrivateCard", "Скрыть и передать", () =>
            {
                if (!guard.Pass()) return;
                if (round.Ready) ShowNearbyAnswer(); else ShowNearbyPass();
            });
            guard.Bind(round, clue, cover, reveal, pass, () => IsOpen && page == "nearby-pass" &&
                view == socialViewGeneration && ReferenceEquals(nearby, round) && ReferenceEquals(local, owner));
            Paragraph("При паузе карточка закроется. Вернувшись, этот же участник сможет открыть её снова — очередь не сдвинется.", 14);
            NearbyButton("NearbySelection", "К выбору участников", ShowNearbyStart);
        }

        private void ShowNearbyAnswer()
        {
            if (!NearbyRoundCurrent) { ShowNearbyStart(); return; }
            NearbyCodeGame round = nearby!;
            if (!round.Ready) { ShowNearbyPass(); return; }
            if (round.Solved) { ShowNearbyResult(); return; }
            page = "nearby-answer"; Begin("Соберите общий порядок");
            Paragraph("Все " + round.Guests + " карточек закрыты. Положите устройство между вами и договоритесь о порядке.", 16);
            Paragraph("Выбрано " + round.Answer.Count + " / " + round.Symbols.Count, 18);
            for (int index = 0; index < round.Symbols.Count; index++)
                Paragraph((index + 1) + ". " + (index < round.Answer.Count ? round.Answer[index] : "—"), 18);
            foreach (string symbol in round.Symbols.Where(x => !round.Answer.Contains(x)))
            {
                string choice = symbol;
                NearbyButton("Symbol" + symbol, "Добавить: " + symbol, () =>
                {
                    if (round.Solved || round.Answer.Contains(choice)) return;
                    round.Add(choice); feedback = string.Empty; ShowNearbyAnswer();
                });
            }
            if (round.Answer.Count > 0)
                NearbyButton("NearbyUndo", "Убрать последний символ", () => { round.Undo(); feedback = string.Empty; ShowNearbyAnswer(); });
            Button check = NearbyButton("NearbyCheck", "Проверить вместе", () =>
            {
                if (round.Answer.Count != round.Symbols.Count || round.Solved || nearbyCompletionAttempted) return;
                if (!round.Check()) { feedback = round.Hint; ShowNearbyAnswer(); return; }
                // Mark the attempt BEFORE persistence; an uncertain write is never silently retried by a stale callback.
                nearbyCompletionAttempted = true;
                try { nearbyOwner!.SaveNearbyMemory(round.Guests); nearbyMemorySaved = true; }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
                { nearbyMemorySaved = false; }
                ShowNearbyResult();
            });
            check.interactable = round.Answer.Count == round.Symbols.Count;
            FeedbackParagraph();
            NearbyButton("NearbySelection", "К выбору участников", ShowNearbyStart);
        }

        private void ShowNearbyResult()
        {
            if (!NearbyRoundCurrent || !nearby!.Solved) { ShowNearbyStart(); return; }
            page = "nearby-answer"; feedback = string.Empty; Begin("Вы справились вместе!");
            Paragraph("У каждого была своя часть — вместе вы собрали весь код.", 20);
            Paragraph(string.Join(" → ", nearby.Answer), 18);
            Paragraph(nearbyMemorySaved ? "Итог сохранён у владельца устройства." :
                "Раунд завершён. Запись итога не подтверждена; автоматического повтора записи не было.", 16);
            Paragraph("XP, Искры, шаги и сезонные очки не начисляются.", 14);
            NearbyButton("NearbyDone", "В штаб занятий", ShowMenu);
            NearbyButton("NearbyNew", "Новый раунд", ShowNearbyStart);
        }
    }
}
