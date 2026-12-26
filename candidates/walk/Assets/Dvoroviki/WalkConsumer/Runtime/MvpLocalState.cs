#nullable enable
#if UNITY_EDITOR || DV_OFFLINE_MVP
using System;
using System.IO;
using System.Text;
using Dvoroviki.Headquarters.Client;
using UnityEngine;

namespace Dvoroviki.WalkConsumer.Client
{
    /// <summary>Only the first offline preview's local selection and save namespace.</summary>
    public static class MvpLocalState
    {
        public static string BaseRoot => Path.GetFullPath(Path.Combine(Application.persistentDataPath, "FirstPlayable-v1"));
        public static string ResolveRoot()
        {
            string root = BaseRoot;
            foreach (string argument in Environment.GetCommandLineArgs())
                if (argument.StartsWith("--mvp-proof-session=", StringComparison.Ordinal))
                {
                    string token = argument.Substring("--mvp-proof-session=".Length);
                    if (!Guid.TryParseExact(token, "N", out Guid id) || id == Guid.Empty)
                        throw new InvalidDataException("Invalid owned proof session.");
                    root = Path.Combine(root, "proof-" + token);
                }
            return ValidateRoot(root);
        }
        public static bool IsMvpRoot(string path)
        {
            if (!Path.IsPathFullyQualified(path)) return false;
            string full = Path.GetFullPath(path);
            return full == BaseRoot || string.Equals(Path.GetDirectoryName(full), BaseRoot, StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(full).StartsWith("proof-", StringComparison.Ordinal) &&
                Guid.TryParseExact(Path.GetFileName(full).Substring(6), "N", out _);
        }
        public static string ValidateRoot(string path)
        {
            if (!IsMvpRoot(path)) throw new IOException("MVP save escaped its namespace.");
            string full = Path.GetFullPath(path);
            DirectoryInfo? cursor = new DirectoryInfo(full);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("MVP save crosses a reparse point.");
                cursor = cursor.Parent;
            }
            return full;
        }
        public static SyntheticProfileSlot LoadProfile(string root)
        {
            string path = Path.Combine(ValidateRoot(root), "selected-profile.txt");
            if (!File.Exists(path)) return SyntheticProfileSlot.A;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || new FileInfo(path).Length != 1)
                throw new InvalidDataException("Invalid profile selection; preserved.");
            string saved = File.ReadAllText(path, new UTF8Encoding(false, true));
            return saved == "A" ? SyntheticProfileSlot.A : saved == "B" ? SyntheticProfileSlot.B :
                throw new InvalidDataException("Unknown local profile selection; preserved.");
        }
        public static void SaveProfile(string root, SyntheticProfileSlot slot)
        {
            if (slot != SyntheticProfileSlot.A && slot != SyntheticProfileSlot.B) throw new ArgumentOutOfRangeException(nameof(slot));
            string path = Path.Combine(ValidateRoot(root), "selected-profile.txt");
            if (File.Exists(path)) _ = LoadProfile(root);
            Directory.CreateDirectory(root);
            string temp = Path.Combine(root, "selection-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.WriteByte(slot == SyntheticProfileSlot.A ? (byte)'A' : (byte)'B'); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
    }
}
#endif
