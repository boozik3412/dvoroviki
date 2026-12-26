#if DV_OFFLINE_NARROW_BETA
#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    // One opt-in synthetic playthrough, two natural processes, game framebuffer only.
    // No OS display capture, microphone, service, network or process termination.
    public sealed class OfflineBetaRecording : MonoBehaviour
    {
        private const int MaxFrames = 9600, MaxEvents = 128, MaxFrameBytes = 524288;
        private const long MaxBytes = 402653184, MaxElapsedMs = 1200000;
        private const long FreeReserve = 67108864;
        private const long SampleMs = 125;
        private const string Package = "com.dvoroviki.mvp.offlinebeta";
        private static OfflineBetaRecording? instance;
        private Func<string>? privatePage;
        private State? state;
        private string root = "", sessionRoot = "", segmentRoot = "";
        private FileStream? journal;
        private RenderTexture? screenTarget, smallTarget;
        private Texture2D? pixels;
        private bool focused = true, paused, writing;
        private int fence;
        private long nextSample;
        private string lastGap = "";
        private string stage = "initialize";
        private Stamp initialized;
        private bool hasInitializedStamp;
        public string Status { get; private set; } = "Запись выключена.";

        [Serializable] private sealed class State
        {
            public int schema = 1, boot, pid, segments, frames, events;
            public long processStartMs, startedMs, lastFrameMs, surfaceEndMs, bytes;
            public string session = "", phase = "", failureStage = "", failureType = "", failureCode = "";
        }
        [Serializable] private sealed class Entry
        {
            public string kind = "", file = "", reason = "", sha256 = "";
            public int segment, pid, boot, frame, width, height;
            public long elapsedMs, captureEndMs, processStartMs, observedAppMs, bytes;
        }
        private readonly struct Stamp
        {
            public Stamp(long now, long start, int pid, int boot)
            { Now = now; Start = start; Pid = pid; Boot = boot; }
            public readonly long Now, Start;
            public readonly int Pid, Boot;
        }

        public static OfflineBetaRecording Attach(Func<string> privatePage)
        {
            if (instance == null)
            {
                var owned = new GameObject("OfflineBetaRecording");
                DontDestroyOnLoad(owned);
                instance = owned.AddComponent<OfflineBetaRecording>();
                instance.Initialize();
            }
            else if (!instance.writing && instance.state?.phase == "await_reopen")
                instance.Fail(new InvalidDataException("new_process_not_observed"));
            instance.privatePage = privatePage;
            return instance;
        }
        private static Stamp Clock()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            if (activity == null || activity.Call<string>("getPackageName") != Package)
                throw new InvalidDataException("own_app_required");
            using var process = new AndroidJavaClass("android.os.Process");
            using var clock = new AndroidJavaClass("android.os.SystemClock");
            using var settings = new AndroidJavaClass("android.provider.Settings$Global");
            using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            int boot = settings.CallStatic<int>("getInt", resolver, "boot_count", -1);
            long now = clock.CallStatic<long>("elapsedRealtime");
            long start = process.CallStatic<long>("getStartElapsedRealtime");
            int pid = process.CallStatic<int>("myPid");
            if (boot < 0 || pid <= 0 || start <= 0 || now < start) throw new InvalidDataException("clock_identity_unavailable");
            return new Stamp(now, start, pid, boot);
#else
            throw new PlatformNotSupportedException("Android-only recording; no synthetic clock fallback.");
#endif
        }
        private void Initialize()
        {
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity.Call<string>("getPackageName") != Package) throw new InvalidDataException("own_app_required");
                using var directory = activity.Call<AndroidJavaObject>("getExternalFilesDir", "OfflineBetaRecording-v1");
                if (directory == null) throw new IOException("app_export_directory_unavailable");
                root = directory.Call<string>("getCanonicalPath");
                initialized = Clock(); hasInitializedStamp = true; // In memory only until explicit opt-in.
                Directory.CreateDirectory(root);
                string marker = Path.Combine(root, "session.json");
                if (!File.Exists(marker)) return;
                if (new FileInfo(marker).Length > 4096) throw new InvalidDataException("marker_size");
                state = JsonUtility.FromJson<State>(File.ReadAllText(marker, Encoding.UTF8));
                Validate(); sessionRoot = Path.Combine(root, state!.session);
                if (state.phase != "await_reopen") { Status = "Предыдущая запись сохранена. Новая запись не начата."; return; }
                Stamp now = Clock();
                if (state.segments != 1 || state.frames == 0 || state.surfaceEndMs < state.startedMs ||
                    state.lastFrameMs < state.startedMs || now.Boot != state.boot || now.Now - state.startedMs >= MaxElapsedMs ||
                    now.Now < state.surfaceEndMs || now.Start <= state.surfaceEndMs ||
                    now.Pid == state.pid && now.Start == state.processStartMs)
                    throw new InvalidDataException("new_process_same_boot_not_proven");
                OpenSegment(now);
#endif
            }
            catch (Exception error) { Fail(error); }
        }
        private long ExportFreeBytes()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var storage = new AndroidJavaObject("android.os.StatFs", root);
            return storage.Call<long>("getAvailableBytes");
#else
            throw new PlatformNotSupportedException("Android-only export storage.");
#endif
        }
        private void Validate()
        {
            if (state == null || state.schema != 1 || !Guid.TryParseExact(state.session, "N", out var id) || id == Guid.Empty ||
                state.segments < 1 || state.segments > 2 || state.frames < 0 || state.frames > MaxFrames ||
                state.events < 0 || state.events > MaxEvents || state.bytes < 0 || state.bytes > MaxBytes || state.startedMs <= 0 ||
                state.lastFrameMs < 0 || state.surfaceEndMs < 0 ||
                (state.phase != "recording" && state.phase != "await_reopen" && state.phase != "stopped" && state.phase != "failed"))
                throw new InvalidDataException("record_state_invalid");
        }
        public bool BeginVoluntary()
        {
            if (writing || state != null || string.IsNullOrEmpty(root)) return false;
            try
            {
                Stamp now = Clock();
                if (ExportFreeBytes() < MaxBytes + FreeReserve) throw new IOException("capture_space_insufficient");
                state = new State { session = Guid.NewGuid().ToString("N"), startedMs = now.Now, boot = now.Boot };
                sessionRoot = Path.Combine(root, state.session);
                if (Directory.Exists(sessionRoot) || File.Exists(Path.Combine(root, "session.json"))) throw new IOException("record_collision");
                Directory.CreateDirectory(sessionRoot);
                OpenSegment(now);
                if (hasInitializedStamp)
                {
                    if (++state.events > MaxEvents) throw new IOException("event_limit");
                    Write(new Entry { kind = "pre_opt_in_unrecorded", reason = "no_video_before_explicit_choice",
                        elapsedMs = now.Now, captureEndMs = now.Now, observedAppMs = initialized.Now,
                        processStartMs = now.Start, pid = now.Pid, boot = now.Boot, segment = 1 });
                }
            }
            catch (Exception error) { Fail(error); }
            return writing;
        }
        private void OpenSegment(Stamp now)
        {
            state!.segments++; state.pid = now.Pid; state.processStartMs = now.Start; state.phase = "recording";
            segmentRoot = Path.Combine(sessionRoot, "segment-" + state.segments);
            if (Directory.Exists(segmentRoot)) throw new IOException("segment_collision");
            Directory.CreateDirectory(segmentRoot);
            journal = new FileStream(Path.Combine(segmentRoot, "timeline.jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            writing = true; nextSample = now.Now; lastGap = "";
            Event("segment_start", now, state.segments == 2 ? "natural_reopen" : "explicit_opt_in");
            SaveMarker(); Status = "Записывается только игра, без звука.";
            StartCoroutine(Capture());
        }
        private string UnsafeReason()
        {
            if (!focused || paused || !Application.isFocused) return "surface_unfocused";
            if (TouchScreenKeyboard.visible) return "keyboard_visible";
            foreach (InputField field in FindObjectsByType<InputField>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (field.gameObject.activeInHierarchy) return "input_field_visible";
            return privatePage?.Invoke() ?? "owner_surface_unbound";
        }
        private IEnumerator Capture()
        {
            while (writing)
            {
                yield return new WaitForEndOfFrame();
                try
                {
                    stage = "clock_and_bounds";
                    Stamp now = Clock(); Validate();
                    if (now.Boot != state!.boot || now.Pid != state.pid || now.Start != state.processStartMs || now.Now < state.lastFrameMs)
                        throw new InvalidDataException("clock_process_changed");
                    if (now.Now - state.startedMs >= MaxElapsedMs || state.frames >= MaxFrames || state.bytes >= MaxBytes)
                    { Finish("limit_reached"); continue; }
                    string reason = UnsafeReason();
                    if (reason.Length > 0)
                    {
                        if (reason != lastGap) { Event("surface_gap", now, reason); lastGap = reason; }
                        continue;
                    }
                    if (now.Now < nextSample) continue;
                    if (state.frames % 8 == 0 && ExportFreeBytes() < FreeReserve) { Finish("byte_limit"); continue; }
                    nextSample = now.Now + SampleMs; int observedFence = fence;
                    stage = "own_frame_readback"; EnsureTargets();
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(screenTarget!);
                    Graphics.Blit(screenTarget, smallTarget);
                    RenderTexture? previous = RenderTexture.active;
                    try { RenderTexture.active = smallTarget; pixels!.ReadPixels(new Rect(0, 0, pixels.width, pixels.height), 0, 0); pixels.Apply(); }
                    finally { RenderTexture.active = previous; }
                    Stamp end = Clock();
                    if (observedFence != fence || UnsafeReason().Length > 0) continue;
                    if (end.Now - state.startedMs >= MaxElapsedMs) { Finish("limit_reached"); continue; }
                    stage = "encode"; byte[] image = pixels!.EncodeToJPG(80);
                    if (image.Length > MaxFrameBytes || state.bytes + image.Length + 2048 > MaxBytes) { Finish("byte_limit"); continue; }
                    if (Clock().Now - state.startedMs >= MaxElapsedMs) { Finish("limit_reached"); continue; }
                    string name = "frame-" + state.frames.ToString("D5") + ".jpg";
                    stage = "frame_write";
                    using (var file = new FileStream(Path.Combine(segmentRoot, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                    { file.Write(image, 0, image.Length); file.Flush(true); }
                    state.bytes += image.Length;
                    string imageSha;
                    using (var hash = SHA256.Create()) imageSha = BitConverter.ToString(hash.ComputeHash(image)).Replace("-", "").ToLowerInvariant();
                    Write(new Entry { kind = "game_frame", file = name, frame = state.frames, segment = state.segments,
                        elapsedMs = now.Now, captureEndMs = end.Now, processStartMs = now.Start, pid = now.Pid, boot = now.Boot,
                        width = pixels.width, height = pixels.height, bytes = image.Length, sha256 = imageSha });
                    state.frames++; state.lastFrameMs = now.Now; lastGap = "";
                }
                catch (Exception error) { Fail(error); }
            }
        }
        private void EnsureTargets()
        {
            if (Screen.width <= 0 || Screen.height <= 0 || (long)Screen.width * Screen.height > 12000000)
                throw new InvalidDataException("surface_dimensions");
            double scale = Math.Min(1d, 1280d / Math.Max(Screen.width, Screen.height));
            int height = Math.Max(1, (int)(Screen.height * scale)), width = Math.Max(1, (int)(Screen.width * scale));
            if (screenTarget != null && screenTarget.width == Screen.width && screenTarget.height == Screen.height) return;
            ReleasePixels();
            screenTarget = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            smallTarget = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            if (!screenTarget.Create() || !smallTarget.Create()) throw new IOException("capture_target_failed");
            pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        }
        private void Write(Entry value)
        {
            if (journal == null || state == null) throw new IOException("journal_closed");
            byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(value) + "\n");
            if (data.Length > 2048 || state.bytes + data.Length > MaxBytes) throw new IOException("journal_limit");
            journal.Write(data, 0, data.Length); journal.Flush(true); state.bytes += data.Length;
        }
        private void Event(string kind, Stamp now, string reason)
        {
            if (++state!.events > MaxEvents) throw new IOException("event_limit");
            Write(new Entry { kind = kind, reason = reason, elapsedMs = now.Now, processStartMs = now.Start,
                pid = now.Pid, boot = now.Boot, segment = state.segments });
        }
        public void PrepareNormalQuit()
        {
            if (!writing) return;
            try
            {
                Stamp now = Clock(); Event("normal_quit_requested", now, "ordinary_UI_no_force_stop");
                state!.surfaceEndMs = now.Now;
                EndSegment(state.segments == 1 ? "await_reopen" : "stopped");
            }
            catch (Exception error) { Fail(error); }
        }
        public void FinishByUser()
        {
            if (writing) { Finish("explicit_stop"); return; }
            if (state?.phase == "await_reopen")
            {
                try { state.phase = "stopped"; SaveMarker(); Status = "Продолжение записи отменено. Игра и прогресс сохранены отдельно."; }
                catch (Exception error) { Fail(error); }
            }
        }
        private void Finish(string reason)
        {
            try
            {
                Event("recording_end", Clock(), reason); EndSegment("stopped");
                Status = (reason == "explicit_stop" ? "Запись остановлена по твоему выбору." : reason == "limit_reached" || reason == "byte_limit" ? "Достигнут лимит записи." : "Запись остановлена; причина сохранена в журнале.") +
                    " Игра продолжается. Полнота прохождения не подтверждена.";
            }
            catch (Exception error) { Fail(error); }
        }
        private void EndSegment(string phase)
        {
            writing = false; journal?.Flush(true); journal?.Dispose(); journal = null;
            state!.phase = phase; SaveMarker(); ReleasePixels();
            Status = phase == "await_reopen" ? "Первый участок сохранён. Запись продолжится после одного открытия." : "Запись завершена в каталоге экспорта этой игры.";
        }
        private void SaveMarker()
        {
            byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(state));
            if (data.Length > 4096) throw new IOException("marker_limit");
            string path = Path.Combine(root, "session.json"), temp = Path.Combine(root, "session-next.tmp");
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { file.Write(data, 0, data.Length); file.Flush(true); }
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        private void Fail(Exception error)
        {
            writing = false; Status = "Ошибка записи. Частичные файлы сохранены; игра продолжается.";
            try { journal?.Dispose(); } catch { } journal = null;
            if (state != null)
            {
                state.phase = "failed"; state.failureStage = stage; state.failureType = error.GetType().Name;
                state.failureCode = System.Text.RegularExpressions.Regex.IsMatch(error.Message, "^[a-z_]{1,64}$") ? error.Message : "exception_without_public_detail";
                try { SaveMarker(); } catch { }
            }
            Debug.LogWarning("OFFLINE_BETA_RECORDING_STOP type=" + error.GetType().Name);
            ReleasePixels();
        }
        private void ReleasePixels()
        {
            if (screenTarget != null) { screenTarget.Release(); Destroy(screenTarget); screenTarget = null; }
            if (smallTarget != null) { smallTarget.Release(); Destroy(smallTarget); smallTarget = null; }
            if (pixels != null) { Destroy(pixels); pixels = null; }
        }
        private void OnApplicationFocus(bool value)
        {
            focused = value; fence++;
            if (writing) try { Event(value ? "focus_gained" : "focus_lost", Clock(), "lifecycle_only_no_OS_frame"); }
                catch (Exception error) { Fail(error); }
        }
        private void OnApplicationPause(bool value)
        {
            paused = value; fence++;
            if (writing) try { Event(value ? "paused" : "resumed", Clock(), "lifecycle_only_no_OS_frame"); }
                catch (Exception error) { Fail(error); }
        }
        private void OnApplicationQuit() { if (writing) Finish("unrequested_application_quit"); }
        private void OnDestroy() { writing = false; journal?.Dispose(); ReleasePixels(); if (instance == this) instance = null; }
    }
}
#endif
