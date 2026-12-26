#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    /// <summary>Exact public file pins supplied after the artist's frozen handoff.</summary>
    [Serializable]
    public sealed class ImpulseNeutralFilePin
    {
        public string AssetPath = string.Empty;
        public string Sha256 = string.Empty;
    }

    public sealed class ImpulseNeutralImportRequest
    {
        public string FbxAssetPath = string.Empty;
        public string ProductionPrefabAssetPath = string.Empty;
        public string BindingAssetPath = string.Empty;
        public string BodyRootPath = string.Empty;
        public string HairRootPath = string.Empty;
        public Vector3 ViewDirection = Vector3.forward;
        public ImpulseNeutralFilePin[] FilePins = Array.Empty<ImpulseNeutralFilePin>();
    }

    /// <summary>
    /// Editor-only, opt-in import. It never fetches or copies artist data and never writes
    /// the accepted HQ scene; a later authorized scene bind is a separate operation.
    /// </summary>
    public static partial class ImpulseNeutralSourceImporter
    {
        public const string ArtRoot = "Assets/Dvoroviki/ImpulseRuntime/Art/";

        public static bool TryValidateRequest(ImpulseNeutralImportRequest? request, out string reason)
        {
            if (request == null || !SafeAssetPath(request.FbxAssetPath) ||
                !request.FbxAssetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ||
                !SafeAssetPath(request.ProductionPrefabAssetPath) ||
                !request.ProductionPrefabAssetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                !SafeAssetPath(request.BindingAssetPath) ||
                !request.BindingAssetPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) ||
                request.FilePins == null || request.FilePins.Length == 0)
            { reason = "paths_or_pins_missing"; return false; }
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool includesFbx = false;
            foreach (ImpulseNeutralFilePin pin in request.FilePins)
            {
                if (pin == null || !SafeAssetPath(pin.AssetPath) ||
                    !AllowedSourceExtension(pin.AssetPath) ||
                    !ImpulseNeutralBinding.IsLowerSha256(pin.Sha256) ||
                    !paths.Add(pin.AssetPath))
                { reason = "source_pin_invalid"; return false; }
                if (string.Equals(pin.AssetPath, request.FbxAssetPath,
                    StringComparison.OrdinalIgnoreCase)) includesFbx = true;
            }
            if (!includesFbx) { reason = "fbx_pin_missing"; return false; }
            if (string.IsNullOrWhiteSpace(request.BodyRootPath) ||
                string.IsNullOrWhiteSpace(request.HairRootPath))
            { reason = "renderer_paths_missing"; return false; }
            reason = string.Empty;
            return true;
        }

        public static void VerifyFrozenFiles(ImpulseNeutralImportRequest request)
        {
            if (!TryValidateRequest(request, out string reason))
                throw new ArgumentException("Neutral import request invalid: " + reason);
            foreach (ImpulseNeutralFilePin pin in request.FilePins)
            {
                string file = AbsoluteAssetPath(pin.AssetPath);
                if (!File.Exists(file) || !string.Equals(HashFile(file), pin.Sha256,
                    StringComparison.Ordinal))
                    throw new IOException("Frozen neutral input missing or changed: " + pin.AssetPath);
            }
        }

        public static GameObject VerifyAndImportRaw(ImpulseNeutralImportRequest request)
        {
            VerifyFrozenFiles(request);
            AssetDatabase.ImportAsset(request.FbxAssetPath, ImportAssetOptions.ForceSynchronousImport);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(request.FbxAssetPath);
            if (prefab == null)
                throw new IOException("Pinned neutral FBX did not import as a GameObject.");
            VerifyFrozenFiles(request);
            return prefab;
        }

        public static ImpulseNeutralBinding ImportVerified(ImpulseNeutralImportRequest request)
        {
            VerifyFrozenFiles(request);
            string bindingFile = AbsoluteAssetPath(request.BindingAssetPath);
            if (File.Exists(bindingFile) ||
                AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(request.BindingAssetPath) != null)
                throw new IOException("Neutral binding target must be fresh; no overwrite is allowed.");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(request.ProductionPrefabAssetPath);
            if (prefab == null) throw new IOException("Verified production prefab is missing.");
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                    if (material == null || material.shader == null ||
                        !material.shader.name.StartsWith("Dvoroviki/ImpulseNeutral", StringComparison.Ordinal))
                        throw new InvalidOperationException("Raw FBX/stock material is not a production adapter.");
            string fbxSha256 = string.Empty;
            foreach (ImpulseNeutralFilePin pin in request.FilePins)
                if (string.Equals(pin.AssetPath, request.FbxAssetPath,
                    StringComparison.OrdinalIgnoreCase)) fbxSha256 = pin.Sha256;
            var binding = ScriptableObject.CreateInstance<ImpulseNeutralBinding>();
            try
            {
                binding.Configure(prefab, fbxSha256, request.BodyRootPath,
                    request.HairRootPath, request.ViewDirection);
                AssetDatabase.CreateAsset(binding, request.BindingAssetPath);
                AssetDatabase.SaveAssets();
                return binding;
            }
            catch
            {
                // Preserve a partially created asset for explicit review; never auto-delete it.
                if (!AssetDatabase.Contains(binding)) UnityEngine.Object.DestroyImmediate(binding);
                throw;
            }
        }

        private static bool SafeAssetPath(string? path) =>
            !string.IsNullOrWhiteSpace(path) &&
            path!.StartsWith(ArtRoot, StringComparison.Ordinal) &&
            !path.Contains("..") && !path.Contains("\\") && !path.Contains("//") &&
            !path.EndsWith("/", StringComparison.Ordinal) &&
            path.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) < 0 &&
            path.IndexOf("/.tripo/", StringComparison.OrdinalIgnoreCase) < 0 &&
            path.IndexOf("/secrets/", StringComparison.OrdinalIgnoreCase) < 0 &&
            path.IndexOf("/keys/", StringComparison.OrdinalIgnoreCase) < 0 &&
            path.IndexOf("/.env", StringComparison.OrdinalIgnoreCase) < 0;

        private static bool AllowedSourceExtension(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            return extension == ".fbx" || extension == ".png" || extension == ".jpg" ||
                extension == ".jpeg" || extension == ".tga" || extension == ".exr" ||
                extension == ".f32" || extension == ".mat" || extension == ".json";
        }

        private static string AbsoluteAssetPath(string assetPath)
        {
            if (!SafeAssetPath(assetPath)) throw new IOException("Neutral asset path is not owned.");
            string assets = Path.GetFullPath(Application.dataPath);
            string relative = assetPath.Substring("Assets/".Length)
                .Replace('/', Path.DirectorySeparatorChar);
            string full = Path.GetFullPath(Path.Combine(assets, relative));
            if (!full.StartsWith(assets + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
                throw new IOException("Neutral input escapes Unity Assets.");
            DirectoryInfo? cursor = new FileInfo(full).Directory;
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Neutral input has a reparse ancestor.");
                if (string.Equals(cursor.FullName, assets, StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Neutral input Assets ancestor is missing.");
            if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Neutral input is not a regular file.");
            return full;
        }

        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
