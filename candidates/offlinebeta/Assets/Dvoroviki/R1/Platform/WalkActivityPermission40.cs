#nullable enable
using System;
using System.Threading;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.Android;
#endif

namespace Dvoroviki.R1.Platform
{
    public enum WalkPermissionResult40 { None, Granted, Denied, SettingsRequired, Dismissed, Unavailable }

    // Only ACTIVITY_RECOGNITION. No sensor/service/lease or profile data is owned here.
    public class WalkActivityPermission40
    {
        private const string Activity = "android.permission.ACTIVITY_RECOGNITION";
        private int pending, result, generation;
        private bool settingsRequired;
        public bool Requested { get; private set; }
        public bool Pending => Volatile.Read(ref pending) != 0;
        public bool NeedsSettings => settingsRequired;
#if UNITY_ANDROID && !UNITY_EDITOR
        private PermissionCallbacks? callbacks;
#endif
        public bool Request()
        {
            if (settingsRequired || Interlocked.CompareExchange(ref pending, 1, 0) != 0) return false;
            int owner = Interlocked.Increment(ref generation);
            Requested = true;
            int completionTaken = 0;
            void Complete(WalkPermissionResult40 value)
            {
                if (Interlocked.CompareExchange(ref completionTaken, 1, 0) == 0 && Volatile.Read(ref generation) == owner)
                    Interlocked.CompareExchange(ref result, (int)value, (int)WalkPermissionResult40.None);
            }
            try
            {
                if (IsGranted()) Complete(WalkPermissionResult40.Granted);
                else RequestPlatform(Complete);
            }
            catch (Exception) { Complete(WalkPermissionResult40.Unavailable); }
            return true;
        }
        // Called from panel Update, never directly from an Android callback thread.
        public WalkPermissionResult40 TakeResult()
        {
            WalkPermissionResult40 value = (WalkPermissionResult40)Interlocked.Exchange(ref result, 0);
            if (value == WalkPermissionResult40.None) return value;
            Interlocked.Increment(ref generation); // Ignore duplicate/late callbacks from this request.
            Interlocked.Exchange(ref pending, 0);
#if UNITY_ANDROID && !UNITY_EDITOR
            callbacks = null;
#endif
            try
            {
                if (IsGranted()) { settingsRequired = false; return WalkPermissionResult40.Granted; }
                if (value == WalkPermissionResult40.Granted) return WalkPermissionResult40.Unavailable;
                if (value == WalkPermissionResult40.SettingsRequired || value == WalkPermissionResult40.Denied && !CanShowRationale())
                { settingsRequired = true; return WalkPermissionResult40.SettingsRequired; }
            }
            catch (Exception) { return WalkPermissionResult40.Unavailable; }
            return value;
        }
        public bool OpenOwnSettings()
        {
            if (Pending || !settingsRequired) return false;
            try { return OpenPlatformSettings(); }
            catch (Exception) { return false; }
        }
        public WalkPermissionResult40 RecheckAfterSettings()
        {
            try
            {
                if (IsGranted()) { settingsRequired = false; return WalkPermissionResult40.Granted; }
                return settingsRequired ? WalkPermissionResult40.SettingsRequired : WalkPermissionResult40.Denied;
            }
            catch (Exception) { return WalkPermissionResult40.Unavailable; }
        }
        protected virtual bool IsGranted()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return Permission.HasUserAuthorizedPermission(Activity);
#else
            return false;
#endif
        }
        protected virtual bool CanShowRationale()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return Permission.ShouldShowRequestPermissionRationale(Activity);
#else
            return false;
#endif
        }
        protected virtual void RequestPlatform(Action<WalkPermissionResult40> complete)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += name => { if (name == Activity) complete(WalkPermissionResult40.Granted); };
            callbacks.PermissionDenied += name => { if (name == Activity) complete(WalkPermissionResult40.Denied); };
            callbacks.PermissionDeniedAndDontAskAgain += name => { if (name == Activity) complete(WalkPermissionResult40.SettingsRequired); };
            callbacks.PermissionRequestDismissed += name => { if (name == Activity) complete(WalkPermissionResult40.Dismissed); };
            Permission.RequestUserPermission(Activity, callbacks);
#else
            complete(WalkPermissionResult40.Unavailable);
#endif
        }
        protected virtual bool OpenPlatformSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var uriClass = new AndroidJavaClass("android.net.Uri");
            using AndroidJavaObject uri = uriClass.CallStatic<AndroidJavaObject>("parse", "package:" + activity.Call<string>("getPackageName"));
            using var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri);
            activity.Call("startActivity", intent);
            return true;
#else
            return false;
#endif
        }
    }
}
