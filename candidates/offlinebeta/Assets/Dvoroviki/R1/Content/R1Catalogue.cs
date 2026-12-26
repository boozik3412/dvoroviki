#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Client;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Content
{
    public sealed class R1Event
    {
        internal R1Event(JObject document)
        {
            StrictContentJson.Keys(document, "schema_version", "content_version", "locale", "free", "status", "event_id", "event_family", "region_key", "node_order", "payload", "legacy_source");
            StrictContentJson.Common(document);
            Id = StrictContentJson.Text(document["event_id"], 80); Family = StrictContentJson.Text(document["event_family"], 128);
            Region = StrictContentJson.Text(document["region_key"], 80);
            if (Region != "chalk_quarters" && Region != "puddle_islands" && Region != "leaf_city") throw new InvalidDataException("Unknown expedition region.");
            Node = StrictContentJson.Integer(document["node_order"], 1, 4);
            JObject data = StrictContentJson.Obj(document["payload"]);
            StrictContentJson.Keys(data, "schema_version", "fixture_kind", "source_id", "source_id_kind", "source_path", "display_title", "content_status", "editorial_status", "rights_status", "owner_status", "runtime_status", "runtime_schema", "runtime_event_id", "region_label", "region_id", "node_order", "threshold", "progress_resets_between_days", "progress_resets_between_nodes", "prerequisite_text", "panels", "reply_variants", "reply_variants_equivalent", "outcome_text", "guaranteed_finds", "story_fragment", "module_parameters", "module_effect", "opens_once_per", "repeat_grants_find", "additional_xp", "additional_sparks", "editorial_open_questions");
            if (StrictContentJson.Integer(data["schema_version"], 1, 1) != 1 || StrictContentJson.Text(data["fixture_kind"]) != "local_expedition_event" ||
                StrictContentJson.Text(data["source_id"]) != Id || StrictContentJson.Integer(data["node_order"], 1, 4) != Node ||
                StrictContentJson.Boolean(data["runtime_schema"]) || data["runtime_event_id"]!.Type != JTokenType.Null || data["region_id"]!.Type != JTokenType.Null)
                throw new InvalidDataException("Draft event/runtime identity mismatch.");
            if (StrictContentJson.Boolean(data["progress_resets_between_days"]) || StrictContentJson.Boolean(data["progress_resets_between_nodes"]) ||
                !StrictContentJson.Boolean(data["reply_variants_equivalent"]) || StrictContentJson.Boolean(data["repeat_grants_find"]) ||
                StrictContentJson.Text(data["opens_once_per"]) != "profile_region_node") throw new InvalidDataException("Expedition persistence/replay semantics changed.");
            StrictContentJson.Integer(data["additional_xp"], 0, 0); StrictContentJson.Integer(data["additional_sparks"], 0, 0);
            Title = StrictContentJson.Text(data["display_title"]); RegionTitle = StrictContentJson.Text(data["region_label"]);
            JObject threshold = StrictContentJson.Obj(data["threshold"]); StrictContentJson.Keys(threshold, "value", "unit");
            Threshold = StrictContentJson.Integer(threshold["value"], 500, 5000);
            if (Threshold != new[] { 500, 1500, 3000, 5000 }[Node - 1] || StrictContentJson.Text(threshold["unit"]) != "accumulated_weighted_expedition_progress")
                throw new InvalidDataException("Weighted expedition thresholds changed.");
            Panels = Array.AsReadOnly(StrictContentJson.Array(data["panels"], 3, 3).Select((value, index) =>
            { JObject panel = StrictContentJson.Obj(value); StrictContentJson.Keys(panel, "order", "text");
                if (StrictContentJson.Integer(panel["order"], 1, 3) != index + 1) throw new InvalidDataException("Unordered event panels.");
                return StrictContentJson.Text(panel["text"]); }).ToArray());
            Fragment = data["story_fragment"]!.Type == JTokenType.Null ? null : StrictContentJson.Text(data["story_fragment"]);
            if (Node == 4 && Fragment == null) throw new InvalidDataException("Fourth node requires a full story fragment.");
            Choices = Array.AsReadOnly(StrictContentJson.Array(data["reply_variants"], 2, 2).Select((value, index) =>
            { JObject choice = StrictContentJson.Obj(value); StrictContentJson.Keys(choice, "order", "text", "fragment_available");
                if (StrictContentJson.Integer(choice["order"], 1, 2) != index + 1 || StrictContentJson.Boolean(choice["fragment_available"]) != (Fragment != null))
                    throw new InvalidDataException("Event choice changes mechanical availability."); return StrictContentJson.Text(choice["text"]); }).ToArray());
            Outcome = StrictContentJson.Text(data["outcome_text"]);
            Finds = Array.AsReadOnly(StrictContentJson.Array(data["guaranteed_finds"], 0, 12).Select(value =>
            { JObject find = StrictContentJson.Obj(value); StrictContentJson.Keys(find, "category", "item_id", "working_label");
                if (find["item_id"]!.Type != JTokenType.Null) throw new InvalidDataException("Draft item mapping cannot grant a runtime entitlement.");
                return StrictContentJson.Text(find["category"]) + (find["working_label"]!.Type == JTokenType.Null ? string.Empty : ": " + StrictContentJson.Text(find["working_label"])); }).ToArray());
            if (data["module_parameters"]!.Type != JTokenType.Null || data["module_effect"]!.Type != JTokenType.Null) throw new InvalidDataException("Unapproved module powers are not imported.");
        }
        public string Id { get; } public string Family { get; } public string Region { get; } public int Node { get; }
        public string Title { get; } public string RegionTitle { get; } public int Threshold { get; }
        public IReadOnlyList<string> Panels { get; } public IReadOnlyList<string> Choices { get; }
        public string Outcome { get; } public string? Fragment { get; } public IReadOnlyList<string> Finds { get; }
    }
    public sealed class R1Decor
    {
        internal R1Decor(JObject value)
        {
            StrictContentJson.Keys(value, "schema_version", "content_version", "locale", "free", "status", "catalog_id", "runtime_item_id", "title", "description", "placement", "price_sparks", "cash_price", "functional_effect", "source_status");
            StrictContentJson.Common(value);
            Id = StrictContentJson.Text(value["catalog_id"], 80); Title = StrictContentJson.Text(value["title"]); Description = StrictContentJson.Text(value["description"]);
            Placement = StrictContentJson.Text(value["placement"], 32);
            if (!new[] { "floor", "wall", "shelf", "ceiling" }.Contains(Placement) || value["runtime_item_id"]!.Type != JTokenType.Null ||
                StrictContentJson.Text(value["functional_effect"]) != "none" || StrictContentJson.Text(value["source_status"]) != "design_baseline_catalog_draft")
                throw new InvalidDataException("Decor is not a powerless draft catalogue item.");
            PriceSparks = StrictContentJson.Integer(value["price_sparks"], 30, 120);
            if (!new[] { 30, 60, 120 }.Contains(PriceSparks)) throw new InvalidDataException("Unknown baseline decor price.");
            StrictContentJson.Integer(value["cash_price"], 0, 0);
        }
        public string Id { get; } public string Title { get; } public string Description { get; }
        public string Placement { get; } public int PriceSparks { get; }
        public bool RuntimeMappingApproved => false;
    }
    public sealed class R1Catalogue
    {
        public const string ManifestSha256 = "5fa4e5adc98813061d982c1c9c2d80d6fcd5b19313f29c38de0f4de88873ed63";
        private R1Catalogue(List<R1Story> stories, List<R1Puzzle> puzzles, List<R1Event> events, List<R1Decor> decor, int fixtureCases)
        { Stories = stories.AsReadOnly(); Puzzles = puzzles.AsReadOnly(); Events = events.AsReadOnly(); Decor = decor.AsReadOnly(); ValidatedFixtureCases = fixtureCases; }
        public IReadOnlyList<R1Story> Stories { get; }
        public IReadOnlyList<R1Puzzle> Puzzles { get; }
        public IReadOnlyList<R1Event> Events { get; }
        public IReadOnlyList<R1Decor> Decor { get; }
        public int ValidatedFixtureCases { get; }
        public bool IsProductionApproved => false;
        public static R1Catalogue Load(Func<string, byte[]> readRelative)
        {
            JObject manifest = StrictContentJson.Pinned(readRelative("manifest.json"), ManifestSha256);
            if (StrictContentJson.Boolean(manifest["publication_allowed"]) || StrictContentJson.Boolean(manifest["owner_decisions_applied"]))
                throw new InvalidDataException("Unexpected publication/policy admission.");
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal); var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JToken item in StrictContentJson.Array(manifest["file_pins"], 72, 256))
            {
                JObject pin = StrictContentJson.Obj(item); StrictContentJson.Keys(pin, "path", "bytes", "sha256");
                string relative = Relative(StrictContentJson.Text(pin["path"]));
                byte[] bytes = readRelative(relative); string hash = StrictContentJson.Text(pin["sha256"], 64);
                if (bytes.Length != StrictContentJson.Integer(pin["bytes"], 0, 1024 * 1024) || MvpMigration.Hash(bytes) != hash || files.ContainsKey(relative))
                    throw new InvalidDataException("Catalogue file pin/uniqueness mismatch.");
                files.Add(relative, bytes); hashes.Add(relative, hash);
            }
            var stories = new List<R1Story>(); var puzzles = new List<R1Puzzle>(); var events = new List<R1Event>(); var decor = new List<R1Decor>();
            var identities = new HashSet<string>(StringComparer.Ordinal); int fixtures = 0;
            foreach (JToken item in StrictContentJson.Array(manifest["catalogue"], 72, 72))
            {
                JObject entry = StrictContentJson.Obj(item); StrictContentJson.Keys(entry, "kind", "id", "path");
                string kind = StrictContentJson.Text(entry["kind"]), id = StrictContentJson.Text(entry["id"]), relative = Relative(StrictContentJson.Text(entry["path"]));
                if (!identities.Add(kind + ":" + id) || !files.TryGetValue(relative, out byte[]? bytes)) throw new InvalidDataException("Missing/duplicate catalogue item.");
                JObject value = StrictContentJson.Pinned(bytes, hashes[relative]);
                if (kind == "stories")
                { R1Story story = R1Story.Parse(bytes, hashes[relative]); if (story.Id != id) throw new InvalidDataException("Story manifest identity mismatch."); stories.Add(story); }
                else if (kind == "puzzles")
                {
                    R1Puzzle puzzle = R1Puzzle.Parse(bytes, hashes[relative]); if (puzzle.Id != id) throw new InvalidDataException("Puzzle manifest identity mismatch.");
                    JObject cases = StrictContentJson.Obj(value["fixtures"]); StrictContentJson.Keys(cases, "positive", "negative");
                    foreach (string group in new[] { "positive", "negative" }) foreach (JToken test in StrictContentJson.Array(cases[group], 1, 64))
                    {
                        JObject testCase = StrictContentJson.Obj(test); StrictContentJson.Keys(testCase, "id", "answer", "expected", "explanation");
                        string expected = StrictContentJson.Text(testCase["expected"]);
                        if (puzzle.Evaluate(testCase["answer"]!.ToString(Formatting.None)).Kind.ToString().ToLowerInvariant() != expected)
                            throw new InvalidDataException("Pinned puzzle fixture disagreement: " + id + "/" + StrictContentJson.Text(testCase["id"]));
                        fixtures++;
                    }
                    puzzles.Add(puzzle);
                }
                else if (kind == "events") { var valueEvent = new R1Event(value); if (valueEvent.Id != id) throw new InvalidDataException("Event identity mismatch."); events.Add(valueEvent); }
                else if (kind == "decor") { var valueDecor = new R1Decor(value); if (valueDecor.Id != id) throw new InvalidDataException("Decor identity mismatch."); decor.Add(valueDecor); }
                else throw new InvalidDataException("Unknown catalogue kind.");
            }
            if (stories.Count != 12 || stories.Select(x => x.Family).Distinct().Count() != 12 || puzzles.Count != 36 || events.Count != 12 || decor.Count != 12 ||
                new[] { "route", "energy_network", "lyuma_sequence" }.Any(type => puzzles.Count(x => x.Type == type) != 12) ||
                events.Select(x => x.Region).Distinct().Count() != 3 || events.Select(x => x.Region + ":" + x.Node).Distinct().Count() != 12 ||
                new[] { 30, 60, 120 }.Any(price => decor.Count(x => x.PriceSparks == price) != 4)) throw new InvalidDataException("Full R1 catalogue cardinality mismatch.");
            return new R1Catalogue(stories, puzzles, events, decor, fixtures);
        }
        private static string Relative(string path)
        {
            const string prefix = "content/r1-v001/";
            if (!path.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException("Unexpected content namespace.");
            string relative = path.Substring(prefix.Length);
            if (relative.Contains("\\") || relative.Split('/').Any(x => x == ".." || x == "." || x.Length == 0) ||
                !(relative.EndsWith(".json", StringComparison.Ordinal) || relative == "README.md")) throw new InvalidDataException("Unsafe content path.");
            return relative;
        }
    }
}
