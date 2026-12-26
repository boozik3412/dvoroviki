using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dvoroviki.ReceiptPrototype.Client
{
    public interface IReceiptPreferences
    {
        bool HasKey(string key);
        string GetString(string key);
        void SetString(string key, string value);
        void DeleteKey(string key);
        void Save();
    }

    // INTERNAL synthetic fixtures only. This is not encrypted family-profile storage.
    public sealed class PlayerPrefsReceiptJournalStore : IReceiptJournalStore
    {
        private const string ProductionTestPrefix = "dv-q012-internal-receipt/";
        private static readonly object SaveGate = new object();
        private static readonly HashSet<string> FailedFlushKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly string prefix;
        private readonly IReceiptPreferences preferences;

        public PlayerPrefsReceiptJournalStore() : this(ProductionTestPrefix) { }

        public PlayerPrefsReceiptJournalStore(string prefix) : this(prefix, new UnityReceiptPreferences()) { }

        public PlayerPrefsReceiptJournalStore(string prefix, IReceiptPreferences preferences)
        {
            if (string.IsNullOrWhiteSpace(prefix) || !prefix.StartsWith("dv-q012-", StringComparison.Ordinal) ||
                !prefix.EndsWith("/", StringComparison.Ordinal))
                throw new ArgumentException("An owned INTERNAL journal prefix is required.", nameof(prefix));
            this.prefix = prefix;
            this.preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        }

        public string Read(Guid profileId)
        {
            string key = Key(profileId);
            lock (SaveGate)
            {
                RequireConfirmed(key);
                return preferences.HasKey(key) ? preferences.GetString(key) : null;
            }
        }

        public void Write(Guid profileId, string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Journal JSON is required.", nameof(json));
            string key = Key(profileId);
            lock (SaveGate)
            {
                RequireConfirmed(key);
                bool hadPrevious = preferences.HasKey(key);
                string previous = hadPrevious ? preferences.GetString(key) : null;
                try
                {
                    preferences.SetString(key, json);
                    preferences.Save();
                }
                catch (Exception error)
                {
                    // Save may have changed the cache without committing to disk. The disk outcome
                    // is unknown, so never read/retry this profile again before process restart.
                    FailedFlushKeys.Add(key);
                    try
                    {
                        if (hadPrevious) preferences.SetString(key, previous);
                        else preferences.DeleteKey(key);
                    }
                    catch (Exception) { /* The profile remains blocked even if cache rollback fails. */ }
                    throw new InvalidOperationException("Journal flush was not confirmed; reopen the app before retrying.", error);
                }
            }
        }

        private static void RequireConfirmed(string key)
        {
            if (FailedFlushKeys.Contains(key))
                throw new InvalidOperationException("Journal flush outcome is unknown; reopen the app before retrying.");
        }

        private string Key(Guid profileId)
        {
            if (profileId != ReceiptDelivery.ProfileA && profileId != ReceiptDelivery.ProfileB)
                throw new InvalidOperationException("Only INTERNAL synthetic profiles are supported.");
            return prefix + profileId.ToString("D");
        }

        private sealed class UnityReceiptPreferences : IReceiptPreferences
        {
            public bool HasKey(string key) => PlayerPrefs.HasKey(key);
            public string GetString(string key) => PlayerPrefs.GetString(key);
            public void SetString(string key, string value) => PlayerPrefs.SetString(key, value);
            public void DeleteKey(string key) => PlayerPrefs.DeleteKey(key);
            public void Save() => PlayerPrefs.Save();
        }
    }
}
