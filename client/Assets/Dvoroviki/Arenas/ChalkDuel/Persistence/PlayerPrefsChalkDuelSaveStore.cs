#nullable enable

using System;
using UnityEngine;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public sealed class PlayerPrefsChalkDuelSaveStore : IChalkDuelSaveStore
    {
        public const string ProductionKey = "dvoroviki.chalk_duel.training.v1";
        private readonly string key;

        public PlayerPrefsChalkDuelSaveStore() : this(ProductionKey) { }

        public PlayerPrefsChalkDuelSaveStore(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || !key.StartsWith("dvoroviki.chalk_duel.", StringComparison.Ordinal))
                throw new ArgumentException("Chalk Duel PlayerPrefs key is required.", nameof(key));
            this.key = key;
        }

        public bool TryRead(out string? json)
        {
            if (!PlayerPrefs.HasKey(key))
            {
                json = null;
                return false;
            }
            json = PlayerPrefs.GetString(key, string.Empty);
            return true;
        }

        public void Write(string json)
        {
            if (string.IsNullOrEmpty(json)) throw new ArgumentException("Save JSON is required.", nameof(json));
            PlayerPrefs.SetString(key, json);
            PlayerPrefs.Save();
        }

        public void Delete()
        {
            if (PlayerPrefs.HasKey(key)) PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }
}
