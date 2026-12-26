#nullable enable
#if UNITY_EDITOR || DV_OFFLINE_MVP
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Dvoroviki.ExpeditionEvents.Client
{
    /// <summary>Private technical bookmark v1; never stores progress, confirmation or rewards.</summary>
    public sealed class ExpeditionEventReaderState
    {
        public const int LocalVersion = 1;
        public const string SourceVersion = "expedition-events-source-v001";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly string[] SourceIds = { "EVENT-001", "DV-CONTENT002-E1500",
            "DV-CONTENT002-E3000", "DV-CONTENT002-E5000" };
        private static readonly string[] SourceHashes = {
            "2124cc39b77e783e22e683c6c2d0aa555a5eaf6d3d5e5fa9c8c99e343598e031",
            "f90fd38a263f8c2061395ce5023f33f1b3e49daaae624f5ab71f5f1dc72da033",
            "572b0b6c78a1ea8fb2ab62151d198d93815c12099b165d93c25a6f889f2b1e2c",
            "0ca9ca66ab85801866c62c5de9e6e40faffc9aa0737cb90c8822e7aa6735b3f0"
        };
        private readonly bool[] seen;

        internal ExpeditionEventReaderState(TechnicalEventSlot slot, string sourceId,
            string sourceHash, TechnicalEventPage page, int replyIndex,
            float scrollNormalized, bool[] seen, long revision)
        {
            Slot = slot; SourceId = sourceId; SourceSha256 = sourceHash;
            Page = page; ReplyIndex = replyIndex; ScrollNormalized = scrollNormalized;
            this.seen = seen == null ? throw new ArgumentNullException(nameof(seen)) :
                (bool[])seen.Clone();
            Revision = revision;
            Validate();
        }

        public TechnicalEventSlot Slot { get; }
        public string SourceId { get; }
        public string SourceSha256 { get; }
        public TechnicalEventPage Page { get; }
        public int ReplyIndex { get; }
        public float ScrollNormalized { get; }
        public bool[] Seen => (bool[])seen.Clone();
        public long Revision { get; }
        public int EventIndex => SourceId.Length == 0 ? -1 : Array.IndexOf(SourceIds, SourceId);

        public static ExpeditionEventReaderState Empty(TechnicalEventSlot slot) =>
            new ExpeditionEventReaderState(slot, string.Empty, string.Empty,
                TechnicalEventPage.Catalogue, -1, 1f, new bool[4], 0);

        internal static string SourceIdFor(int index) =>
            index >= 0 && index < SourceIds.Length ? SourceIds[index] :
                throw new ArgumentOutOfRangeException(nameof(index));

        internal static string SourceHashFor(int index) =>
            index >= 0 && index < SourceHashes.Length ? SourceHashes[index] :
                throw new ArgumentOutOfRangeException(nameof(index));

        internal ExpeditionEventReaderState WithRevision(long revision) =>
            new ExpeditionEventReaderState(Slot, SourceId, SourceSha256,
                Page, ReplyIndex, ScrollNormalized, seen, revision);

        private void Validate()
        {
            if (!Enum.IsDefined(typeof(TechnicalEventSlot), Slot) ||
                !Enum.IsDefined(typeof(TechnicalEventPage), Page) || Revision < 0 ||
                SourceId == null || SourceSha256 == null || seen.Length != 4 ||
                float.IsNaN(ScrollNormalized) || float.IsInfinity(ScrollNormalized) ||
                ScrollNormalized < 0f || ScrollNormalized > 1f)
                throw new InvalidDataException("Technical event bookmark identity is invalid.");
            if (Page == TechnicalEventPage.Catalogue)
            {
                if (SourceId.Length != 0 || SourceSha256.Length != 0 ||
                    ReplyIndex != -1 || ScrollNormalized != 1f)
                    throw new InvalidDataException("Catalogue bookmark contains an event or choice.");
                return;
            }
            int index = Array.IndexOf(SourceIds, SourceId);
            if (index < 0 || SourceSha256 != SourceHashes[index] ||
                Page == TechnicalEventPage.Result && (ReplyIndex < 0 || ReplyIndex > 1 || !seen[index]) ||
                Page != TechnicalEventPage.Result && ReplyIndex != -1)
                throw new InvalidDataException("Event bookmark is foreign or out of range.");
        }

        internal byte[] ToBytes()
        {
            var wire = new Wire
            {
                schema_version = LocalVersion, revision = Revision,
                source_version = SourceVersion, slot = Slot.ToString(),
                source_id = SourceId, source_sha256 = SourceSha256,
                page = Page.ToString(), reply_index = ReplyIndex,
                scroll_normalized = ScrollNormalized, seen = (bool[])seen.Clone()
            };
            wire.state_sha256 = Hash(StrictUtf8.GetBytes(JsonUtility.ToJson(wire)));
            return StrictUtf8.GetBytes(JsonUtility.ToJson(wire));
        }

        internal static ExpeditionEventReaderState ReadExact(byte[] bytes,
            TechnicalEventSlot expectedSlot)
        {
            if (bytes == null || bytes.Length < 2 || bytes.Length > 4096)
                throw new InvalidDataException("Technical event bookmark size is invalid.");
            string json;
            try { json = StrictUtf8.GetString(bytes); }
            catch (DecoderFallbackException error)
            { throw new InvalidDataException("Technical event bookmark UTF-8 is invalid.", error); }
            Wire? wire;
            try { wire = JsonUtility.FromJson<Wire>(json); }
            catch (ArgumentException error)
            { throw new InvalidDataException("Technical event bookmark JSON is invalid.", error); }
            if (wire == null || wire.schema_version != LocalVersion ||
                wire.source_version != SourceVersion || wire.revision < 1 ||
                !string.Equals(JsonUtility.ToJson(wire), json, StringComparison.Ordinal) ||
                wire.slot != expectedSlot.ToString() ||
                !Enum.TryParse(wire.page, out TechnicalEventPage page) ||
                page.ToString() != wire.page || wire.seen == null)
                throw new InvalidDataException("Technical event bookmark schema or slot is not trusted.");
            string savedHash = wire.state_sha256;
            wire.state_sha256 = string.Empty;
            if (savedHash == null || savedHash.Length != 64 ||
                !string.Equals(savedHash, Hash(StrictUtf8.GetBytes(JsonUtility.ToJson(wire))),
                    StringComparison.Ordinal))
                throw new InvalidDataException("Technical event bookmark bytes changed.");
            return new ExpeditionEventReaderState(expectedSlot,
                wire.source_id, wire.source_sha256, page, wire.reply_index,
                wire.scroll_normalized, wire.seen, wire.revision);
        }

        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        [Serializable] private sealed class Wire
        {
            public int schema_version;
            public long revision;
            public string source_version = string.Empty;
            public string slot = string.Empty;
            public string source_id = string.Empty;
            public string source_sha256 = string.Empty;
            public string page = string.Empty;
            public int reply_index = -1;
            public float scroll_normalized = 1f;
            public bool[] seen = Array.Empty<bool>();
            public string state_sha256 = string.Empty;
        }
    }
}
#endif
