using System;
using System.Collections.Generic;
using Dvoroviki.ReceiptPrototype.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptJournalStoreTests
    {
        [Test]
        public void SavedSyntheticJournalsRemainSeparatedAfterStoreRecreation()
        {
            string prefix = "dv-q012-test-" + Guid.NewGuid().ToString("N") + "/";
            string keyA = prefix + ReceiptDelivery.ProfileA.ToString("D");
            string keyB = prefix + ReceiptDelivery.ProfileB.ToString("D");
            try
            {
                var store = new PlayerPrefsReceiptJournalStore(prefix);
                store.Write(ReceiptDelivery.ProfileA, "journal-A");
                store.Write(ReceiptDelivery.ProfileB, "journal-B");
                var restarted = new PlayerPrefsReceiptJournalStore(prefix);
                Assert.That(restarted.Read(ReceiptDelivery.ProfileA), Is.EqualTo("journal-A"));
                Assert.That(restarted.Read(ReceiptDelivery.ProfileB), Is.EqualTo("journal-B"));
                Assert.Throws<InvalidOperationException>(() => restarted.Read(Guid.NewGuid()));
                Assert.That(restarted.Read(ReceiptDelivery.ProfileA), Is.EqualTo("journal-A"));
            }
            finally
            {
                PlayerPrefs.DeleteKey(keyA);
                PlayerPrefs.DeleteKey(keyB);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void SaveFailureBlocksTheProfileAcrossStoreRecreationWithoutTrustingCachedBytes()
        {
            string prefix = "dv-q012-test-" + Guid.NewGuid().ToString("N") + "/";
            var preferences = new FaultingPreferences();
            var store = new PlayerPrefsReceiptJournalStore(prefix, preferences);
            store.Write(ReceiptDelivery.ProfileA, "previous-durable-journal");
            preferences.FailNextSave = true;
            Assert.Throws<InvalidOperationException>(() => store.Write(ReceiptDelivery.ProfileA, "unconfirmed-new-journal"));

            var restartedInSameProcess = new PlayerPrefsReceiptJournalStore(prefix, preferences);
            Assert.That(preferences.Persisted(prefix + ReceiptDelivery.ProfileA.ToString("D")),
                Is.EqualTo("previous-durable-journal"));
            Assert.Throws<InvalidOperationException>(() => restartedInSameProcess.Read(ReceiptDelivery.ProfileA));
            Assert.Throws<InvalidOperationException>(() => restartedInSameProcess.Write(ReceiptDelivery.ProfileA, "retry"));
            Assert.Throws<InvalidOperationException>(() =>
                new ReceiptDelivery(restartedInSameProcess).PendingRequest(ReceiptDelivery.ProfileA));
            Assert.That(restartedInSameProcess.Read(ReceiptDelivery.ProfileB), Is.Null);
        }

        private sealed class FaultingPreferences : IReceiptPreferences
        {
            private readonly Dictionary<string, string> cache = new Dictionary<string, string>();
            private readonly Dictionary<string, string> disk = new Dictionary<string, string>();
            public bool FailNextSave { get; set; }
            public bool HasKey(string key) => cache.ContainsKey(key);
            public string GetString(string key) => cache[key];
            public void SetString(string key, string value) => cache[key] = value;
            public void DeleteKey(string key) => cache.Remove(key);
            public string Persisted(string key) => disk.TryGetValue(key, out string value) ? value : null;
            public void Save()
            {
                if (FailNextSave)
                {
                    FailNextSave = false;
                    throw new InvalidOperationException("Injected preference flush fault.");
                }
                disk.Clear();
                foreach (KeyValuePair<string, string> entry in cache) disk[entry.Key] = entry.Value;
            }
        }
    }
}
