#nullable enable
using System;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.Progression;
using UnityEngine;

namespace Dvoroviki.Headquarters.Client
{
    /// <summary>One synthetic-only composition point. Not executed in EditMode.</summary>
    [DisallowMultipleComponent]
    public sealed class HeadquartersB0Composition : MonoBehaviour
    {
        public const string BaselineAssetPath = "Assets/Dvoroviki/Headquarters/Runtime/HeadquartersB0Baseline.json";
        public const string BaselineSha256 = "729dee3a94652f67b611b968621adc20e2beda7760406118d4ced6667f548ac9";
        public const string DemoDirectoryName = "Dvoroviki-Internal-Headquarters-B0";
        private const int MaximumBaselineBytes = 8192;
        private const string BalanceVersion = "balance-0.1.0";
        private const string BalanceBlob = "831de3ba5806c6f760576481eeaf73838e680547";
        private const string BalanceSha256 = "6f72afe709edd159ac683d195413c1aa0d3ac072d75086f482b4b92e0a3689be";
        private const string HeroDocBlob = "73b09aac24485da6c922e54ce081ecaccc90e0f7";
        private const string HeroDocSha256 = "22f983c7e0056611abda3d6eb1e4149618abc58dadf21da06d3e436368a90abd";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        [SerializeField] private HeadquartersB0View? view;
        [SerializeField] private TextAsset? baseline;
        [SerializeField] private Sprite? courtyardV4;
        public int ConfigureAttemptCount { get; private set; }

#if UNITY_EDITOR
        public const string FixtureDirectoryName = "PlayModeFixtures";
        private Guid fixtureNonce;
        private Action<string>? fixtureEnsureDirectory;
        private bool awakeStarted;

        /// <summary>Editor PlayMode only; derives an owned child, never accepts an absolute test root.</summary>
        public void SetOwnedPlayModeFixture(Guid nonce, Action<string>? ensureDirectory = null)
        {
            if (!Application.isPlaying || gameObject.activeInHierarchy || awakeStarted)
                throw new InvalidOperationException("Fixture must be set on an inactive root before Awake.");
            if (nonce == Guid.Empty) throw new ArgumentException("A fresh nonempty fixture nonce is required.", nameof(nonce));
            if (fixtureNonce != Guid.Empty) throw new InvalidOperationException("Fixture is already bound.");
            fixtureNonce = nonce;
            fixtureEnsureDirectory = ensureDirectory;
        }
#endif

        /// <summary>Editor builder only serializes references; it never composes gameplay.</summary>
        public void BindReferences(HeadquartersB0View target, TextAsset rulesAsset, Sprite courtyard)
        {
            view = target ?? throw new ArgumentNullException(nameof(target));
            if (target.gameObject != gameObject) throw new ArgumentException("The B0 view must be on the same scene root.", nameof(target));
            baseline = rulesAsset ?? throw new ArgumentNullException(nameof(rulesAsset));
            courtyardV4 = courtyard ?? throw new ArgumentNullException(nameof(courtyard));
        }

        private void Awake()
        {
#if UNITY_EDITOR
            awakeStarted = true;
#endif
            if (!Application.isPlaying) return;
            HeadquartersB0View? target = GetComponent<HeadquartersB0View>();
            if (target == null)
            {
                Debug.LogError("INTERNAL / SYNTHETIC headquarters composition has no view.");
                return; // No hero or save can be created without an explicit view.
            }
            if (view == null || view.gameObject != gameObject)
            {
                target.ReportCompositionFailure(HeadquartersFailure.NotInitialized,
                    "Экран внутреннего штаба не подключён. Действия недоступны.");
                return;
            }
            if (courtyardV4 == null)
            {
                target.ReportCompositionFailure(HeadquartersFailure.UnsupportedSchema,
                    "Данные внутреннего штаба не проверены. Действия недоступны.");
                return;
            }
            if (!TryBuildRules(baseline == null ? null : baseline.bytes,
                    out HeadquartersRules? rules, out HeadquartersFailure reason))
            {
                target.ReportCompositionFailure(reason,
                    "Данные внутреннего штаба не проверены. Действия недоступны.");
                return;
            }
            target.SetCourtyardV4(courtyardV4);
            try
            {
                if (!TryResolveDemoRoot(Application.persistentDataPath, out string demoRoot))
                {
                    target.ReportCompositionFailure(HeadquartersFailure.StoreFailure,
                        "Локальное сохранение недоступно. Действия заблокированы.");
                    return;
                }
#if UNITY_EDITOR
                if (fixtureNonce != Guid.Empty)
                {
                    string parent = Path.GetFullPath(Path.Combine(demoRoot, FixtureDirectoryName));
                    string owned = Path.GetFullPath(Path.Combine(parent, fixtureNonce.ToString("N")));
                    if (!owned.StartsWith(demoRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                            StringComparison.OrdinalIgnoreCase))
                        throw new SecurityException("Owned PlayMode fixture escaped its synthetic root.");
                    HeadquartersRevealAcknowledgementStore.VerifyPath(owned);
                    demoRoot = owned;
                }
#endif
                // Runtime-only I/O. Source preparation and the Editor builder never call this.
#if UNITY_EDITOR
                if (fixtureEnsureDirectory == null) Directory.CreateDirectory(demoRoot);
                else fixtureEnsureDirectory(demoRoot);
#else
                Directory.CreateDirectory(demoRoot);
#endif
                HeadquartersRevealAcknowledgementStore.VerifyPath(demoRoot);
                ConfigureAttemptCount++;
                target.ConfigureLocalDemo(rules!, new SystemUtcClock(), demoRoot);
            }
            catch (Exception error) when (IsLocalIo(error))
            {
                target.ReportCompositionFailure(HeadquartersFailure.StoreFailure,
                    "Локальное сохранение недоступно. Действия заблокированы.");
            }
        }

        public static bool TryResolveDemoRoot(string persistentDataPath, out string demoRoot)
        {
            demoRoot = string.Empty;
            if (string.IsNullOrWhiteSpace(persistentDataPath) || !Path.IsPathFullyQualified(persistentDataPath))
                return false;
            try
            {
                string trusted = Path.GetFullPath(persistentDataPath);
                if (string.Equals(trusted, Path.GetPathRoot(trusted), StringComparison.OrdinalIgnoreCase))
                    return false;
                HeadquartersRevealAcknowledgementStore.VerifyPath(trusted);
                string candidate = Path.GetFullPath(Path.Combine(trusted, DemoDirectoryName));
                if (!candidate.StartsWith(trusted.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase)) return false;
                HeadquartersRevealAcknowledgementStore.VerifyPath(candidate);
                demoRoot = candidate;
                return true;
            }
            catch (ArgumentException) { return false; } // Invalid trusted platform path, not a new fallback root.
        }

        public static bool TryBuildRules(byte[]? bytes, out HeadquartersRules? rules, out HeadquartersFailure failure)
        {
            rules = null; failure = HeadquartersFailure.UnsupportedSchema;
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumBaselineBytes) return false;
            using (var sha = SHA256.Create())
            {
                string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (!string.Equals(actual, BaselineSha256, StringComparison.Ordinal)) return false;
            }
            try
            {
                BaselineData? data = JsonUtility.FromJson<BaselineData>(StrictUtf8.GetString(bytes));
                if (data == null || data.schema_version != 1 || data.balance_version != BalanceVersion ||
                    data.balance_status != "design_baseline" || data.balance_git_blob != BalanceBlob ||
                    data.balance_sha256 != BalanceSha256 || data.hero_doc_git_blob != HeroDocBlob ||
                    data.hero_doc_sha256 != HeroDocSha256 || data.day_timezone != "UTC" ||
                    data.hero == null || data.steps == null || data.stories == null ||
                    data.puzzles == null || data.active == null || data.automatic == null ||
                    data.care == null || data.headquarters == null || data.steps.bands == null ||
                    data.steps.bands.Length != 3 || data.stories.xp == null ||
                    data.stories.xp.Length != 3 || data.headquarters.trust_milestones == null ||
                    data.headquarters.trust_milestones.Length != 3) return false;
                var bands = new StepBand[data.steps.bands.Length];
                for (int i = 0; i < bands.Length; i++)
                    bands[i] = new StepBand(data.steps.bands[i].count, data.steps.bands[i].quarter_weight);
                var progression = new BalanceRules(data.balance_version,
                    new HeroRules(data.hero.max_level, data.hero.xp_coefficient, data.hero.primary_share_percent),
                    new StepRules(bands, data.steps.xp_divisor, data.steps.sparks_divisor),
                    new StoryRules(data.stories.xp, data.stories.sparks, data.stories.daily_limit,
                        data.stories.catalog_families),
                    new PuzzleRules(data.puzzles.xp, data.puzzles.sparks, data.puzzles.daily_limit,
                        data.puzzles.catalog_unique),
                    new LegacyCompetitionRules(data.active.base_xp, data.active.win_bonus,
                        data.active.draw_bonus, data.active.sparks, data.active.daily_limit),
                    new LegacyCompetitionRules(data.automatic.base_xp, data.automatic.win_bonus,
                        data.automatic.draw_bonus, data.automatic.sparks, data.automatic.daily_limit),
                    new CareRules(data.care.xp, data.care.sparks, data.care.trust_daily_cap));
                HeadquartersData h = data.headquarters;
                rules = new HeadquartersRules(progression, h.need_minimum, h.need_maximum, h.initial_need,
                    TimeSpan.FromMinutes(h.screen_decay_minutes), h.screen_decay_amount,
                    TimeSpan.FromMinutes(h.offline_recovery_minutes), h.offline_satiety_floor,
                    h.offline_energy_target, h.offline_mood_floor, h.feed_increase, h.play_increase,
                    h.clean_increase, h.rest_target, h.trust_per_unique_action, h.care_trust_daily_cap,
                    h.trust_milestones);
                failure = HeadquartersFailure.None;
                return true;
            }
            catch (Exception error) when (error is ArgumentException || error is DecoderFallbackException ||
                error is OverflowException)
            { return false; }
        }

        private static bool IsLocalIo(Exception error) => error is IOException ||
            error is UnauthorizedAccessException || error is SecurityException || error is NotSupportedException;

        [Serializable] private sealed class BaselineData
        {
            public int schema_version = 0;
            public string balance_version = "";
            public string balance_status = "";
            public string balance_git_blob = "";
            public string balance_sha256 = "";
            public string hero_doc_git_blob = "";
            public string hero_doc_sha256 = "";
            public string day_timezone = "";
            public HeroData? hero = null;
            public StepsData? steps = null;
            public StoriesData? stories = null;
            public PuzzlesData? puzzles = null;
            public CompetitionData? active = null;
            public CompetitionData? automatic = null;
            public CareData? care = null;
            public HeadquartersData? headquarters = null;
        }
        [Serializable] private sealed class HeroData
        { public int max_level = 0; public long xp_coefficient = 0; public int primary_share_percent = 0; }
        [Serializable] private sealed class BandData
        { public long count = 0; public int quarter_weight = 0; }
        [Serializable] private sealed class StepsData
        { public BandData[]? bands = null; public long xp_divisor = 0; public long sparks_divisor = 0; }
        [Serializable] private sealed class StoriesData
        { public long[]? xp = null; public long sparks = 0; public int daily_limit = 0; public int catalog_families = 0; }
        [Serializable] private sealed class PuzzlesData
        { public long xp = 0; public long sparks = 0; public int daily_limit = 0; public int catalog_unique = 0; }
        [Serializable] private sealed class CompetitionData
        { public long base_xp = 0; public long win_bonus = 0; public long draw_bonus = 0; public long sparks = 0; public int daily_limit = 0; }
        [Serializable] private sealed class CareData
        { public long xp = 0; public long sparks = 0; public int trust_daily_cap = 0; }
        [Serializable] private sealed class HeadquartersData
        {
            public int need_minimum = 0, need_maximum = 0, initial_need = 0, screen_decay_minutes = 0, screen_decay_amount = 0;
            public int offline_recovery_minutes = 0, offline_satiety_floor = 0, offline_energy_target = 0, offline_mood_floor = 0;
            public int feed_increase = 0, play_increase = 0, clean_increase = 0, rest_target = 0, trust_per_unique_action = 0;
            public int care_trust_daily_cap = 0;
            public int[]? trust_milestones = null;
        }
    }
}
