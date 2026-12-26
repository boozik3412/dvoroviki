#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Client
{
    /// <summary>Immutable requested navigation values only; not membership/query authority or a cached board.</summary>
    public sealed class R1RankingNavigation
    {
        private static readonly string[] Scopes = { "home", "yard", "school", "district", "city", "country" };
        private static readonly string[] Categories = { "chalk", "automatics", "varezhka", "adventure" };
        public string Scope { get; }
        public string Community { get; }
        public string Category { get; }
        public string RequestedSeason { get; }
        public bool CurrentSeason => RequestedSeason.Length == 0;
        public R1RankingNavigation(string scope, string community, string category, string? season)
        {
            if (!Scopes.Contains(scope) || !Categories.Contains(category) || !Guid.TryParseExact(community, "D", out _))
                throw new ArgumentException("Unknown ranking navigation context.");
            Scope = scope; Community = community; Category = category; RequestedSeason = season ?? "";
        }
        public R1RankingNavigation ForCategory(string category) => new R1RankingNavigation(Scope, Community, category, RequestedSeason);
        public R1RankingNavigation ForSeason(string? input) => new R1RankingNavigation(Scope, Community, Category, (input ?? "").Trim());
        public string Query => "/v1/leaderboards?scope=" + Uri.EscapeDataString(Scope) + "&community_id=" + Uri.EscapeDataString(Community) +
            "&category=" + Uri.EscapeDataString(Category) + (CurrentSeason ? "" : "&season_id=" + Uri.EscapeDataString(RequestedSeason));
        public string RequestedCaption => CurrentSeason ? "Запрошен текущий сезон сервера." : "Явно выбранный сезон: " + RequestedSeason;
        public string ResolvedCaption(string season) => CurrentSeason ? "Текущий сезон на момент ответа: " + season : "Получен выбранный сезон: " + season;
    }
    public static class R1RankingPresentation
    {
        public static bool ShowRows(Leaderboard board) => board.state == "published";
        public static string Status(string state) => state switch
        {
            "published" => "Опубликованная таблица",
            "small_sample" => "Таблица скрыта: недостаточно участников",
            "policy_pending" => "Публикация ожидает утверждения правил",
            "unpublished" => "Таблица ещё не опубликована",
            _ => "Публикация пока недоступна"
        };
        public static string Explanation(string state) => state switch
        {
            "small_sample" => "Для этого сообщества, категории и сезона пока недостаточно участников. Места не показываются.",
            "policy_pending" => "Сервер пока не разрешил публикацию по правилам этого рейтинга.",
            "unpublished" => "Сервер ещё не опубликовал таблицу этого сезона. Выбранный контекст сохранён.",
            _ => "Подтверждённые строки публикации не получены. Выбранный контекст сохранён."
        };
    }
}
