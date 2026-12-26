#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    /// <summary>New versioned client namespace only. Does not rewrite a single MVP save.</summary>
    public sealed class R1LocalProfile
    {
        private readonly string root;
        private readonly IPayloadProtector protector;
        private InternalChannelLease? internalChannel;
        public void SetInternalChannel(InternalChannelLease? lease) => internalChannel=lease;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        public R1LocalProfile(string root, string slot, IPayloadProtector? payloadProtector = null)
        {
            if (slot != "A" && slot != "B") throw new ArgumentException("Unknown local slot.");
            Slot = slot; this.root = MvpMigration.Contained(MvpMigration.SafeRoot(root), "slot-" + slot);
            protector = payloadProtector ?? R1PlatformSecurity.PayloadProtector("R1LocalProfile:" + slot + ":" + this.root);
        }
        public string Slot { get; }
        public string DeviceRoot
        {
            get
            {
                string folder = Read("device-location")?["folder"]?.Value<string>() ?? "device";
                if (folder != "device" && !System.Text.RegularExpressions.Regex.IsMatch(folder, "^device-recovery-[0-9a-f]{32}$"))
                    throw new InvalidDataException("Protected device location mismatch.");
                return MvpMigration.Contained(root, folder);
            }
        }
        public string NewRecoveryDeviceRoot() => MvpMigration.Contained(root, "device-recovery-" + Guid.NewGuid().ToString("N"));
        public void ActivateRecoveredDeviceRoot(string path, string confirmedProfileKey)
        {
            string full = Path.GetFullPath(path), folder = Path.GetFileName(full);
            if (confirmedProfileKey != ProfileKey || full != MvpMigration.Contained(root, folder) ||
                !System.Text.RegularExpressions.Regex.IsMatch(folder, "^device-recovery-[0-9a-f]{32}$"))
                throw new InvalidDataException("Recovered identity must prove this exact profile.");
            Write("device-location", new JObject { ["folder"] = folder });
        }
        public string QueueRoot => MvpMigration.Contained(root, "outbox");
        public string ActivityRoot => MvpMigration.Contained(root, "measured-walk");
        public bool CachedProfileRequiresRefresh { get; private set; }
        public ProfileState? CachedProfile
        {
            get
            {
                JObject? saved = Read("server-state"); CachedProfileRequiresRefresh = false;
                if (saved == null) return null;
                if (saved["profile_key"]?.Value<string>() != ProfileKey)
                    throw new InvalidDataException("Cached profile binding mismatch; original record retained.");
                JToken? equipped = saved["equipped_item_ids"];
                if (equipped == null || equipped.Type == JTokenType.Null)
                {
                    CachedProfileRequiresRefresh = true;
                    return null; // Unsupported cache is not a live ProfileState. Never synthesize [] or write here.
                }
                return saved.ToObject<ProfileState>();
            }
        }
        public void SaveSession(R1Credentials credentials, Uri endpoint)
        {
            internalChannel?.CheckBoundProfile(credentials.ProfileKey);
            if (credentials.Purpose != "profile_login" || credentials.ProfileKey != ProfileKey)
                throw new InvalidDataException("Only this profile login may be persisted; fresh account authority is memory-only.");
            credentials.ValidateAudience(endpoint, credentials.FixtureOnly);
            Write("session", new JObject { ["schema"] = 1, ["endpoint"] = endpoint.AbsoluteUri,
                ["access_token"] = credentials.Bearer, ["token_type"] = "Bearer", ["purpose"] = credentials.Purpose,
                ["expires_utc"] = credentials.Expires.ToString("o"), ["profile_key"] = credentials.ProfileKey,
                ["fixture_only"] = credentials.FixtureOnly, ["age_policy_state"] = credentials.AgePolicyState });
        }
        public R1Credentials? RestoreSession(Uri endpoint)
        {
            JObject? saved = Read("session");
            if (saved == null || saved["revoked"]?.Value<bool>() == true) return null;
            if (saved["schema"]?.Value<int>() != 1 || saved["endpoint"]?.Value<string>() != endpoint.AbsoluteUri ||
                saved["profile_key"]?.Value<string>() != ProfileKey || saved["purpose"]?.Value<string>() != "profile_login")
                throw new InvalidDataException("Protected session scope mismatch; original record retained.");
            R1Credentials result = R1Credentials.FromSession(new Session { access_token = saved["access_token"]!.Value<string>()!,
                token_type = "Bearer", purpose = "profile_login", expires_utc = saved["expires_utc"]!.Value<string>()!,
                profile_key = ProfileKey, fixture_only = saved["fixture_only"]!.Value<bool>(), age_policy_state = StrictContentJson.Text(saved["age_policy_state"]) }, endpoint);
            if (result.Expires <= DateTimeOffset.UtcNow) { result.Dispose(); return null; }
            return result;
        }
        public void RevokeCachedSession() { internalChannel?.CheckOperator();Write("session", new JObject { ["schema"] = 1, ["revoked"] = true }); }
        internal JObject? ReadFeatureRecord(string name) => Read(name);
        internal void WriteFeatureRecord(string name, JObject value) { internalChannel?.BeforeFeatureWrite(name,value);Write(name,value); }
        public string? ProfileKey
        {
            get { JObject? binding = Read("binding"); return binding == null ? null : StrictContentJson.Text(binding["profile_key"]); }
        }
        public void Bind(ProfileState profile, Uri endpoint)
        {
            internalChannel?.CheckBoundProfile(profile.profile_key);
            JObject? old = Read("binding");
            if (old != null && (old["profile_key"]!.Value<string>() != profile.profile_key || old["endpoint"]!.Value<string>() != endpoint.AbsoluteUri))
                throw new InvalidDataException("Existing A/B binding differs; recovery must be explicit.");
            if (old == null) Write("binding", new JObject { ["schema"] = 1, ["slot"] = Slot, ["profile_key"] = profile.profile_key, ["endpoint"] = endpoint.AbsoluteUri });
            SaveSnapshot(profile);
        }
        public void SaveSnapshot(ProfileState profile)
        {
            internalChannel?.CheckBoundProfile(profile.profile_key);
            if (ProfileKey != profile.profile_key) throw new InvalidDataException("Cannot cache another profile.");
            JObject? old = Read("server-state");
            if (old != null && old["revision"]!.Value<long>() > profile.revision) throw new InvalidDataException("Cannot roll server state backwards.");
            // Whole server snapshot, never add receipt deltas locally.
            Write("server-state", JObject.FromObject(profile, JsonSerializer.Create(new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore, TypeNameHandling = TypeNameHandling.None })));
            CachedProfileRequiresRefresh = false; // Only after the existing authoritative snapshot write succeeds.
        }
        public string StableMigrationId(string sourceHash)
        {
            internalChannel?.CheckBoundProfile(ProfileKey ?? "");
            JObject? value = Read("migration-request");
            if (value != null)
            {
                if (value["source_sha256"]!.Value<string>() != sourceHash) throw new InvalidDataException("Source changed after migration started; original request retained.");
                return StrictContentJson.Text(value["migration_id"]);
            }
            string id = Guid.NewGuid().ToString("D");
            Write("migration-request", new JObject { ["migration_id"] = id, ["source_sha256"] = sourceHash }); return id;
        }
        public void RememberBackup(string id)
        { if (Read("backup") == null) Write("backup", new JObject { ["snapshot_id"] = id }); }
        public void SaveReading(string storyId, string family, string presentation, int page, bool completed)
        {
            if (page < 0 || page > 256) throw new ArgumentOutOfRangeException(nameof(page));
            JObject value = Read("reading") ?? new JObject();
            JObject? old = value[storyId] as JObject;
            LocalContentResume20.RequireWritableVersion(value[storyId]);
            long order = LocalContentResume20.NextOrder(value);
            value[storyId] = new JObject { ["family"] = family, ["presentation"] = presentation, ["page"] = page,
                ["completed"] = completed || old?["completed"]?.Value<bool>() == true,
                ["content_version"] = LocalContentResume20.ContentVersion, ["resume_order"] = order };
            Write("reading", value); // No optional personal answer field exists.
        }
        public bool StoryCompleted(string id) => Read("reading")?[id]?["completed"]?.Value<bool>() == true;
        public int ReadingPage(string id, string presentation, int pageCount)
        {
            JToken? value = Read("reading")?[id];
            if (value == null || value["completed"]?.Value<bool>() == true || value["presentation"]?.Value<string>() != presentation) return 0;
            return StrictContentJson.Integer(value["page"], 0, pageCount - 1);
        }
        public void SavePuzzle(string id, string answer, bool solved) => SavePuzzleState21(id, answer, solved, null);
        internal PuzzleHelp21 SavePuzzleWithHelp21(string id, string answer, bool solved, PuzzleHelp21 help) =>
            SavePuzzleState21(id, answer, solved, help);
        internal JObject? ReadPuzzleAdaptation22() => Read(PuzzleAdaptation22Store.RecordName);
        internal void WritePuzzleAdaptation22(JObject value) => Write(PuzzleAdaptation22Store.RecordName,value);
        internal PuzzleHelp21 SavePuzzleWithAdaptation22(R1Puzzle item,string answer,bool solved,PuzzleHelp21 help,bool walkthroughViewed) =>
            SavePuzzleState21(item.Id,answer,solved,help,item,walkthroughViewed);
        internal void MarkPuzzleWalkthrough22(string id)
        {
            JObject value=Read("puzzles") ?? throw new InvalidDataException("Puzzle progress unavailable.");
            LocalContentResume20.RequireWritableVersion(value[id]);
            if(!(value[id] is JObject old) || !PuzzleHelp21.Read(old).CanSave)throw new InvalidDataException("Unknown puzzle progress retained.");
            bool viewed=PuzzleAdaptation22Facts.ReadViewed(old);
            if(viewed || (bool)old["solved"]!)return; // Later practice/rereading is not a new adaptation event.
            JObject record=(JObject)old.DeepClone();record[PuzzleAdaptation22Facts.Viewed]=PuzzleAdaptation22Facts.EncodeViewed(true);value[id]=record;Write("puzzles",value);
        }
        private PuzzleHelp21 SavePuzzleState21(string id, string answer, bool solved, PuzzleHelp21? help,R1Puzzle? adaptationPuzzle=null,bool walkthroughViewed=false)
        {
            JObject value = Read("puzzles") ?? new JObject();
            LocalContentResume20.RequireWritableVersion(value[id]);
            PuzzleHelp21 current = PuzzleHelp21.Read(value[id]);
            if (!current.CanSave) throw new InvalidDataException("Saved puzzle/help record retained without overwrite.");
            PuzzleHelp21 merged = help == null ? current : PuzzleHelp21.Merge(current, help);
            JObject record = value[id] is JObject old ? (JObject)old.DeepClone() : new JObject();
            bool before = record["solved"]?.Value<bool>() == true;
            record["answer"] = StrictContentJson.Object(answer);
            record["solved"] = solved || before;
            record["content_version"] = LocalContentResume20.ContentVersion;
            record["resume_order"] = LocalContentResume20.NextOrder(value);
            if (help != null) record["help21"] = merged.Encode();
            if(solved && !before && adaptationPuzzle!=null)
                PuzzleAdaptation22Facts.TryStamp(record,(long)record["resume_order"]!,merged.Hints>=2,walkthroughViewed);
            value[id] = record; // Keep pending_sync/reward/other fields; help never grants completion or rewards.
            Write("puzzles", value);
            return merged;
        }
        public bool PuzzleSolved(string id) => Read("puzzles")?[id]?["solved"]?.Value<bool>() == true;
        public string? SavedPuzzleAnswer(string id) => Read("puzzles")?[id]?["answer"]?.ToString(Formatting.None);
        // Local reading preferences never use network authority, queues or personal answers.
        public ReadingPreferences20 LoadReadingPreferences20() => ReadingPreferences20.Read(Read("reading-preferences20"));
        public void SaveReadingPreferences20(int textPercent, bool evening)
        {
            ReadingPreferences20 current = LoadReadingPreferences20();
            if (!current.CanSave) throw new InvalidDataException("Unknown reading settings retained.");
            Write("reading-preferences20", ReadingPreferences20.Create(textPercent, evening));
        }
        public void SaveMatch(MatchReference match)
        {
            internalChannel?.CheckBoundProfile(ProfileKey ?? "");
            Write("match", new JObject { ["match_id"] = match.match_id, ["seat"] = match.seat, ["revision"] = match.revision,
                ["state"] = match.state, ["rules_version"] = match.rules_version, ["room_code"] = match.room_code });
        }
        public MatchReference? RestoreMatch()
        { JObject? value = Read("match"); return value?.ToObject<MatchReference>(); }
        public void SaveNearbyMemory(int guests)
        { Write("nearby-last", new JObject { ["guests"] = guests, ["completed"] = true, ["xp"] = 0, ["steps"] = 0, ["sparks"] = 0 }); }
        private JObject? Read(string name)
        {
            string path = PathFor(name);
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > 3 * 1024 * 1024) throw new InvalidDataException("Local R1 record exceeds bound.");
            byte[] bytes = protector.Unprotect(File.ReadAllBytes(path));
            try { return StrictContentJson.Object(Utf8.GetString(bytes), 2 * 1024 * 1024); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }
        private void Write(string name, JObject data)
        {
            MvpMigration.VerifyAncestors(root); Directory.CreateDirectory(root);
            string path = PathFor(name);
            using (var locked = new FileStream(MvpMigration.Contained(root, "state.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                byte[] raw = Utf8.GetBytes(data.ToString(Formatting.None)); byte[] encrypted;
                try { encrypted = protector.Protect(raw); } finally { Array.Clear(raw, 0, raw.Length); }
                string temp = MvpMigration.Contained(root, "pending-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(encrypted, 0, encrypted.Length); stream.Flush(true); }
                if (File.Exists(path)) File.Replace(temp, path, path + ".previous"); else File.Move(temp, path);
            }
        }
        private string PathFor(string name) => MvpMigration.Contained(root, name + R1PlatformSecurity.ProtectedExtension);
    }
}
