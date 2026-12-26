#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    /// <summary>Copy-only legacy binding with a protected exact migration request.
    /// A lost reply never causes changed legacy bytes or a new command to be imported.</summary>
    public sealed class R1MigrationFlow
    {
        private readonly R1HttpApi api;
        private readonly WireCodec codec;
        private readonly R1LocalProfile local;
        public R1MigrationFlow(R1HttpApi api, WireCodec codec, R1LocalProfile local)
        { this.api = api; this.codec = codec; this.local = local; }
        public async Task<ProfileState> Import(string legacyRoot, string r1Root, R1Credentials credentials, CancellationToken cancel)
        {
            if (!credentials.FixtureOnly || credentials.ProfileKey != local.ProfileKey) throw new R1ApiException("forbidden", 403);
            string slot = local.Slot, sourceHero = "internal-impulse-" + local.Slot.ToLowerInvariant();
            JObject? exact = local.ReadFeatureRecord("migration-exact");
            if (exact != null && (exact["schema"]?.Value<int>() != 1 || exact["contract"]?.Value<string>() != WireContractPin.Sha256))
                throw new R1ApiException("upgrade_required", 0); // Do not rewrite unknown records.
            if (exact != null && exact["profile_key"]?.Value<string>() != credentials.ProfileKey) throw new R1ApiException("forbidden", 403);
            ProfileState profile = await api.GetProfileAsync(credentials, cancel);
            string firstHero = profile.heroes.First().hero_id;
            if (profile.migration != null)
            {
                if (profile.migration.profile_slot != slot || profile.migration.source_hero_id != sourceHero || profile.migration.server_hero_id != firstHero ||
                    exact != null && profile.migration.source_sha256 != exact["source_sha256"]?.Value<string>())
                    throw new R1ApiException("migration_conflict", 409);
                if (exact != null) { exact["acknowledged"] = true; local.WriteFeatureRecord("migration-exact", exact); }
                local.SaveSnapshot(profile); return profile;
            }
            if (exact == null)
            {
                string path = MvpMigration.Contained(MvpMigration.SafeRoot(legacyRoot), "hq-demo-" + slot.ToLowerInvariant() + "/snapshot-v2.json");
                MvpMigration.VerifyAncestors(path);
                if (new FileInfo(path).Length > 786432) throw new InvalidDataException("Legacy snapshot exceeds migration bound.");
                byte[] bytes = File.ReadAllBytes(path); string sha = MvpMigration.Hash(bytes);
                MvpSnapshot source = codec.Decode<MvpSnapshot>(bytes);
                if (source.profileId != "internal-hq-demo-" + slot.ToLowerInvariant() || source.heroId != sourceHero)
                    throw new InvalidDataException("Selected local identity mismatch.");
                string backup = new MvpMigration(legacyRoot, r1Root).CreateBackup(); local.RememberBackup(backup);
                string id = Guid.NewGuid().ToString("D");
                byte[] body = codec.Encode(new Migration { command_id = id, migration_id = id, expected_revision = profile.revision,
                    format = "mvp002-v2", profile_slot = slot, local_payload_base64 = Convert.ToBase64String(bytes), sha256 = sha });
                exact = new JObject { ["schema"] = 1, ["contract"] = WireContractPin.Sha256, ["profile_key"] = credentials.ProfileKey,
                    ["source_sha256"] = sha, ["source_hero"] = sourceHero, ["server_hero"] = firstHero,
                    ["request_base64"] = Convert.ToBase64String(body), ["backup_id"] = backup, ["acknowledged"] = false };
                local.WriteFeatureRecord("migration-exact", exact); // Before any import mutation.
            }
            byte[] pending = Convert.FromBase64String(exact["request_base64"]!.Value<string>()!);
            ProfileState imported = await api.ReplayAsync<Migration, ProfileState>("/v1/profile/import-mvp", pending, credentials, cancel);
            if (imported.profile_key != credentials.ProfileKey || imported.migration == null ||
                imported.migration.source_sha256 != exact["source_sha256"]!.Value<string>() || imported.migration.source_hero_id != sourceHero ||
                imported.migration.server_hero_id != exact["server_hero"]!.Value<string>() || imported.migration.profile_slot != slot)
                throw new R1ApiException("protocol_error", 0);
            exact["acknowledged"] = true; local.WriteFeatureRecord("migration-exact", exact); local.SaveSnapshot(imported);
            return imported;
        }
    }
}
