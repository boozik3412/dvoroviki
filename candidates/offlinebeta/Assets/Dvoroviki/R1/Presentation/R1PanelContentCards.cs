#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Content;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private Button FlowButton(string name, string caption, Action action)
        {
            Button? button = null;
            button = ActionButton(name, caption, () =>
            {
                // A removed catalogue/card cannot issue a stale navigation callback.
                if (button != null && button.gameObject.activeInHierarchy && button.IsInteractable()) action();
            });
            return button;
        }

        private Button FlowCard(string name, string title, string progress, Action action)
        {
            Button button = FlowButton(name, string.IsNullOrEmpty(progress) ? title : title + "\n" + progress, action);
            StyleCatalogueCard25(button, title, progress);
            return button;
        }

        private static string PuzzleTypeName(string type) => type switch
        {
            "route" => "Маршруты Глифа", "energy_network" => "Энергетические сети",
            "lyuma_sequence" => "Последовательности Люмы", _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        private static string PuzzleDifficultyName(string level) => level switch
        {
            "intro" => "Знакомство", "practice" => "Практика", "challenge" => "Вызов",
            _ => throw new ArgumentOutOfRangeException(nameof(level))
        };
        private string PuzzleGroupProgress(R1Puzzle[] items)
        {
            var saved=LocalRecords20("puzzles");
            return "Решено на устройстве " + items.Count(x => Dvoroviki.R1.Client.LocalContentResume20.Puzzle(x,saved?[x.Id]).State==Dvoroviki.R1.Client.LocalResumeState20.Completed) + " / " + items.Length;
        }

        private bool ContentHasSavedResult(string kind, string contentId) =>
            credentials != null && ContentJournal().Pending(kind, contentId) != null;

        private void ContentSavedResultsLink()
        {
            // Even after a session expires, the normal profile screen remains reachable.
            // A missing authenticated session is not evidence that the saved queue is empty.
            if (local!.ProfileKey != null)
                FlowButton("ContentResults", "Сохранённые результаты · профиль", () => Show("account"));
        }

        private void ContentSavedResultEntry(string kind, string contentId)
        {
            if (!ContentHasSavedResult(kind, contentId)) return;
            FlowButton("Pending-" + kind + "-" + contentId, "Проверить ожидающий результат в профиле", () => Show("account"));
            // Existing account action reconciles the original queue explicitly. Opening this card never submits it.
        }

        private void ShowStoryResult()
        {
            Begin("История прочитана");
            Paragraph(evening ? presentation!.EveningReaction : presentation!.FinishedReaction, 20);
            Paragraph("Отметка о чтении сохранена на устройстве.", 14);
            if (ContentHasSavedResult("story", story!.Id))
                Paragraph("Результат ждёт подтверждения. Его можно проверить позже из каталога историй.", 16);
            FeedbackParagraph(); // Preserve the actual completion outcome, including confirmed or unconfirmed award.
            if (evening)
            {
                Button exit = FlowButton("UntilTomorrow", "До завтра", Close);
                exit.gameObject.AddComponent<R1ContentQuietExit>().Bind(back!);
                return; // No restart, retry, catalogue or match invitation on the evening result.
            }
            ContentSavedResultEntry("story", story!.Id);
            OfferContentRestart("story", story.Id, ShowStories);
            FlowButton("StoryCatalogue", "К историям", ShowStories);
        }

        private void ShowPuzzleResult()
        {
            // Retain the existing puzzle BackFromContent route and its one inline feedback surface.
            page = "puzzle"; Begin("Задача решена");
            Paragraph(puzzle!.Title, 20);
            Paragraph("Решение сохранено на устройстве. Подсказки и разбор остаются доступны.", 16);
            if (ContentHasSavedResult("puzzle", puzzle.Id)) Paragraph("Результат пока ждёт подтверждения.", 16);
            FeedbackParagraph();
            ContentSavedResultEntry("puzzle", puzzle.Id);
            PuzzleAdaptationOffers22(puzzle.Type);
            FlowButton("PuzzleCatalogue", "К задачам", ShowPuzzles);
            FlowButton("PuzzleReview", "Посмотреть своё решение", ShowPuzzle);
        }
    }


}
