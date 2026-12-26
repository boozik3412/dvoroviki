#nullable enable
#if UNITY_STANDALONE_WIN && DV_R1_INTERNAL_FIXTURE
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace Dvoroviki.R1.Presentation
{
    // Windows-only synthetic test input. No sensor or physical-walk claim,
    // wallet/progress seeds or Android exposure. Server validates every receipt.
    public sealed partial class R1Panel
    {
        public R1E02Session C04FixtureE02 => E02;
        public void C04FixtureDropNextReply() => api!.ArmOneE02MutationResponseLoss();
        public async Task C04FixtureEarnDay(int day)
        {
            const string root = "X:/Workspace/BuildTools/builds/dv-r1-android-20261022-c04";
            if (!Application.dataPath.Replace('\\', '/').StartsWith(root + "/builds/DV-R1-ANDROID-C04/", StringComparison.Ordinal) || !Environment.GetCommandLineArgs().Contains("--r1-fixture") || day < 0 || day > 11) throw new InvalidOperationException("Exact synthetic C04 Player fixture only.");
            string clock = root + "/pc-server/proof-clock.json";
            using var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(File.ReadAllText(clock))) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
            DateTimeOffset now = DateTimeOffset.Parse((string)JObject.Load(reader)["utc"]!, System.Globalization.CultureInfo.InvariantCulture);
            void Publish(DateTimeOffset value)
            {
                string temp = clock + ".player-incoming"; File.WriteAllText(temp, new JObject { ["utc"] = value.ToString("o") }.ToString()); File.Replace(temp, clock, null);
            }
            if (day > 0) { now = now.AddHours(23); Publish(now); }
            await ConnectProfile(); await E02.Refresh(credentials!, lifetime.Token); profile = local!.CachedProfile;
            ActivityLease lease = await api!.PostAsync<ActivityStart, ActivityLease>("/v1/activity/start", new ActivityStart { command_id = Guid.NewGuid().ToString("D"), expected_revision = profile!.revision, device_key = MvpMigration.Hash(Convert.FromBase64String(signer!.PublicKeySpkiBase64)), region_id = E02.State!.regions[Math.Min(day, 2)].region_key, capability = "android.step_counter.ready" }, credentials, lifetime.Token);
            long utc = now.ToUnixTimeMilliseconds(), ns = 1_000_000_000L + day * 86_400_000_000_000L;
            Publish(now.AddHours(1)); await ConnectProfile();
            var finish = new ActivityFinish { command_id = Guid.NewGuid().ToString("D"), event_id = Guid.NewGuid().ToString("D"), expected_revision = lease.revision, lease_id = lease.lease_id, segments = new[] { new Segment { segment_id = Guid.NewGuid().ToString("D"), source = "android.step_counter", boot_id = "android-boot-count:1901", phase = "measured", gap_reason = "None", start_utc_ms = utc, end_utc_ms = utc + 3600000, measured_steps = 9000, checkpoints = new[] { new Checkpoint { counter = 1000 + day * 9000, event_elapsed_nanos = ns, observed_elapsed_nanos = ns, observed_utc_ms = utc }, new Checkpoint { counter = 1000 + (day + 1) * 9000, event_elapsed_nanos = ns + 3_600_000_000_000L, observed_elapsed_nanos = ns + 3_600_000_000_000L, observed_utc_ms = utc + 3600000 } } } } };
            Receipt receipt = await api.ReplayAsync<ActivityFinish, Receipt>("/v1/activity/finish", codec!.Encode(finish), credentials!, lifetime.Token);
            if (receipt.status != "accepted" || receipt.expedition_delta != 5250 || receipt.sparks_delta != 52) throw new InvalidDataException("Canonical synthetic receipt not accepted.");
            await E02.Refresh(credentials!, lifetime.Token); profile = local.CachedProfile;
        }
    }
}
#endif
