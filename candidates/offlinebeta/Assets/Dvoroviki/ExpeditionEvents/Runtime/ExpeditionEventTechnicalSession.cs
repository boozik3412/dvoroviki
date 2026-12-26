#nullable enable
#if UNITY_EDITOR || DV_OFFLINE_MVP
using System;

namespace Dvoroviki.ExpeditionEvents.Client
{
    public enum TechnicalEventSlot { A, B }
    public enum TechnicalEventPage { Catalogue, Panel1, Panel2, Panel3, Choices, Result }

    /// <summary>Editor-only reading cursor. No persisted unlock, receipt or reward ledger exists.</summary>
    public sealed class ExpeditionEventTechnicalSession
    {
        private sealed class Cursor
        {
            public int EventIndex = -1;
            public TechnicalEventPage Page = TechnicalEventPage.Catalogue;
            public int ReplyIndex = -1;
            public readonly bool[] Seen = new bool[4];
            public float ScrollNormalized = 1f;
            public long Revision;
            public long WeightedProgress;
            public bool Confirmed;
        }

        private readonly ExpeditionEventCard[] cards;
        private readonly Cursor[] cursors = { new Cursor(), new Cursor() };
        private TechnicalEventSlot slot;

        public ExpeditionEventTechnicalSession(ExpeditionEventCard[] cards)
        {
            if (cards == null || cards.Length != 4) throw new ArgumentException("Four pinned local events required.");
            for (int i = 0; i < cards.Length; i++)
                if (cards[i] == null || cards[i].NodeOrder != i + 1)
                    throw new ArgumentException("Event order is not pinned.");
            this.cards = (ExpeditionEventCard[])cards.Clone();
        }

        private Cursor Current => cursors[(int)slot];
        public TechnicalEventSlot Slot => slot;
        public TechnicalEventPage Page => Current.EventIndex >= 0 &&
            !CanOpen(slot, Current.EventIndex) ? TechnicalEventPage.Catalogue : Current.Page;
        public int EventIndex => Page == TechnicalEventPage.Catalogue ? -1 : Current.EventIndex;
        public int ReplyIndex => Page == TechnicalEventPage.Catalogue ? -1 : Current.ReplyIndex;
        public float ScrollPosition => Page == TechnicalEventPage.Catalogue ? 1f : Current.ScrollNormalized;
        public bool Confirmed => Current.Confirmed;
        public long WeightedProgress => Current.WeightedProgress;
        public long XpGranted => 0;
        public long SparksGranted => 0;
        public int FindGrants => 0;
        public ExpeditionEventCard[] Cards => (ExpeditionEventCard[])cards.Clone();
        public ExpeditionEventCard? CurrentCard => EventIndex < 0 ? null : cards[EventIndex];

        public void SetSnapshot(TechnicalEventSlot selected, long weightedProgress, bool confirmed)
        {
            if (!Enum.IsDefined(typeof(TechnicalEventSlot), selected) || weightedProgress < 0)
                throw new ArgumentOutOfRangeException(nameof(selected));
            Cursor cursor = cursors[(int)selected];
            cursor.WeightedProgress = weightedProgress;
            cursor.Confirmed = confirmed;
            // A temporarily unavailable snapshot hides, but does not erase, a valid bookmark.
        }

        public void SelectSlot(TechnicalEventSlot selected)
        {
            if (!Enum.IsDefined(typeof(TechnicalEventSlot), selected))
                throw new ArgumentOutOfRangeException(nameof(selected));
            slot = selected;
        }

        public bool CanOpen(int index) => CanOpen(slot, index);

        public bool CanOpen(TechnicalEventSlot selected, int index)
        {
            if (!Enum.IsDefined(typeof(TechnicalEventSlot), selected) ||
                index < 0 || index >= cards.Length) return false;
            Cursor cursor = cursors[(int)selected];
            return cursor.Confirmed && cursor.WeightedProgress >= cards[index].Threshold;
        }

        public void Open(int index)
        {
            if (!CanOpen(index)) throw new InvalidOperationException("Unconfirmed event is locked.");
            Current.EventIndex = index;
            Current.Page = TechnicalEventPage.Panel1;
            Current.ReplyIndex = -1;
            Current.ScrollNormalized = 1f;
        }

        public void Next()
        {
            if (Current.EventIndex < 0 || !CanOpen(Current.EventIndex))
                throw new InvalidOperationException("No confirmed panel can advance.");
            switch (Current.Page)
            {
                case TechnicalEventPage.Panel1: Current.Page = TechnicalEventPage.Panel2; break;
                case TechnicalEventPage.Panel2: Current.Page = TechnicalEventPage.Panel3; break;
                case TechnicalEventPage.Panel3: Current.Page = TechnicalEventPage.Choices; break;
                default: throw new InvalidOperationException("The reader is not on a panel.");
            }
            Current.ScrollNormalized = 1f;
        }

        public void Choose(int replyIndex)
        {
            if (Current.Page != TechnicalEventPage.Choices || Current.EventIndex < 0 ||
                !CanOpen(Current.EventIndex) || replyIndex < 0 || replyIndex > 1)
                throw new InvalidOperationException("A confirmed choice is required.");
            Current.ReplyIndex = replyIndex;
            Current.Page = TechnicalEventPage.Result;
            Current.Seen[Current.EventIndex] = true;
            Current.ScrollNormalized = 1f;
        }

        public void SetScrollPosition(float normalized)
        {
            if (Page == TechnicalEventPage.Catalogue || float.IsNaN(normalized) ||
                float.IsInfinity(normalized) || normalized < 0f || normalized > 1f)
                throw new InvalidOperationException("Only a finite open-page scroll position is supported.");
            Current.ScrollNormalized = normalized;
        }

        public ExpeditionEventReaderState ExportBookmark(TechnicalEventSlot selected)
        {
            if (!Enum.IsDefined(typeof(TechnicalEventSlot), selected))
                throw new ArgumentOutOfRangeException(nameof(selected));
            Cursor cursor = cursors[(int)selected];
            string sourceId = cursor.EventIndex < 0 ? string.Empty :
                ExpeditionEventReaderState.SourceIdFor(cursor.EventIndex);
            string sourceHash = cursor.EventIndex < 0 ? string.Empty :
                ExpeditionEventReaderState.SourceHashFor(cursor.EventIndex);
            return new ExpeditionEventReaderState(selected, sourceId, sourceHash,
                cursor.Page, cursor.ReplyIndex, cursor.ScrollNormalized,
                cursor.Seen, cursor.Revision);
        }

        public void RestoreBookmark(ExpeditionEventReaderState bookmark)
        {
            if (bookmark == null) throw new ArgumentNullException(nameof(bookmark));
            int index = bookmark.EventIndex;
            if (index >= 0 && (index >= cards.Length ||
                cards[index].SourceId != bookmark.SourceId ||
                bookmark.SourceSha256 != ExpeditionEventReaderState.SourceHashFor(index)))
                throw new InvalidOperationException("Bookmark does not bind to pinned source cards.");
            Cursor cursor = cursors[(int)bookmark.Slot];
            cursor.EventIndex = index;
            cursor.Page = bookmark.Page;
            cursor.ReplyIndex = bookmark.ReplyIndex;
            cursor.ScrollNormalized = bookmark.ScrollNormalized;
            bool[] seen = bookmark.Seen;
            for (int i = 0; i < cursor.Seen.Length; i++) cursor.Seen[i] = seen[i];
            cursor.Revision = bookmark.Revision;
            // WeightedProgress and Confirmed remain the fresh explicit fixture snapshot.
        }

        public void AcceptPersistedRevision(ExpeditionEventReaderState persisted)
        {
            if (persisted == null) throw new ArgumentNullException(nameof(persisted));
            Cursor cursor = cursors[(int)persisted.Slot];
            if (persisted.Revision != checked(cursor.Revision + 1) ||
                persisted.SourceId != ExportBookmark(persisted.Slot).SourceId)
                throw new InvalidOperationException("Reader save receipt does not match current cursor.");
            cursor.Revision = persisted.Revision;
        }

        public bool WasSeen(TechnicalEventSlot selected, int index)
        {
            if (!Enum.IsDefined(typeof(TechnicalEventSlot), selected) || index < 0 || index >= 4)
                throw new ArgumentOutOfRangeException(nameof(index));
            return cursors[(int)selected].Seen[index];
        }

        public void BackToCatalogue() => ResetToCatalogue(Current);

        private static void ResetToCatalogue(Cursor cursor)
        {
            cursor.EventIndex = -1;
            cursor.Page = TechnicalEventPage.Catalogue;
            cursor.ReplyIndex = -1;
            cursor.ScrollNormalized = 1f;
        }
    }
}
#endif
