#nullable enable
using System;
using System.Collections.Generic;
namespace Dvoroviki.R1.Client
{
    public sealed class R1OperationFeedback
    {
        private sealed class Entry { public string Text = ""; public bool Error; public long Generation, Operation; }
        private readonly Dictionary<string, Entry> pages = new Dictionary<string, Entry>(); private long generation;
        public string ForPage(string page) => pages.TryGetValue(page, out Entry? entry) ? entry.Text : "";
        public long Begin(string page) => ++generation;
        public string ContextId { get; private set; } = Guid.NewGuid().ToString("N");
        public void ResetContext() { pages.Clear(); generation++; ContextId = Guid.NewGuid().ToString("N"); }
        public static bool RelevantPending(string page, bool e02, bool join, bool match) =>
            e02 && (page == "expeditions" || page.StartsWith("e02-", StringComparison.Ordinal)) || join && page == "network" || match && (page == "match" || page == "auto-card-editor");
        public void Information(string page, string text) => pages[page] = new Entry { Text = text, Generation = ++generation };
        public void Error(string page, string text) => pages[page] = new Entry { Text = text, Error = true, Generation = ++generation };
        public bool ErrorForOperation(long operation, string page, string text)
        {
            if (pages.TryGetValue(page, out Entry? current) && current.Generation > operation && current.Operation != operation) return false;
            pages[page] = new Entry { Text = text, Error = true, Generation = ++generation, Operation = operation }; return true;
        }
        public bool Confirmed(long operation, string page, bool unresolvedPending)
        {
            if (!unresolvedPending && pages.TryGetValue(page, out Entry? entry) && entry.Error && (entry.Generation <= operation || entry.Operation == operation)) return pages.Remove(page);
            return false;
        }
    }
}
