#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
namespace Dvoroviki.R1Android.Editor
{
    /// <summary>Optional exact-byte lane for a future frozen approved handoff.
    /// Manifest data is NOT owner authority: the agent must verify that separately.
    /// Nothing imports a foreign/WIP folder or changes accepted originals.</summary>
    public static class C03ApprovedArtGate
    {
        public static int ValidateOptional()
        {
            string root = Path.GetFullPath(Application.dataPath + "/Resources/R1ApprovedHeroes");
            string manifest = Path.Combine(root, "approved-exports.json");
            if (!Directory.Exists(root)) { Debug.Log("C03_ART_PROTOTYPE_ONLY no approved production exports"); return 0; }
            VerifyRegularAncestors(root);
            if (!File.Exists(manifest)) throw new InvalidDataException("Art lane exists without frozen approved manifest; no WIP fallback.");
            VerifyRegularAncestors(manifest);
            JObject value = JObject.Parse(File.ReadAllText(manifest));
            if (value["schema"]?.Value<string>() != "r1-approved-exports-v1" || value["exports"] is not JArray rows || rows.Count > 12)
                throw new InvalidDataException("Unknown approved-export manifest retained.");
            var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (JObject row in rows)
            {
                string archetype = row["archetype"]?.Value<string>() ?? ""; int stage = row["stage"]?.Value<int>() ?? -1;
                if (!new[] { "impulse", "bastion", "glyph" }.Contains(archetype) || stage < 0 || stage > 3 || !ids.Add(archetype + ":" + stage) ||
                    string.IsNullOrWhiteSpace(row["verified_owner_approval_reference"]?.Value<string>()) || string.IsNullOrWhiteSpace(row["frozen_source_commit"]?.Value<string>()))
                    throw new InvalidDataException("Missing explicit art decision/source identity; not implied by a build.");
                if (row["files"] is not JArray files || files.Count == 0 || files.Count > 128) throw new InvalidDataException("Bounded exact export file pins required.");
                foreach (JObject file in files)
                {
                    string relative = file["path"]!.Value<string>()!;
                    if (Path.IsPathRooted(relative) || relative.Contains('\\') || relative.Split('/').Any(part => part == ".." || part == ".")) throw new InvalidDataException("Art export path escape.");
                    string path = Path.GetFullPath(Path.Combine(root, relative));
                    if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Contained regular frozen art file required.");
                    VerifyRegularAncestors(path);
                    using SHA256 hash = SHA256.Create(); string sha = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                    if (sha != file["sha256"]?.Value<string>()) throw new InvalidDataException("Approved export byte drift; no substitute.");
                }
                string prefab = "Assets/Resources/R1ApprovedHeroes/" + archetype + "/stage-" + stage + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(prefab) == null) throw new InvalidDataException("Unity-ready approved prefab missing; no unapproved automatic conversion.");
            }
            return rows.Count;
        }
        private static void VerifyRegularAncestors(string path)
        {
            FileSystemInfo? current = File.Exists(path) ? new FileInfo(path) : new DirectoryInfo(path);
            while (current != null)
            {
                if ((current.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("No linked art input or ancestor.");
                current = current is FileInfo file ? file.Directory : ((DirectoryInfo)current).Parent;
            }
        }
    }
}
