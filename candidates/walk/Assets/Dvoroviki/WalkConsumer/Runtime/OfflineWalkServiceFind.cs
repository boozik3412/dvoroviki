#nullable enable
#if DV_OFFLINE_WALK_LOCAL_FIND && DV_OFFLINE_MVP
using System;
using System.IO;
using Dvoroviki.Headquarters.Client;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif
namespace Dvoroviki.WalkConsumer.Client
{
    /// <summary>Read-only projection of the native service's one private session store. No award persistence.</summary>
    public sealed class OfflineWalkServiceFind : IDisposable
    {
        [Serializable] public sealed class Snapshot
        {
            public bool ok, finding;
            public string id = "", phase = "", error = "", reason = "";
            public long steps;
            public bool Active => phase == "starting" || phase == "measuring" || phase == "closing" || phase == "unproven";
        }
        private readonly SyntheticProfileSlot owner;
        private readonly Func<SyntheticProfileSlot> selected;
        private readonly string profile;
        private bool disposed;
        private OfflineWalkServiceFind(SyntheticProfileSlot owner, Func<SyntheticProfileSlot> selected)
        { this.owner = owner; this.selected = selected; profile = new SyntheticProfileProvider().Get(owner).StorageNamespace; }
        public static OfflineWalkServiceFind CreateProduction(SyntheticProfileSlot owner, Func<SyntheticProfileSlot> selected) =>
            new OfflineWalkServiceFind(owner, selected ?? throw new ArgumentNullException(nameof(selected)));
        // Explicit button only. A permission callback never starts the service.
        public bool RequestMissingPermission()
        {
            RequireOwner();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission("android.permission.ACTIVITY_RECOGNITION"))
            { Permission.RequestUserPermission("android.permission.ACTIVITY_RECOGNITION"); return false; }
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            if (version.GetStatic<int>("SDK_INT") >= 33 && !Permission.HasUserAuthorizedPermission("android.permission.POST_NOTIFICATIONS"))
            { Permission.RequestUserPermission("android.permission.POST_NOTIFICATIONS"); return false; }
            return true;
#else
            return false;
#endif
        }
        public Snapshot Start() => Call("start");
        public Snapshot Read(string? sessionId = null) => sessionId == null ? Call("snapshot") : Call("readSession", sessionId);
        public Snapshot Finish(string sessionId)
        {
            if (!Guid.TryParseExact(sessionId, "D", out Guid id) || id == Guid.Empty) throw new InvalidDataException("Original session required.");
            return Call("finish", sessionId);
        }
        public void Present(string? sessionId, Action<string> show)
        {
            Snapshot s = Read(sessionId);
            show(s.finding ? "Локальная находка прогулки · измерено: " + s.steps : "Локальная находка пока не получена.");
        }
        private void RequireOwner()
        { if (disposed || selected() != owner) throw new InvalidOperationException("Current local profile differs."); }
        private Snapshot Call(string method, string? id = null)
        {
            RequireOwner();
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var bridge = new AndroidJavaClass("com.dvoroviki.offlinewalk.LocalWalkBridge");
            string json = id == null ? bridge.CallStatic<string>(method, activity, profile) : bridge.CallStatic<string>(method, activity, profile, id);
            if (json == null || json.Length > 4096) throw new InvalidDataException("Bounded local service snapshot required.");
            Snapshot s = JsonUtility.FromJson<Snapshot>(json);
            if (s == null || !s.ok || s.steps < 0 || id != null && s.id != id || s.finding && (s.phase != "closed" || s.steps <= 0))
                throw new InvalidDataException("Local service result unavailable.");
            return s;
#else
            throw new PlatformNotSupportedException("Android local service only.");
#endif
        }
        public void Dispose() { disposed = true; } // UI lifetime never stops native collection.
    }
}
#endif
