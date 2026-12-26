#nullable enable
using System;
using System.Collections.Generic;
using Dvoroviki.ImpulseMobile;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dvoroviki.ImpulseRuntime
{
    [RequireComponent(typeof(RectTransform), typeof(RawImage))]
    public sealed class Home33PreviewBridge : MonoBehaviour
    {
        private Home33IdleBinding? binding;
        private Home33PackageInstall? install;
        private Home33DqActor? actor;
        private IEnumerator<Home33DqActor?>? preparation;
        private double preparationStarted;
        private double installStarted;
        private readonly Home33IdleClock clock = new Home33IdleClock();
        private RawImage? image;
        private GameObject? stage;
        private Camera? camera33;
        private RenderTexture? target;
        private string? verifiedRoot;
        private string? verifiedPackageSha;
        private bool shown, paused, motionAllowed = true, reduced;
        private int width, height;
        // One already-verified actor per viewer, never a global or per-profile cache.
        private const double WarmRetentionSeconds = 60d;
        private double warmUntil;
        private bool cachedFrameReady;
        public bool WarmCacheHeld => !shown && cachedFrameReady && actor != null;
        public string LoadingStage => RequiresExplicitRetry ? "failed" : !shown ?
            (WarmCacheHeld ? "warm-hidden" : "hidden") : IsReady ? "ready" :
            install != null ? "verifying-package" : actor == null ? "preparing-model" : "first-frame";
        public double WarmCacheRemainingSeconds => WarmCacheHeld ?
            Math.Max(0d, warmUntil - Time.realtimeSinceStartupAsDouble) : 0d;
        public long PackageInstallCount { get; private set; }
        public long ModelPreparationCount { get; private set; }
        public long TargetAllocationCount { get; private set; }
        public long WarmReuseCount { get; private set; }
        public double LastModelPreparationMilliseconds { get; private set; }
        public double LastPreparationElapsedMilliseconds { get; private set; }
        public double MaximumPreparationStepMilliseconds { get; private set; }
        public long MaximumPreparationStepOrdinal { get; private set; }
        public double LastPackageElapsedMilliseconds { get; private set; }
        public double LastPackageMaximumStepMilliseconds { get; private set; }
        public long PreparationStepCount { get; private set; }
        public int LastPackageStepCalls { get; private set; }
        public int LastPackageFilesVerified { get; private set; }
        public int LastPackageCachedFiles { get; private set; }
        private void Awake() => Application.lowMemory += OnLowMemory;
        public event Action? ReadyChanged;
        public Home33IdleBinding? Binding => binding;
        public long LastFrameAllocatedBytes { get; private set; } = -1; // Editor-only diagnostic; -1 means unmeasured.
#if UNITY_EDITOR
        private bool injectFailure;
        public void InjectFailureOnceForTests() => injectFailure = true;
#endif
        public bool IsReady { get; private set; }
        public bool RequiresExplicitRetry { get; private set; }
        public string FailureCode { get; private set; } = string.Empty;
        public string FailureDetails { get; private set; } = string.Empty;
        public bool HasOwnedRig => stage != null;
        public bool HasOwnedCamera => camera33 != null;
        public bool HasOwnedTarget => target != null;
        public int Ordinal => actor?.Ordinal ?? -1;
        public long RenderedFrames { get; private set; }
        public long NormalWorkingBytes => actor?.NormalWorkingBytes ?? 0;
        public long CompressedNormalDiskBytes => actor?.CompressedNormalBytes ?? 0;
        public double LastFrameMilliseconds { get; private set; }
        public double LastDecodeMilliseconds => actor?.LastDecodeMilliseconds ?? 0;
        public double LastUploadMilliseconds => actor?.LastUploadMilliseconds ?? 0;
        public string PackageSha256 => binding?.packageSha256 ?? string.Empty;
        public long TriangleCount
        {
            get
            {
                if (actor == null || binding?.canonicalHair == null) return 0;
                long count = 0;
                for (int part = 0; part < 25; part++)
                {
                    Mesh mesh = actor.BodyRenderer(part).GetComponent<MeshFilter>().sharedMesh;
                    for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                        count = checked(count + (long)(mesh.GetIndexCount(submesh) / 3));
                }
                Mesh hairMesh = actor.HairRenderer.GetComponent<MeshFilter>().sharedMesh;
                for (int submesh = 0; submesh < hairMesh.subMeshCount; submesh++)
                    count = checked(count + (long)(hairMesh.GetIndexCount(submesh) / 3));
                return count;
            }
        }
        public void Bind(Home33IdleBinding? value)
        {
            if (binding == value) return;
            Release(); binding = value; verifiedRoot = null; verifiedPackageSha = null;
            RequiresExplicitRetry = false; FailureCode = string.Empty; FailureDetails = string.Empty;
        }
        public void ConfigurePlayback(bool allowed, bool reducedEffects)
        { motionAllowed = allowed; reduced = reducedEffects; }
        public bool Show(bool value)
        {
            bool wasShown = shown;
            shown = value;
            if (!value)
            {
                if (wasShown && IsReady && actor != null && camera33 != null &&
                    target != null && target.IsCreated() && !paused && !RequiresExplicitRetry)
                {
                    cachedFrameReady = true; IsReady = false;
                    warmUntil = Time.realtimeSinceStartupAsDouble + WarmRetentionSeconds;
                    if (image != null) { image.texture = null; image.enabled = false; }
                    ServiceStageTransformAccess();
                    stage!.SetActive(false); // No hidden render, normal decode, upload or animation tick.
                    ServiceStageTransformAccess();
                }
                else if (wasShown || !cachedFrameReady) Release();
                // Repeated hidden notifications cannot extend the original deadline.
                return false;
            }
            if (binding == null || RequiresExplicitRetry) return false;
            if (verifiedRoot != null && verifiedPackageSha != binding.packageSha256)
            { Release(); verifiedRoot = null; verifiedPackageSha = null; }
            if (!wasShown && actor != null && Time.realtimeSinceStartupAsDouble >= warmUntil) Release();
            image ??= GetComponent<RawImage>();
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Rect rect = ((RectTransform)transform).rect;
            if (!Finite(rect.width) || !Finite(rect.height) || rect.width < 8 || rect.height < 8)
            { Release(); return false; }
            // RectTransform dimensions are logical UI units, not physical pixels.
            // Honour Canvas density while retaining the existing 640px resource ceiling.
            float pixelScale = image.canvas != null ? image.canvas.scaleFactor : 1f;
            if (!Finite(pixelScale) || pixelScale <= 0f) pixelScale = 1f;
            float scale = Mathf.Min(pixelScale, 640f / Mathf.Max(rect.width, rect.height));
            int w = Mathf.Clamp(Mathf.RoundToInt(rect.width * scale), 8, 640);
            int h = Mathf.Clamp(Mathf.RoundToInt(rect.height * scale), 8, 640);
            if (target != null && (width != w || height != h || !target.IsCreated())) ReleaseTarget();
            width = w; height = h;
            bool reuseActor = actor != null;
            try
            {
                if (actor == null && install == null && preparation == null)
                {
                    if (verifiedRoot == null)
                    {
                        PackageInstallCount++; installStarted = Time.realtimeSinceStartupAsDouble;
                        install = new Home33PackageInstall(binding);
                    }
                    else Prepare();
                }
                else if (actor != null && target == null) PrepareTarget();
                if (actor != null)
                {
                    stage!.SetActive(true);
                    if (!wasShown && reuseActor)
                    {
                        WarmReuseCount++;
                        if (reduced && actor.Ordinal != 0) { cachedFrameReady = false; clock.Reset(); }
                    }
                    IsReady = cachedFrameReady;
                    if (IsReady) { image.texture = target; image.enabled = true; }
                    warmUntil = 0d;
                }
            }
            catch (Exception error) { Fail(error); if (error is OutOfMemoryException) throw; }
            return IsReady;
        }
        public bool Retry()
        {
            if (!RequiresExplicitRetry) return false;
            RequiresExplicitRetry = false; FailureCode = string.Empty; FailureDetails = string.Empty;
            verifiedRoot = null; verifiedPackageSha = null;
            return Show(true);
        }
        // Keep retained-hierarchy transform access independent of animation/render cadence.
        // The observed native renderer-dispatch allocation expired before the resize access.
        // This bounds gaps in owner access to one Update even while hidden or reduced;
        // the unchanged resize access and allocator diagnostics still validate its lifetime.
        private void ServiceStageTransformAccess()
        {
            if (stage == null) return;
            _ = stage.transform.TransformPoint(Vector3.zero);
        }
        private void Update()
        {
            ServiceStageTransformAccess();
            if (!shown)
            {
                if (actor != null && Time.realtimeSinceStartupAsDouble >= warmUntil) Release();
                return;
            }
            if (paused || RequiresExplicitRetry) return;
            try
            {
                if (install != null)
                {
                    install.Step();
                    if (install.Failure != null) throw install.Failure;
                    if (!install.Complete) return;
                    verifiedRoot = install.Root; verifiedPackageSha = binding!.packageSha256;
                    LastPackageStepCalls = install.StepCalls;
                    LastPackageElapsedMilliseconds = (Time.realtimeSinceStartupAsDouble - installStarted) * 1000d;
                    LastPackageMaximumStepMilliseconds = install.MaximumStepMilliseconds;
                    LastPackageFilesVerified = install.CompletedFileCount;
                    LastPackageCachedFiles = install.CachedFilesVerified;
                    install.Dispose(); install = null;
                    Prepare();
                }
                if (preparation != null) AdvancePreparation();
                if (actor == null || camera33 == null || target == null) return;
                if (!clock.Advance(Time.unscaledDeltaTime, true, !motionAllowed && IsReady,
                    reduced, out int ordinal)) return;
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
#if UNITY_EDITOR
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                if (injectFailure) { injectFailure = false; throw new InvalidOperationException("Injected Home33 render failure."); }
#endif
                actor.ApplyFrame(ordinal);
                camera33.Render();
                LastFrameMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - started) *
                    1000d / System.Diagnostics.Stopwatch.Frequency;
#if UNITY_EDITOR
                LastFrameAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
#endif
                image!.texture = target; image.enabled = true;
                RenderedFrames++;
                bool first = !IsReady; IsReady = true; cachedFrameReady = true;
                if (first) ReadyChanged?.Invoke();
            }
            catch (Exception error) { Fail(error); if (error is OutOfMemoryException) throw; }
        }
        private void Prepare()
        {
            binding!.Validate();
            stage = new GameObject("OwnedHome33IdleStage");
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
                SceneManager.MoveGameObjectToScene(stage, gameObject.scene);
            stage.layer = 30; stage.transform.position = new Vector3(5000, 5000, 5000);
            stage.SetActive(false);
            ModelPreparationCount++;
            LastModelPreparationMilliseconds = LastPreparationElapsedMilliseconds = MaximumPreparationStepMilliseconds = 0d;
            PreparationStepCount = MaximumPreparationStepOrdinal = 0;
            preparationStarted = Time.realtimeSinceStartupAsDouble;
            preparation = binding.CreateActorSteps(verifiedRoot!, stage.transform);
        }
        private void AdvancePreparation()
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                if (!preparation!.MoveNext())
                    throw new InvalidOperationException("Home33 preparation ended without an actor.");
                Home33DqActor? completed = preparation.Current;
                if (completed != null)
                {
                    actor = completed;
                    preparation.Dispose(); preparation = null;
                    stage!.SetActive(true);
                    PrepareTarget();
                }
            }
            finally
            {
                double elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - started) *
                    1000d / System.Diagnostics.Stopwatch.Frequency;
                LastModelPreparationMilliseconds += elapsed;
                if (elapsed > MaximumPreparationStepMilliseconds)
                {
                    MaximumPreparationStepMilliseconds = elapsed;
                    MaximumPreparationStepOrdinal = PreparationStepCount + 1;
                }
                LastPreparationElapsedMilliseconds = (Time.realtimeSinceStartupAsDouble - preparationStarted) * 1000d;
                PreparationStepCount++;
            }
        }
        private void PrepareTarget()
        {
            Home33DqActor preparedActor = actor ?? throw new InvalidOperationException("Home33 actor is not prepared.");
            // Geometry/material/verified-normal ownership is independent of the current UI rectangle.
            TargetAllocationCount++;
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            { name = "OwnedHome33IdleTarget", useMipMap = false, autoGenerateMips = false,
                antiAliasing = 1, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            if (!target.Create()) throw new InvalidOperationException("Home33 render target unavailable.");
            if (camera33 == null)
            {
                var cameraObject = new GameObject("OwnedHome33IdleCamera", typeof(Camera));
                cameraObject.transform.SetParent(stage!.transform, false);
                camera33 = cameraObject.GetComponent<Camera>();
            }
            camera33.enabled = false; camera33.cullingMask = 1 << 30;
            camera33.clearFlags = CameraClearFlags.SolidColor; camera33.backgroundColor = Color.clear;
            camera33.allowHDR = false; camera33.allowMSAA = false;
            camera33.orthographic = true; camera33.aspect = width / (float)height;
            Bounds bounds = binding!.framingBounds;
            Vector3 center = stage!.transform.TransformPoint(bounds.center);
            Vector3 view = binding.viewDirection.normalized;
            float distance = bounds.extents.magnitude + 3f;
            camera33.transform.position = center + view * distance;
            camera33.transform.LookAt(center, Vector3.up);
            Vector3 right = camera33.transform.right, up = camera33.transform.up, extents = bounds.extents;
            float halfWidth = Mathf.Abs(right.x) * extents.x + Mathf.Abs(right.y) * extents.y + Mathf.Abs(right.z) * extents.z;
            float halfHeight = Mathf.Abs(up.x) * extents.x + Mathf.Abs(up.y) * extents.y + Mathf.Abs(up.z) * extents.z;
            camera33.orthographicSize = Mathf.Max(.1f, Mathf.Max(halfHeight / .9f, halfWidth / (camera33.aspect * .88f)));
            // Put the complete clip union at viewport (.50, .495), without per-frame tracking.
            camera33.transform.position += up * (camera33.orthographicSize * .01f);
            camera33.nearClipPlane = .01f; camera33.farClipPlane = distance + bounds.extents.magnitude + 3f;
            camera33.targetTexture = target;
            Vector3 keyDirection = (view + Vector3.up * .45f - right * .2f).normalized;
            var block = new MaterialPropertyBlock();
            for (int index = 0; index < 26; index++)
            {
                MeshRenderer renderer = index == 25 ? preparedActor.HairRenderer : preparedActor.BodyRenderer(index);
                renderer.GetPropertyBlock(block);
                block.SetFloat("_PreviewLightingEnabled", 1f);
                block.SetVector("_PreviewKeyDirection", keyDirection);
                block.SetColor("_PreviewKeyColor", Color.white);
                block.SetFloat("_PreviewAmbient", .28f);
                renderer.SetPropertyBlock(block);
            }
            image!.raycastTarget = false; image.color = Color.white; image.enabled = false;
            cachedFrameReady = false; IsReady = false; clock.Reset();
        }
        private void Fail(Exception error)
        {
            FailureDetails = error.ToString();
            FailureCode = "home33_preview_failed";
            RequiresExplicitRetry = true;
            Release(); ReadyChanged?.Invoke();
        }
        private void ReleaseTarget()
        {
            IsReady = false; cachedFrameReady = false;
            if (image != null) { image.texture = null; image.enabled = false; }
            if (camera33 != null) { camera33.enabled = false; camera33.targetTexture = null; }
            if (target != null) { target.Release(); Destroy(target); target = null; }
            clock.Reset();
        }
        public void Release()
        {
            ServiceStageTransformAccess();
            preparation?.Dispose(); preparation = null;
            install?.Dispose(); install = null;
            ReleaseTarget(); warmUntil = 0d;
            actor?.Dispose(); actor = null;
            camera33 = null;
            if (stage != null) { stage.SetActive(false); Destroy(stage); stage = null; }
        }
        private void OnLowMemory()
        {
            if (shown) return; // Visible ownership is unchanged; evict only the optional navigation cache.
            Release(); verifiedRoot = null; verifiedPackageSha = null;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private void OnApplicationPause(bool value)
        {
            ServiceStageTransformAccess();
            paused = value;
            if (value && !shown) Release();
        }
        private void OnDisable() { shown = false; Release(); }
        private void OnDestroy() { Application.lowMemory -= OnLowMemory; ReadyChanged = null; Release(); }
    }
}
