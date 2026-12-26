#nullable enable
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Client;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        // Display helpers only: the existing TryContentTicket/ReadingPage code still chooses the page.
        private static string ReadingPresentationName(R1Story.Presentation value) =>
            value.AgeBand == "7-9" ? "Короткая подача" : "Подробная подача";
        private void ReadStoryBookmark(R1Story item, JToken? bookmark, out bool completed,
            out R1Story.Presentation? saved, out int? savedPage)
        {
            LocalContentResume20 resume=LocalContentResume20.Story(item,bookmark);
            completed=resume.State==LocalResumeState20.Completed;
            saved=resume.Presentation==null ? null : item.Presentations.FirstOrDefault(x=>x.Id==resume.Presentation);
            savedPage=resume.State==LocalResumeState20.Ready ? resume.Page : (int?)null;
        }
        private static string ReadingBookmarkCaption(bool completed, bool exists, R1Story.Presentation? saved, int? savedPage)
        {
            if (completed) return "Прочитано на устройстве · можно перечитать";
            if (!exists) return "Ещё не начато · выбери удобную подачу";
            if (saved == null) return "Закладка относится к другой подаче или версии. Запись сохранена; можно выбрать другую историю.";
            if (!savedPage.HasValue) return "Не удалось прочитать страницу закладки. Сохранённая запись не изменена.";
            return "Закладка · " + ReadingPresentationName(saved) + " · " + (savedPage.Value + 1) + " / " + saved.Pages.Count + " страниц";
        }
        private static string ReadingChoiceCaption(R1Story.Presentation value, bool completed, string? savedId, int? savedPage, bool networkChoice)
        {
            if (networkChoice) return "Начать с первой страницы · " + value.Pages.Count + " стр. · с проверкой результата";
            if (completed) return "Перечитать с начала · " + value.Pages.Count + " стр.";
            if (savedId == value.Id)
                return savedPage.HasValue ? "Продолжить · страница " + (savedPage.Value + 1) + " / " + value.Pages.Count
                    : "Открыть · страницу закладки пока не удалось подтвердить";
            return "Начать с первой страницы · " + value.Pages.Count + " стр.";
        }
        private string ReadingModeCaption() => ReadingPresentationName(presentation!) +
            (ticket != null ? " · текущее сетевое прохождение" : " · чтение без сети и награды");
    }
}
