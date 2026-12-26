#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    // Trust boundary: implemented ONLY by a separately reviewed operator/bootstrap composition.
    // No UI/descriptor implementation exists; missing verifier means inactive, never self-granted.
    public interface IInternalChannelOperatorAuthority
    {
        VerifiedOperatorSnapshot VerifyCurrent(string descriptorSha256, string backendManifestSha256);
    }
    public sealed class VerifiedOperatorSnapshot
    {
        public OperatorEvidence Evidence = new OperatorEvidence();
        public string CandidateSha256 = "", CandidateGrantSha256 = "", TransportLeaseSha256 = "", BackendGrantSha256 = "";
        public DateTimeOffset CandidateExpiresUtc, TransportExpiresUtc, BackendExpiresUtc;
    }
    public sealed class InternalChannelLease : IDisposable
    {
        public const string DescriptorSha256 = "cd8542771e59a737c148813218cdca283d9fa540e76f15e1d67f0956dce26e40";
        private const string BindingRecord = "internal-channel-binding-v1", ReplayRecord = "internal-channel-replay-v1";
        private readonly IInternalChannelOperatorAuthority authority;
        private readonly Func<DateTimeOffset> clock;
        private readonly string installedCandidateSha;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly object sync = new object();
        private DateTimeOffset deadline = InternalChannelContractV1.NotAfter;
        private R1LocalProfile? local;
        private R1Credentials? session;
        private bool capabilitiesAccepted;
        public InternalChannelLease(byte[] descriptor, string installedCandidateSha, IInternalChannelOperatorAuthority authority, bool dedicatedAndroidBuild, bool explicitChoice, Func<DateTimeOffset>? clock = null)
        {
            InternalChannelContractV1.ParsePinnedDescriptor(descriptor, DescriptorSha256);
            if(WireContractPin.Sha256!=InternalChannelContractV1.ContractHash)throw new ChannelFault("contract_mismatch");
            if (!dedicatedAndroidBuild || !explicitChoice || !Hash(installedCandidateSha)) throw new ChannelFault("channel_inactive");
            this.installedCandidateSha = installedCandidateSha;this.authority = authority ?? throw new ChannelFault("channel_inactive");this.clock = clock ?? (() => DateTimeOffset.UtcNow);
            CheckOperator();
        }
        public bool Expired => lifetime.IsCancellationRequested || clock() >= deadline || session != null && clock() >= session.Expires;
        private static bool Hash(string value) => value != null && value.Length == 64 && value.All(c => "0123456789abcdef".IndexOf(c) >= 0) && value.Any(c => c != '0');
        public void CheckOperator()
        {
            lock (sync)
            {
                try
                {
                    if (lifetime.IsCancellationRequested) throw new ChannelFault("channel_expired");
                    VerifiedOperatorSnapshot proof = authority.VerifyCurrent(DescriptorSha256, InternalChannelContractV1.Manifest);
                    if (!Hash(proof.CandidateGrantSha256) || !Hash(proof.TransportLeaseSha256) || !Hash(proof.BackendGrantSha256) || proof.CandidateSha256 != installedCandidateSha)
                        throw new ChannelFault("operator_binding_mismatch");
                    var effective=new OperatorEvidence { DedicatedAndroidBuild=true,ExplicitInternalChoice=true,AndroidCandidateGrantVerified=proof.Evidence.AndroidCandidateGrantVerified,
                        TransportLeaseVerified=proof.Evidence.TransportLeaseVerified,BackendGrantVerified=proof.Evidence.BackendGrantVerified,ChannelId=proof.Evidence.ChannelId,
                        ServerManifestSha256=proof.Evidence.ServerManifestSha256,ExpiresUtc=new[]{proof.Evidence.ExpiresUtc,proof.CandidateExpiresUtc,proof.TransportExpiresUtc,proof.BackendExpiresUtc}.Min() };
                    InternalChannelContractV1.ValidateOperator(effective, clock());
                    if (effective.ExpiresUtc < deadline) deadline = effective.ExpiresUtc;
                    if (clock() >= deadline) throw new ChannelFault("channel_expired");
                    lifetime.CancelAfter(deadline - clock());
                }
                catch { lifetime.Cancel(); throw; } // Revocation/expiry cancels own operations, never deletes a queue.
            }
        }
        public void AcceptCapabilities(Capabilities value)
        { CheckOperator();InternalChannelContractV1.ValidateCapabilities(JObject.FromObject(value));capabilitiesAccepted = true; }
        public void ValidateSession(R1Credentials value)
        {
            CheckOperator();
            if (!capabilitiesAccepted) throw new ChannelFault("capabilities_missing");
            InternalChannelContractV1.ValidateIdentity(Project(value), value.ProfileKey, null, clock());
        }
        private static SessionProjection Project(R1Credentials value) => new SessionProjection { ProfileKey=value.ProfileKey,Purpose=value.Purpose,AgePolicyState=value.AgePolicyState,FixtureOnly=value.FixtureOnly,ExpiresUtc=value.Expires };
        public void BindBeforePersistence(R1LocalProfile target, R1Credentials value, ProfileState profile)
        {
            lock(sync)
            {
                ValidateSession(value);
                JObject? old = target.ReadFeatureRecord(BindingRecord);
                ProfileBinding? prior = old == null ? null : ReadBinding(old);
                InternalChannelContractV1.ValidateIdentity(Project(value),profile.profile_key,prior,clock());
                JObject? existing = target.ReadFeatureRecord("binding");
                if (existing != null)
                {
                    InternalChannelContractV1.ValidateOrigin(existing.Value<string>("endpoint") ?? "");
                    if (existing.Value<string>("profile_key") != value.ProfileKey) throw new ChannelFault("profile_mismatch");
                }
                ProfileState? cached=target.CachedProfile;
                if(cached!=null && (cached.profile_key!=value.ProfileKey || cached.revision>profile.revision))throw new ChannelFault("profile_mismatch");
                if (old == null) target.WriteFeatureRecord(BindingRecord, NewBinding(value.ProfileKey));
                local = target;session = value;target.SetInternalChannel(this);
            }
        }
        private static JObject NewBinding(string profile) => new JObject { ["schema"]=1,["profile_key"]=profile,["origin"]=InternalChannelContractV1.Origin,["channel_id"]=InternalChannelContractV1.ChannelId,["descriptor_sha256"]=DescriptorSha256,["backend_manifest_sha256"]=InternalChannelContractV1.Manifest };
        private static ProfileBinding ReadBinding(JObject value)
        {
            if (value.Value<int>("schema") != 1 || value.Value<string>("descriptor_sha256") != DescriptorSha256 || value.Value<string>("backend_manifest_sha256") != InternalChannelContractV1.Manifest)
                throw new ChannelFault("channel_binding_mismatch");
            return new ProfileBinding {ProfileKey=value.Value<string>("profile_key")??"",Origin=value.Value<string>("origin")??"",ChannelId=value.Value<string>("channel_id")??""};
        }
        public void CheckBoundProfile(string profile)
        {
            CheckOperator();if(session==null || local==null || session.ProfileKey!=profile)throw new ChannelFault("profile_mismatch");
            InternalChannelContractV1.ValidateIdentity(Project(session),profile,ReadBinding(local.ReadFeatureRecord(BindingRecord) ?? throw new ChannelFault("channel_binding_missing")),clock());
        }
        public CancellationTokenSource Operation(CancellationToken cancel, R1Credentials? credentials)
        {
            CheckOperator();if(credentials!=null)ValidateSession(credentials);
            var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token);
            DateTimeOffset until=credentials!=null && credentials.Expires<deadline?credentials.Expires:deadline;
            if(until<=clock()){linked.Cancel();return linked;}linked.CancelAfter(until-clock());return linked;
        }
        public void CheckSend(Uri origin, string path, R1Credentials? credentials)
        {
            CheckOperator();InternalChannelContractV1.ValidateOrigin(origin.AbsoluteUri);
            if(credentials!=null)
            {
                ValidateSession(credentials);
                if(path!="/v1/profile")CheckBoundProfile(credentials.ProfileKey);
            }
            else if(path!="/health/live" && path!="/v1/capabilities" && path!="/v1/auth/challenges" && path!="/v1/auth/sessions")throw new ChannelFault("session_denied");
        }
        public void Stage(string path, byte[] bytes, R1Credentials credentials, bool allowNew)
        {
            lock(sync)
            {
                CheckSend(new Uri(InternalChannelContractV1.Origin),path,credentials);CheckBoundProfile(credentials.ProfileKey);
                JObject body=StrictContentJson.Object(Encoding.UTF8.GetString(bytes));string? command=body.Value<string>("command_id");
                if(command==null)return; // Connect-ticket/empty non-command requests have no invented event ID.
                if(!Guid.TryParseExact(command,"D",out Guid id)||id==Guid.Empty)throw new ChannelFault("replay_payload_mismatch");
                JObject current=NewBinding(credentials.ProfileKey);current["command_id"]=command;current["event_id"]=body.Value<string>("event_id");current["body_sha256"]=InternalChannelContractV1.Sha256(bytes);current["path"]=path;
                JObject records=local!.ReadFeatureRecord(ReplayRecord)??new JObject();JObject? saved=records[command] as JObject;
                if(saved==null)
                {
                    if(!allowNew)throw new ChannelFault("replay_binding_missing");
                    if(records.Count>=4096)throw new ChannelFault("replay_storage_full");
                    records[command]=current;
                    if(Encoding.UTF8.GetByteCount(records.ToString(Formatting.None))>1024*1024)throw new ChannelFault("replay_storage_full");
                    local.WriteFeatureRecord(ReplayRecord,records);return;
                }
                CompareReplay(saved,current);
            }
        }
        public static void CompareReplay(JObject saved,JObject current)
        {
            ProfileBinding old=ReadBinding(saved),now=ReadBinding(current);
            InternalChannelContractV1.ValidateOrigin(old.Origin);InternalChannelContractV1.ValidateOrigin(now.Origin);
            if(old.ChannelId!=InternalChannelContractV1.ChannelId || now.ChannelId!=old.ChannelId || old.ProfileKey!=now.ProfileKey ||
                !Guid.TryParseExact(old.ProfileKey,"D",out Guid profileId)||profileId==Guid.Empty ||
                !Guid.TryParseExact(saved.Value<string>("command_id"),"D",out Guid commandId)||commandId==Guid.Empty || !Hash(saved.Value<string>("body_sha256")??"") || !Hash(current.Value<string>("body_sha256")??""))
                throw new ChannelFault("replay_profile_mismatch");
            string oldEvent=saved.Value<string>("event_id")??"",newEvent=current.Value<string>("event_id")??"";
            if(oldEvent.Length>0 || newEvent.Length>0)InternalChannelContractV1.ValidateReplay(old,now,saved.Value<string>("command_id")??"",current.Value<string>("command_id")??"",oldEvent,newEvent,saved.Value<string>("body_sha256")??"",current.Value<string>("body_sha256")??"");
            // Full immutable record comparison also covers event-less match/E02 commands without fabricating an event ID.
            if(!JToken.DeepEquals(saved,current))throw new ChannelFault("replay_payload_mismatch");
        }
        public void BeforeFeatureWrite(string name,JObject value)
        {
            CheckOperator();if(name==ReplayRecord || name==BindingRecord)return;
            if(session==null)throw new ChannelFault("session_denied");CheckBoundProfile(session.ProfileKey);
            if(value["profile_key"]!=null && value.Value<string>("profile_key")!=session.ProfileKey)throw new ChannelFault("profile_mismatch");
            if(value.Value<string>("state")=="pending" && value.Value<string>("request") is string encoded)
            {
                string path=name.StartsWith("match-join-c05-command-",StringComparison.Ordinal)?"/v1/matches":name.StartsWith("match-command-c03-",StringComparison.Ordinal)?"/v1/ws":value.Value<string>("route")??throw new ChannelFault("replay_binding_missing");
                // Only first creation may establish channel provenance. Existing records cannot be silently adopted.
                bool first=local!.ReadFeatureRecord(name)==null;Stage(path,Convert.FromBase64String(encoded),session,first);
            }
        }
        public void Dispose() { lifetime.Cancel(); } // Keep the token source valid for linked operations; no queue/session file deletion.
    }
}
