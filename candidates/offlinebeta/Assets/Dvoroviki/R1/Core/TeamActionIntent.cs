#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Wire;

namespace Dvoroviki.R1.Client
{
    public static class TeamProfileReadback
    {
        public const string SchemaSha256 = "a7fd5fe9faa613a98bf0e6d4b2e701a894b7bde4432fecea30e31510e11d74d3";
        public const string UnavailableMessage = "Сервер не подтвердил актуальный состав и экипировку. Новый выбор не отправляется; сохранения и ожидающие результаты не удалены.";
        // Only called on the new codec-validated, authenticated GET result, never CachedProfile.
        public static void Require(ProfileState fresh, string expectedProfile, long minimumRevision, string validatedSchema)
        {
            if (validatedSchema != SchemaSha256 || fresh.profile_key != expectedProfile || fresh.revision < minimumRevision ||
                fresh.equipped_item_ids == null || fresh.equipped_item_ids.Length > 6 ||
                fresh.equipped_item_ids.Any(x => x == null || x.Length > 80))
                throw new InvalidDataException("Authoritative paired profile/equipment readback unavailable.");
        }
    }
    public enum TeamSelectionState { ProfileChanged, HeroUnavailable, StaleProfile, AlreadyActive, EquipmentUnknown, Ready }
    public sealed class TeamHeroIntent
    {
        private readonly string profileKey, heroId, archetype;
        public TeamHeroIntent(string profileKey, string heroId, string archetype, long minimumRevision = 0)
        { this.profileKey = profileKey; this.heroId = heroId; this.archetype = archetype; MinimumRevision = minimumRevision; }
        public long MinimumRevision { get; }
        public TeamSelectionState Inspect(ProfileState fresh)
        {
            if (fresh.profile_key != profileKey) return TeamSelectionState.ProfileChanged;
            if (fresh.revision < MinimumRevision) return TeamSelectionState.StaleProfile;
            if (fresh.heroes.Count(x => x.hero_id == heroId && x.archetype == archetype) != 1) return TeamSelectionState.HeroUnavailable;
            if (fresh.equipped_item_ids == null) return TeamSelectionState.EquipmentUnknown;
            return fresh.active_hero_id == heroId ? TeamSelectionState.AlreadyActive : TeamSelectionState.Ready;
        }
        public Loadout PrepareLoadout(ProfileState fresh, string validatedSchema, string commandId)
        {
            TeamProfileReadback.Require(fresh, profileKey, MinimumRevision, validatedSchema);
            if (Inspect(fresh) != TeamSelectionState.Ready) throw new InvalidDataException("Original hero intent is no longer actionable.");
            if (!Guid.TryParseExact(commandId, "D", out Guid id) || id == Guid.Empty) throw new ArgumentException("Fresh command ID required.", nameof(commandId));
            return new Loadout {
                command_id = commandId, expected_revision = fresh.revision,
                hero_ids = fresh.heroes.Select(x => x.hero_id).ToArray(), active_hero_id = heroId,
                // An authoritative [] stays []; a nonempty selection stays in its returned order.
                equipped_item_ids = (string[])fresh.equipped_item_ids.Clone()
            };
        }
        public bool MatchesSelectionResult(ProfileState actual, Loadout submitted) =>
            actual.profile_key == profileKey && actual.revision > submitted.expected_revision &&
            actual.active_hero_id == heroId && actual.heroes.Count(x => x.hero_id == heroId && x.archetype == archetype) == 1 &&
            actual.equipped_item_ids != null && actual.equipped_item_ids.SequenceEqual(submitted.equipped_item_ids, StringComparer.Ordinal);
    }
    public sealed class TeamRecruitIntent
    {
        private readonly string profileKey;
        public TeamRecruitIntent(string profileKey, string archetype) { this.profileKey = profileKey; Archetype = archetype; }
        public string Archetype { get; }
        private bool Known => Archetype == "impulse" || Archetype == "bastion" || Archetype == "glyph";
        public bool Eligible(ProfileState fresh) => Known && fresh.profile_key == profileKey &&
            (fresh.heroes.Length == 1 || fresh.heroes.Length == 2) && !fresh.heroes.Any(x => x.archetype == Archetype) &&
            fresh.meaningful_days >= 7 && fresh.heroes.Any(x => x.level >= (fresh.heroes.Length == 1 ? 4 : 6));
        public string Explanation(ProfileState fresh)
        {
            if (fresh.profile_key != profileKey) return "Профиль изменился. Открой команду заново.";
            if (!Known) return "Этот герой недоступен.";
            if (fresh.heroes.Any(x => x.archetype == Archetype)) return "Уже в команде.";
            if (fresh.heroes.Length >= 3) return "В команде уже три героя.";
            if (fresh.heroes.Length == 0) return "Состав ещё не получен. Обнови команду.";
            long level = fresh.heroes.Length == 1 ? 4 : 6;
            return "нужно L" + level + " и 7 содержательных дней. Сейчас: L" + fresh.heroes.Max(x => x.level) + ", дней " + fresh.meaningful_days + ".";
        }
        public bool MatchesResult(ProfileState actual) => actual.profile_key == profileKey && Known &&
            actual.heroes.Count(x => x.archetype == Archetype) == 1;
    }
}
