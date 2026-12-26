#nullable enable

using System;
using UnityEngine;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public sealed class ChalkDuelPersistenceBehaviour : MonoBehaviour
    {
        private ChalkDuelTrainingHost? host;

        public void Configure(ChalkDuelTrainingHost value)
        {
            host = value ?? throw new ArgumentNullException(nameof(value));
        }

        public void NotifyApplicationPause(bool paused)
        {
            if (paused && host != null) host.PersistCurrent();
        }

        public void NotifyApplicationFocus(bool focused)
        {
            if (!focused && host != null) host.PersistCurrent();
        }

        public void NotifyApplicationQuit()
        {
            if (host != null) host.PersistCurrent();
        }

        private void OnApplicationPause(bool paused) { NotifyApplicationPause(paused); }
        private void OnApplicationFocus(bool focused) { NotifyApplicationFocus(focused); }
        private void OnApplicationQuit() { NotifyApplicationQuit(); }
    }
}
