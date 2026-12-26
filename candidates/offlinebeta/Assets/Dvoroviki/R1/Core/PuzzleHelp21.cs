#nullable enable
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    // Two local thresholds only; no answer history, identity, rewards or server authority.
    public sealed class PuzzleHelp21
    {
        private PuzzleHelp21(int hints, int mistakes, bool canSave)
        { Hints = hints; Mistakes = mistakes; CanSave = canSave; }
        public int Hints { get; }
        public int Mistakes { get; }
        public bool CanSave { get; }
        public bool WalkthroughAvailable => CanSave && Mistakes == 3;
        public static PuzzleHelp21 Progress(int hints, int mistakes)
        {
            if (hints < 0 || mistakes < 0) throw new ArgumentOutOfRangeException("puzzle_help");
            return new PuzzleHelp21(Math.Min(2, hints), Math.Min(3, mistakes), true);
        }
        public static PuzzleHelp21 Read(JToken? record)
        {
            if (record == null) return Progress(0, 0);
            if (!(record is JObject value) || !(value["answer"] is JObject) || value["solved"]?.Type != JTokenType.Boolean)
                return new PuzzleHelp21(0, 0, false);
            JToken? version = value["content_version"];
            if (version != null && (version.Type != JTokenType.String || (string?)version != LocalContentResume20.ContentVersion))
                return new PuzzleHelp21(0, 0, false);
            if (value.Property("help21") == null) return Progress(0, 0); // Legacy read, no eager migration/write.
            if (version == null || !(value["help21"] is JObject help) ||
                !help.Properties().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(new[] {"hints","mistakes","schema"}) ||
                LocalContentResume20.Number(help["schema"]) != 1)
                return new PuzzleHelp21(0, 0, false);
            long? hints = LocalContentResume20.Number(help["hints"]), mistakes = LocalContentResume20.Number(help["mistakes"]);
            if (!hints.HasValue || hints.Value < 0 || hints.Value > 2 || !mistakes.HasValue || mistakes.Value < 0 || mistakes.Value > 3)
                return new PuzzleHelp21(0, 0, false);
            return Progress((int)hints.Value, (int)mistakes.Value);
        }
        public static PuzzleHelp21 Merge(PuzzleHelp21 saved, PuzzleHelp21 requested)
        {
            if (!saved.CanSave || !requested.CanSave) throw new InvalidDataException("Unsupported puzzle help retained.");
            return Progress(Math.Max(saved.Hints, requested.Hints), Math.Max(saved.Mistakes, requested.Mistakes));
        }
        public JObject Encode()
        {
            if (!CanSave) throw new InvalidDataException("Unsupported puzzle help retained.");
            return new JObject { ["schema"] = 1, ["hints"] = Hints, ["mistakes"] = Mistakes };
        }
    }
}
