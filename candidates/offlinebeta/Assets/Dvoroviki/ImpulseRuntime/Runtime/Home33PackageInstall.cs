#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;

namespace Dvoroviki.ImpulseRuntime
{
    // APK jar and desktop file URLs share Unity's built-in transport. One file at a time,
    // direct to the versioned owned cache; no whole-package RAM buffer or external service.
    public sealed class Home33PackageInstall : IDisposable
    {
        private readonly Home33IdleBinding binding;
        private UnityWebRequest? request;
        private UnityWebRequestAsyncOperation? operation;
        private string? partial;
        private int index;
        private bool disposed;
        public string Root { get; }
        public Exception? Failure { get; private set; }
        public bool Complete => index == binding.files.Length && Failure == null;
        public int StepCalls { get; private set; }
        public double MaximumStepMilliseconds { get; private set; }
        public int CompletedFileCount => index;
        public int CachedFilesVerified { get; private set; }
        public Home33PackageInstall(Home33IdleBinding binding)
        {
            this.binding = binding;
            binding.Validate();
            Root = Path.Combine(Application.temporaryCachePath, "Dvoroviki-Home33", binding.packageSha256);
            Directory.CreateDirectory(Root);
        }

        public void Step()
        {
            if (disposed || Complete || Failure != null) return;
            StepCalls++;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                // Do not impose one whole frame per already-cached file. Every file still receives
                // the exact SHA check; cap each batch at8files and yield after2ms between files.
                for (int verifiedThisStep = 0; verifiedThisStep < 8 && !Complete; verifiedThisStep++)
                {
                    Home33File file = binding.files[index];
                    string destination = Path.Combine(Root, file.path.Replace('/', Path.DirectorySeparatorChar));
                    if (request != null)
                    {
                        if (!operation!.isDone) return;
                        if (request.result != UnityWebRequest.Result.Success)
                            throw new IOException("Home33 packaged file cannot be read: " + file.path);
                        request.Dispose(); request = null; operation = null;
                        if (partial == null || !Matches(partial, file))
                            throw new InvalidDataException("Home33 packaged file hash/size mismatch: " + file.path);
                        if (File.Exists(destination))
                            File.Move(destination, destination + ".invalid-" + Guid.NewGuid().ToString("N"));
                        File.Move(partial, destination); partial = null;
                        index++;
                        return;
                    }
                    if (Matches(destination, file))
                    {
                        index++; CachedFilesVerified++;
                        if ((System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000d /
                            System.Diagnostics.Stopwatch.Frequency >= 2d) return;
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    partial = destination + ".partial-" + Guid.NewGuid().ToString("N");
                    string sourceRoot = Application.streamingAssetsPath;
                    if (!sourceRoot.Contains("://")) sourceRoot = new Uri(Path.GetFullPath(sourceRoot)).AbsoluteUri;
                    // A .gz asset is unpacked/renamed by the Android asset pipeline. The transport-only
                    // .bytes suffix preserves original compressed bytes; cache names and SHA pins stay exact.
                    string packagedPath = file.path.EndsWith(".gz", StringComparison.Ordinal) ? file.path + ".bytes" : file.path;
                    string uri = sourceRoot.TrimEnd('/') + "/Home33/" + binding.packageSha256 + "/" + packagedPath;
                    request = new UnityWebRequest(uri, UnityWebRequest.kHttpVerbGET);
                    request.downloadHandler = new DownloadHandlerFile(partial) { removeFileOnAbort = true };
                    request.timeout = 60;
                    operation = request.SendWebRequest();
                    return; // Still only one in-flight packaged file request.
                }
            }
            catch (Exception error)
            {
                Failure = error;
                Dispose();
                if (error is OutOfMemoryException) throw;
            }
            finally
            {
                double elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - started) *
                    1000d / System.Diagnostics.Stopwatch.Frequency;
                MaximumStepMilliseconds = Math.Max(MaximumStepMilliseconds, elapsed);
            }
        }
        private static bool Matches(string path, Home33File file)
        {
            if (!File.Exists(path)) return false;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != file.bytes) return false;
            using var sha = SHA256.Create();
            return string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""),
                file.sha256, StringComparison.OrdinalIgnoreCase);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            request?.Abort(); request?.Dispose(); request = null; operation = null;
            // A partial file is never consumed. Any completed failed receipt remains in our cache.
        }
    }
}
