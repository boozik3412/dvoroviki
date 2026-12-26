#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Content
{
    public sealed class R1Story
    {
        public sealed class Page
        {
            internal Page(string id, string text) { Id = id; Text = text; }
            public string Id { get; } public string Text { get; }
        }
        public sealed class Option
        {
            internal Option(string id, string text, bool correct, string explanation)
            { Id = id; Text = text; Correct = correct; Explanation = explanation; }
            public string Id { get; } public string Text { get; }
            public bool Correct { get; } public string Explanation { get; }
        }
        public sealed class Presentation
        {
            internal Presentation(JObject value, string storyId, string expectedBand)
            {
                StrictContentJson.Keys(value, "presentation_id", "age_band", "version", "source_kind", "pages", "factual_question", "open_question", "reactions");
                Id = StrictContentJson.Text(value["presentation_id"], 100);
                AgeBand = StrictContentJson.Text(value["age_band"], 16);
                if (AgeBand != expectedBand || StrictContentJson.Text(value["version"]) != "r1-v001" || Id != storyId + ":" + AgeBand + ":r1-v001")
                    throw new InvalidDataException("Presentation identity/version mismatch.");
                string kind = StrictContentJson.Text(value["source_kind"]);
                if (kind != "authored_draft" && kind != "adapted_draft" && kind != "legacy_unchanged") throw new InvalidDataException("Unknown source kind.");
                Page[] pages = StrictContentJson.Array(value["pages"], 4, 6).Select((item, index) =>
                {
                    JObject page = StrictContentJson.Obj(item); StrictContentJson.Keys(page, "id", "order", "text");
                    string id = StrictContentJson.Text(page["id"], 16);
                    if (id != "page-0" + (index + 1) || StrictContentJson.Integer(page["order"], 1, 6) != index + 1)
                        throw new InvalidDataException("Unordered story pages.");
                    return new Page(id, StrictContentJson.Text(page["text"]));
                }).ToArray();
                Pages = Array.AsReadOnly(pages);
                JObject factual = StrictContentJson.Obj(value["factual_question"]);
                StrictContentJson.Keys(factual, "prompt", "options");
                FactualPrompt = StrictContentJson.Text(factual["prompt"]);
                Option[] options = StrictContentJson.Array(factual["options"], 3, 3).Select(item =>
                {
                    JObject option = StrictContentJson.Obj(item); StrictContentJson.Keys(option, "id", "text", "is_correct", "explanation");
                    return new Option(StrictContentJson.Text(option["id"], 1), StrictContentJson.Text(option["text"]),
                        StrictContentJson.Boolean(option["is_correct"]), StrictContentJson.Text(option["explanation"]));
                }).ToArray();
                if (options.Count(x => x.Correct) != 1 || !new HashSet<string>(options.Select(x => x.Id)).SetEquals(new[] { "A", "B", "C" }))
                    throw new InvalidDataException("Factual choices must have one explained correct answer.");
                FactualOptions = Array.AsReadOnly(options);
                JObject personal = StrictContentJson.Obj(value["open_question"]);
                StrictContentJson.Keys(personal, "prompt", "optional", "skippable", "answer_storage", "graded");
                if (!StrictContentJson.Boolean(personal["optional"]) || !StrictContentJson.Boolean(personal["skippable"]) ||
                    StrictContentJson.Boolean(personal["graded"]) || StrictContentJson.Text(personal["answer_storage"]) != "none")
                    throw new InvalidDataException("Personal reflection must be optional, ungraded and unrecorded.");
                PersonalPrompt = StrictContentJson.Text(personal["prompt"]);
                JObject reactions = StrictContentJson.Obj(value["reactions"]);
                StrictContentJson.Keys(reactions, "selected", "after_correct", "after_explanation", "after_skip_open", "evening");
                SelectedReaction = StrictContentJson.Text(reactions["selected"]);
                CorrectReaction = StrictContentJson.Text(reactions["after_correct"]);
                ExplanationReaction = StrictContentJson.Text(reactions["after_explanation"]);
                FinishedReaction = StrictContentJson.Text(reactions["after_skip_open"]);
                EveningReaction = StrictContentJson.Text(reactions["evening"]);
            }
            public string Id { get; }
            public string AgeBand { get; }
            public IReadOnlyList<Page> Pages { get; }
            public string FactualPrompt { get; }
            public IReadOnlyList<Option> FactualOptions { get; }
            public string PersonalPrompt { get; }
            public string PersonalAnswerStorage => "none";
            public string SelectedReaction { get; }
            public string CorrectReaction { get; }
            public string ExplanationReaction { get; }
            public string FinishedReaction { get; }
            public string EveningReaction { get; }
        }
        private R1Story(JObject document)
        {
            StrictContentJson.Keys(document, "schema_version", "content_version", "locale", "free", "status", "story_id", "content_id", "story_family", "title", "presentations", "legacy_source");
            StrictContentJson.Common(document);
            Id = StrictContentJson.Text(document["story_id"], 16);
            if (!System.Text.RegularExpressions.Regex.IsMatch(Id, "^STORY-0(0[1-9]|1[0-2])$")) throw new InvalidDataException("Unknown story ID.");
            ContentId = StrictContentJson.Text(document["content_id"], 128);
            Family = StrictContentJson.Text(document["story_family"], 128);
            Title = StrictContentJson.Text(document["title"], 200);
            string[] legacyIds = { "STORY-001", "STORY-002", "STORY-003" };
            string[] legacyFamilies = { "story_bridge", "story_lights", "story_second" };
            int legacy = Array.IndexOf(legacyIds, Id);
            if (legacy >= 0 && (ContentId != legacyFamilies[legacy] || Family != legacyFamilies[legacy]))
                throw new InvalidDataException("Original story lifetime novelty identity changed.");
            JArray presentations = StrictContentJson.Array(document["presentations"], 2, 2);
            Presentations = Array.AsReadOnly(new[] { new Presentation(StrictContentJson.Obj(presentations[0]), Id, "7-9"),
                new Presentation(StrictContentJson.Obj(presentations[1]), Id, "10-12") });
        }
        public string Id { get; }
        public string ContentId { get; }
        public string Family { get; }
        public string Title { get; }
        public IReadOnlyList<Presentation> Presentations { get; }
        public bool IsProductionApproved => false;
        public static R1Story Parse(byte[] bytes, string hash) => new R1Story(StrictContentJson.Pinned(bytes, hash));
    }
}
