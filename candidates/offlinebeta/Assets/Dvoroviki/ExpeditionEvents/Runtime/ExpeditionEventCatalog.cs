#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Dvoroviki.ExpeditionEvents.Client
{
    public sealed class ExpeditionEventCard
    {
        private readonly string[] panels;
        private readonly string[] replies;
        private readonly string[] categories;
        private readonly string[] workingLabels;

        internal ExpeditionEventCard(string sourceId, string title, string prerequisite,
            int nodeOrder, long threshold, string[] panels, string[] replies,
            string outcome, string[] categories, string[] workingLabels, string fragment)
        {
            SourceId = sourceId; Title = title; Prerequisite = prerequisite;
            NodeOrder = nodeOrder; Threshold = threshold;
            this.panels = (string[])(panels ?? throw new ArgumentNullException(nameof(panels))).Clone();
            this.replies = (string[])(replies ?? throw new ArgumentNullException(nameof(replies))).Clone();
            Outcome = outcome;
            this.categories = (string[])(categories ?? throw new ArgumentNullException(nameof(categories))).Clone();
            this.workingLabels = (string[])(workingLabels ??
                throw new ArgumentNullException(nameof(workingLabels))).Clone();
            Fragment = fragment;
        }
        public string SourceId { get; }
        public string Title { get; }
        public string Prerequisite { get; }
        public int NodeOrder { get; }
        public long Threshold { get; }
        public string[] Panels => (string[])panels.Clone();
        public string[] Replies => (string[])replies.Clone();
        public string Outcome { get; }
        public string[] Categories => (string[])categories.Clone();
        public string[] WorkingLabels => (string[])workingLabels.Clone();
        public string Fragment { get; }
        public bool HasFragment => Fragment.Length != 0;
        public long AdditionalXp => 0;
        public long AdditionalSparks => 0;
    }

    /// <summary>Byte-pinned local editorial sources, not a wire schema or an award contract.</summary>
    public static class ExpeditionEventCatalog
    {
        public const string ThresholdUnit = "accumulated_weighted_expedition_progress";
        public const string ResourcePrefix = "ExpeditionEvents/";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly string[] Names = { "event500", "event1500", "event3000", "event5000" };
        private static readonly string[] SourceIds = { "EVENT-001", "DV-CONTENT002-E1500",
            "DV-CONTENT002-E3000", "DV-CONTENT002-E5000" };
        private static readonly long[] Thresholds = { 500, 1500, 3000, 5000 };
        private static readonly string[] Digests = {
            "2124cc39b77e783e22e683c6c2d0aa555a5eaf6d3d5e5fa9c8c99e343598e031",
            "f90fd38a263f8c2061395ce5023f33f1b3e49daaae624f5ab71f5f1dc72da033",
            "572b0b6c78a1ea8fb2ab62151d198d93815c12099b165d93c25a6f889f2b1e2c",
            "0ca9ca66ab85801866c62c5de9e6e40faffc9aa0737cb90c8822e7aa6735b3f0"
        };

        public static ExpeditionEventCard[] LoadPinned()
        {
            var cards = new ExpeditionEventCard[Names.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                TextAsset asset = Resources.Load<TextAsset>(ResourcePrefix + Names[i]);
                if (asset == null) throw new InvalidDataException("Pinned event resource is missing: " + Names[i]);
                cards[i] = ReadPinned(Names[i], asset.bytes);
            }
            return cards;
        }

        public static ExpeditionEventCard ReadPinned(string resourceName, byte[] bytes)
        {
            int index = Array.IndexOf(Names, resourceName);
            if (index < 0 || bytes == null || bytes.Length == 0 || bytes.Length > 8192)
                throw new InvalidDataException("Unknown or absent local event source.");
            using (var sha = SHA256.Create())
            {
                string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                    .ToLowerInvariant();
                if (!string.Equals(actual, Digests[index], StringComparison.Ordinal))
                    throw new InvalidDataException("Local event bytes differ from accepted source: " + resourceName);
            }
            EventDto? dto;
            try { dto = JsonUtility.FromJson<EventDto>(StrictUtf8.GetString(bytes)); }
            catch (Exception error) when (error is ArgumentException || error is DecoderFallbackException)
            { throw new InvalidDataException("Pinned event JSON cannot be parsed.", error); }
            if (dto == null || dto.schema_version != 1 || dto.fixture_kind != "local_expedition_event" ||
                dto.source_id != SourceIds[index] || dto.node_order != index + 1 ||
                dto.threshold == null || dto.threshold.value != Thresholds[index] ||
                dto.threshold.unit != ThresholdUnit || dto.runtime_schema ||
                dto.region_label != "Меловые кварталы" || dto.content_status != "draft" ||
                dto.editorial_status != "editorial_pending" ||
                dto.rights_status != "rights_review_pending" ||
                dto.owner_status != "owner_acceptance_pending" || dto.runtime_status != "NOT_RUN" ||
                dto.progress_resets_between_days || dto.progress_resets_between_nodes ||
                dto.additional_xp != 0 || dto.additional_sparks != 0 ||
                dto.repeat_grants_find || !dto.reply_variants_equivalent ||
                dto.opens_once_per != "profile_region_node" ||
                dto.panels == null || dto.panels.Length != 3 ||
                dto.reply_variants == null || dto.reply_variants.Length != 2 ||
                dto.guaranteed_finds == null || dto.guaranteed_finds.Length != (index == 3 ? 2 : 1) ||
                string.IsNullOrWhiteSpace(dto.display_title) ||
                string.IsNullOrWhiteSpace(dto.prerequisite_text) ||
                string.IsNullOrWhiteSpace(dto.outcome_text))
                throw new InvalidDataException("Pinned event fields are not the accepted local contract.");
            var panels = new string[3];
            for (int i = 0; i < panels.Length; i++)
            {
                if (dto.panels[i] == null || dto.panels[i].order != i + 1 ||
                    string.IsNullOrWhiteSpace(dto.panels[i].text))
                    throw new InvalidDataException("Pinned event panel is invalid.");
                panels[i] = dto.panels[i].text;
            }
            var replies = new string[2];
            for (int i = 0; i < replies.Length; i++)
            {
                if (dto.reply_variants[i] == null || dto.reply_variants[i].order != i + 1 ||
                    string.IsNullOrWhiteSpace(dto.reply_variants[i].text) ||
                    dto.reply_variants[i].fragment_available != (index == 3))
                    throw new InvalidDataException("Pinned event reply is invalid.");
                replies[i] = dto.reply_variants[i].text;
            }
            var categories = new string[dto.guaranteed_finds.Length];
            var labels = new string[categories.Length];
            for (int i = 0; i < categories.Length; i++)
            {
                if (dto.guaranteed_finds[i] == null ||
                    string.IsNullOrWhiteSpace(dto.guaranteed_finds[i].category))
                    throw new InvalidDataException("Pinned event find category is invalid.");
                categories[i] = dto.guaranteed_finds[i].category;
                labels[i] = dto.guaranteed_finds[i].working_label ?? string.Empty;
            }
            string fragment = dto.story_fragment ?? string.Empty;
            if ((index == 3) != (fragment.Length > 0) ||
                index == 0 && dto.outcome_text != panels[2])
                throw new InvalidDataException("Pinned event outcome/fragment is invalid.");
            return new ExpeditionEventCard(dto.source_id, dto.display_title,
                dto.prerequisite_text, dto.node_order, dto.threshold.value,
                panels, replies, dto.outcome_text, categories, labels, fragment);
        }

        [Serializable] private sealed class ThresholdDto
        { public long value; public string unit = string.Empty; }
        [Serializable] private sealed class PanelDto
        { public int order; public string text = string.Empty; }
        [Serializable] private sealed class ReplyDto
        { public int order; public string text = string.Empty; public bool fragment_available; }
        [Serializable] private sealed class FindDto
        { public string category = string.Empty; public string? working_label; }
        [Serializable] private sealed class EventDto
        {
            public int schema_version;
            public string fixture_kind = string.Empty, source_id = string.Empty;
            public string display_title = string.Empty, region_label = string.Empty;
            public string content_status = string.Empty, editorial_status = string.Empty;
            public string rights_status = string.Empty, owner_status = string.Empty;
            public string runtime_status = string.Empty, opens_once_per = string.Empty;
            public bool runtime_schema, progress_resets_between_days, progress_resets_between_nodes;
            public bool reply_variants_equivalent, repeat_grants_find;
            public int node_order;
            public long additional_xp, additional_sparks;
            public string prerequisite_text = string.Empty, outcome_text = string.Empty;
            public string? story_fragment;
            public ThresholdDto? threshold;
            public PanelDto[]? panels;
            public ReplyDto[]? reply_variants;
            public FindDto[]? guaranteed_finds;
        }
    }
}
