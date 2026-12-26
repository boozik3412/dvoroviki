using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Dvoroviki.ChalkDuel;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.Arenas.ChalkDuel.Tests.Editor
{
    public sealed class ModelPluginContractTests
    {
        [Test]
        public void GeneratedPluginExposesAcceptedVersionsWithoutUnityDependency()
        {
            Assert.That(Game.RulesVersion, Is.EqualTo("chalk-duel-0.1.0"));
            Assert.That(TeachingBot.PolicyVersion, Is.EqualTo("teaching-bot-0.1.0"));
            Assert.That(typeof(Game).Assembly.GetName().Name, Is.EqualTo("ChalkDuel"));
            Assert.That(typeof(Game).Assembly.GetReferencedAssemblies()
                .Any(item => item.Name.StartsWith("UnityEngine", StringComparison.Ordinal)), Is.False);
        }

        [Test]
        public void GeneratedPluginCarriesTheCanonicalWinningLineQuery()
        {
            Game game = Game.Create(GameMode.Main);
            foreach ((int row, int column) in new[]
            {
                (0, 0), (1, 0), (0, 1), (1, 2), (0, 3), (2, 0), (0, 4), (2, 2), (0, 2)
            })
            {
                MoveResult result = game.Play(new Move(game.NextPlayer, row, column));
                Assert.That(result.Accepted, Is.True);
                game = result.Game;
            }
            Assert.That(game.Outcome, Is.EqualTo(GameOutcome.XWins));
            Assert.That(game.WinningLine.Select(cell => $"{cell.Row},{cell.Column}"),
                Is.EqualTo(new[] { "0,0", "0,1", "0,2", "0,3", "0,4" }));
        }

        [Test]
        public void GeneratedManifestMatchesTheImportedDll()
        {
            string modelRoot = Path.Combine(Application.dataPath, "Dvoroviki", "Arenas", "ChalkDuel", "Model");
            string dllPath = Path.Combine(modelRoot, "ChalkDuel.dll");
            string manifestPath = Path.Combine(modelRoot, "ChalkDuel.model-build.json");
            Assert.That(File.Exists(dllPath), Is.True, "Generated DLL is missing.");
            Assert.That(File.Exists(manifestPath), Is.True, "Generated model manifest is missing.");
            ModelBuildManifest manifest = JsonUtility.FromJson<ModelBuildManifest>(File.ReadAllText(manifestPath));
            Assert.That(manifest, Is.Not.Null);
            Assert.That(manifest.state, Is.EqualTo("materialized"));
            Assert.That(manifest.revision, Does.Match("^[0-9a-f]{40}$"));
            Assert.That(manifest.model_tree, Does.Match("^[0-9a-f]{40}$"));
            Assert.That(manifest.rules_version, Is.EqualTo(Game.RulesVersion));
            Assert.That(manifest.bot_policy_version, Is.EqualTo(TeachingBot.PolicyVersion));
            Assert.That(manifest.dll_sha256, Is.EqualTo(Sha256(dllPath)));
            Assert.That(manifest.dll_size_bytes, Is.EqualTo(new FileInfo(dllPath).Length));
            Assert.That(FileVersionInfo.GetVersionInfo(dllPath).ProductVersion,
                Is.EqualTo("1.0.0+" + manifest.revision));
        }

        private static string Sha256(string path)
        {
            using SHA256 sha = SHA256.Create();
            using FileStream stream = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        }

        [Serializable]
        private sealed class ModelBuildManifest
        {
            public string state;
            public string revision;
            public string model_tree;
            public string rules_version;
            public string bot_policy_version;
            public string dll_sha256;
            public long dll_size_bytes;
        }
    }
}
