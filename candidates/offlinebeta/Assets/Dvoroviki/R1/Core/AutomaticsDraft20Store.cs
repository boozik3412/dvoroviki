#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    public enum AutomaticsDraft20State { Empty, Loaded, Unsupported, Damaged, Unavailable }

    public sealed class AutomaticsDraft20Record
    {
        internal readonly JObject? Original;
        internal readonly R1LocalProfile Profile;
        public AutomaticsDraft20State State { get; }
        public AutomaticsBlueprint? Blueprint { get; }
        public bool CanWrite => State == AutomaticsDraft20State.Empty || State == AutomaticsDraft20State.Loaded;
        public string Message => State switch
        {
            AutomaticsDraft20State.Empty => "Черновика пока нет. Собери робота и сохрани его на этом устройстве.",
            AutomaticsDraft20State.Loaded => "Черновик этого профиля открыт. Изменения сохраняются на устройстве.",
            AutomaticsDraft20State.Unsupported => "Сохранённый черновик относится к другой версии. Он оставлен без изменений; автоматически заменить его нельзя.",
            AutomaticsDraft20State.Damaged => "Сохранённый черновик не удалось разобрать. Запись оставлена без изменений; другие сохранения не затронуты.",
            _ => "Черновик сейчас недоступен. Сохранения не удалены. Вернись и попробуй открыть мастерскую позже."
        };
        internal AutomaticsDraft20Record(R1LocalProfile profile, AutomaticsDraft20State state, JObject? original, AutomaticsBlueprint? blueprint)
        { Profile = profile; State = state; Original = original == null ? null : (JObject)original.DeepClone(); Blueprint = blueprint; }
    }

    /// <summary>Only local free modules/cards. Uses existing protected per-slot atomic records, never auth/outbox/rewards.</summary>
    public sealed class AutomaticsDraft20Store
    {
        public const string RecordName = "automatics-local-draft20";
        private readonly R1LocalProfile profile;
        public AutomaticsDraft20Store(R1LocalProfile profile) { this.profile = profile ?? throw new ArgumentNullException(nameof(profile)); }

        public AutomaticsDraft20Record Load()
        {
            JObject? saved;
            try { saved = profile.ReadFeatureRecord(RecordName); }
            catch (Exception error) when (StorageError(error))
            { return new AutomaticsDraft20Record(profile, AutomaticsDraft20State.Unavailable, null, null); }
            if (saved == null) return new AutomaticsDraft20Record(profile, AutomaticsDraft20State.Empty, null, R1AutomaticsProgram.Default());
            try
            {
                StrictContentJson.Keys(saved, "schema", "slot", "rules_version", "content_version", "blueprint");
                if (saved["schema"]?.Type != JTokenType.Integer || saved["schema"]!.Value<long>() != 1 ||
                    saved["rules_version"]?.Type != JTokenType.String || saved["content_version"]?.Type != JTokenType.String)
                    return new AutomaticsDraft20Record(profile, AutomaticsDraft20State.Unsupported, saved, null);
                if (saved["slot"]?.Type != JTokenType.String || saved["slot"]!.Value<string>() != profile.Slot)
                    throw new InvalidDataException("Local draft slot mismatch.");
                if (saved["rules_version"]!.Value<string>() != WireContractPin.AutomaticsRules ||
                    saved["content_version"]!.Value<string>() != R1Catalogue.ManifestSha256)
                    return new AutomaticsDraft20Record(profile, AutomaticsDraft20State.Unsupported, saved, null);
                return new AutomaticsDraft20Record(profile, AutomaticsDraft20State.Loaded, saved, ReadBlueprint(saved["blueprint"]));
            }
            catch (Exception error) when (StorageError(error))
            { return new AutomaticsDraft20Record(profile, AutomaticsDraft20State.Damaged, saved, null); }
        }

        public AutomaticsDraft20Record Save(AutomaticsDraft20Record expected, AutomaticsBlueprint blueprint)
        {
            if (!ReferenceEquals(expected.Profile, profile) || !expected.CanWrite)
                throw new InvalidDataException("Этот черновик нельзя заменить: исходная запись сохранена.");
            // No normalization on read/save: a removed module or invalid threshold
            // remains visible and recoverable until the player explicitly repairs it.
            AutomaticsBlueprint copy = ReadBlueprint(JObject.FromObject(blueprint));
            JObject? current = profile.ReadFeatureRecord(RecordName);
            if (!JToken.DeepEquals(current, expected.Original))
                throw new InvalidDataException("Черновик уже изменился. Открой мастерскую заново; новая запись сохранена.");
            var record = new JObject { ["schema"] = 1, ["slot"] = profile.Slot,
                ["rules_version"] = WireContractPin.AutomaticsRules, ["content_version"] = R1Catalogue.ManifestSha256,
                ["blueprint"] = JObject.FromObject(copy) };
            profile.WriteFeatureRecord(RecordName, record);
            return new AutomaticsDraft20Record(profile, AutomaticsDraft20State.Loaded, record, copy);
        }

        public static AutomaticsBlueprint Copy(AutomaticsBlueprint blueprint) => ReadBlueprint(JObject.FromObject(blueprint));
        private static AutomaticsBlueprint ReadBlueprint(JToken? token)
        {
            if (!(token is JObject value)) throw new InvalidDataException("Draft object required.");
            StrictContentJson.Keys(value, "modules", "cards");
            if (!(value["modules"] is JArray modules) || modules.Count > 8 ||
                !(value["cards"] is JArray cards) || cards.Count != 2)
                throw new InvalidDataException("Bounded module list and two cards required.");
            string Text(JToken? item)
            {
                if (item?.Type != JTokenType.String) throw new InvalidDataException("Draft token required.");
                string text = item.Value<string>()!;
                if (text.Length < 1 || text.Length > 48 || text.Any(c => !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_'))
                    throw new InvalidDataException("Bounded draft identifier required.");
                return text;
            }
            var program = new AutomaticsCard[2];
            for (int index = 0; index < 2; index++)
            {
                if (!(cards[index] is JObject card)) throw new InvalidDataException("Card object required.");
                StrictContentJson.Keys(card, "condition", "threshold", "action");
                program[index] = new AutomaticsCard { condition = Text(card["condition"]), action = Text(card["action"]),
                    threshold = StrictContentJson.Integer(card["threshold"], -1000, 1000) };
            }
            return new AutomaticsBlueprint { modules = modules.Select(Text).ToArray(), cards = program };
        }
        private static bool StorageError(Exception error) => error is InvalidDataException || error is IOException || error is UnauthorizedAccessException ||
            error is ArgumentException || error is JsonException || error is InvalidOperationException || error is OverflowException ||
            error is FormatException || error is System.ComponentModel.Win32Exception || error is System.Security.Cryptography.CryptographicException;
    }

    /// <summary>Extra match identity fence; authoritative existing Editable/Submit/send guards remain mandatory.</summary>
    public static class AutomaticsDraft20Apply
    {
        public static bool Allowed(MatchSnapshot? state, string expectedMatch, long expectedSeat, string rules,
            bool connected, bool fresh, bool pending, AutomaticsBlueprint? blueprint) =>
            !string.IsNullOrEmpty(expectedMatch) && state != null && state.match_id == expectedMatch && state.self_seat == expectedSeat &&
            rules == WireContractPin.AutomaticsRules && state.automatics?.rules_version == WireContractPin.AutomaticsRules &&
            R1AutomaticsMatchView.Editable(state, connected, fresh, pending) && R1AutomaticsProgram.Check(blueprint).Valid;
    }
}
