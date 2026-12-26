#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.InternalChannel02;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dvoroviki.R1.Online01
{
    // Comparison data only. Parsing this type does NOT create or install an authority.
    public sealed class NativeOperatorSnapshot
    {
        public string Epoch { get; }
        public string SessionId { get; }
        public string Candidate { get; }
        public string CandidateGrant { get; }
        public string TransportGrant { get; }
        public string BackendGrant { get; }
        public DateTimeOffset NotBefore { get; }
        public DateTimeOffset CandidateUntil { get; }
        public DateTimeOffset TransportUntil { get; }
        public DateTimeOffset BackendUntil { get; }
        private NativeOperatorSnapshot(JObject value)
        {
            string Text(string name) => value[name]?.Type == JTokenType.String ? (string)value[name]! : throw new ChannelFault("operator_native_shape");
            DateTimeOffset Time(string name)
            {
                if(value[name]?.Type != JTokenType.Integer)throw new ChannelFault("operator_native_shape");
                return DateTimeOffset.FromUnixTimeMilliseconds((long)value[name]!);
            }
            Epoch=Text("epoch");SessionId=Text("session_id");Candidate=Text("candidate_sha256");
            CandidateGrant=Text("candidate_grant_sha256");TransportGrant=Text("transport_lease_sha256");BackendGrant=Text("backend_grant_sha256");
            NotBefore=Time("not_before_unix_ms");CandidateUntil=Time("candidate_expires_unix_ms");
            TransportUntil=Time("transport_expires_unix_ms");BackendUntil=Time("backend_expires_unix_ms");
            if(Text("protocol")!="dv-online01-shell/1" ||
                Text("descriptor_sha256")!=InternalChannelLease.DescriptorSha256 ||
                Text("backend_manifest_sha256")!=InternalChannelContractV1.Manifest ||
                Text("origin")!=InternalChannelContractV1.Origin ||
                !System.Text.RegularExpressions.Regex.IsMatch(Epoch,@"\A[A-Za-z0-9_-]{32}\z") ||
                !System.Text.RegularExpressions.Regex.IsMatch(SessionId,@"\A[a-f0-9]{32}\z") || SessionId.All(c=>c=='0') ||
                new[]{Candidate,CandidateGrant,TransportGrant,BackendGrant}.Any(x=>x.Length!=64 || x.All(c=>c=='0') || x.Any(c=>"0123456789abcdef".IndexOf(c)<0)) ||
                new[]{CandidateUntil,TransportUntil,BackendUntil}.Any(end=>end<=NotBefore || end>InternalChannelContractV1.NotAfter))
                throw new ChannelFault("operator_native_binding");
        }
        public static NativeOperatorSnapshot ParseComparisonData(string json)
        {
            if(json==null || json.Length==0 || json.Length>8192)throw new ChannelFault("operator_native_shape");
            using(var reader=new JsonTextReader(new StringReader(json)) { DateParseHandling=DateParseHandling.None,MaxDepth=4 })
            {
                var value=JObject.Load(reader,new JsonLoadSettings { DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error });
                string[] keys={"protocol","epoch","session_id","candidate_sha256","descriptor_sha256","backend_manifest_sha256","origin",
                    "candidate_grant_sha256","transport_lease_sha256","backend_grant_sha256","not_before_unix_ms",
                    "candidate_expires_unix_ms","transport_expires_unix_ms","backend_expires_unix_ms"};
                if(reader.Read() || !value.Properties().Select(p=>p.Name).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(keys.OrderBy(x=>x,StringComparer.Ordinal)))
                    throw new ChannelFault("operator_native_shape");
                return new NativeOperatorSnapshot(value);
            }
        }
    }

    // Concrete live source: no externally injectable delegate or JSON-to-authority constructor.
    // The native provider privately authenticates each install/pulse/revoke by OS shell Binder UID.
    public sealed class AndroidShellOperatorAuthority : IInternalChannelOperatorAuthority
    {
        private readonly string epoch, session;
        private AndroidShellOperatorAuthority(NativeOperatorSnapshot first)
        { epoch=first.Epoch;session=first.SessionId; }
        public static bool CompiledForDedicatedAndroid
        {
            get
            {
#if UNITY_ANDROID && DV_ANDROID_INTERNAL_TEST_CHANNEL && DV_ONLINE01_SHELL_BOOTSTRAP && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }
        private static NativeOperatorSnapshot ReadNative()
        {
#if UNITY_ANDROID && DV_ANDROID_INTERNAL_TEST_CHANNEL && DV_ONLINE01_SHELL_BOOTSTRAP && !UNITY_EDITOR
            string? json=null;
            // HTTP postchecks can arrive on managed workers. Keep lookup/call/disposal
            // in Unity's attachment scope; never marshal to main under lease locks.
            AndroidJNI.InvokeAttached(() =>
            {
                using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
                using(var provider=new AndroidJavaClass("com.dvoroviki.r1.online.OnlineOperatorProvider"))
                {
                    if(activity==null)throw new ChannelFault("operator_native_context_missing");
                    json=provider.CallStatic<string>("readSnapshot",activity,
                        InternalChannelLease.DescriptorSha256,InternalChannelContractV1.Manifest);
                }
            });
            return NativeOperatorSnapshot.ParseComparisonData(json ?? throw new ChannelFault("operator_native_snapshot_missing"));
#else
            throw new ChannelFault("operator_bootstrap_disabled");
#endif
        }
        // These local UI controls change only entry reachability; they never install a lease.
        public static bool ReadLocalEntryEnabled() => LocalEntry(null);
        public static bool SetLocalEntryEnabled(bool open) => LocalEntry(open);
        private static bool LocalEntry(bool? open)
        {
#if UNITY_ANDROID && DV_ANDROID_INTERNAL_TEST_CHANNEL && DV_ONLINE01_SHELL_BOOTSTRAP && !UNITY_EDITOR
            bool result=false;
            AndroidJNI.InvokeAttached(() =>
            {
                using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
                using(var provider=new AndroidJavaClass("com.dvoroviki.r1.online.OnlineOperatorProvider"))
                {
                    if(activity==null)throw new ChannelFault("operator_native_context_missing");
                    result=open.HasValue
                        ? provider.CallStatic<bool>("setLocalEntryEnabled",activity,open.Value)
                        : provider.CallStatic<bool>("localEntryEnabled",activity);
                }
            });
            if(open.HasValue && result!=open.Value)throw new ChannelFault("operator_component_readback_mismatch");
            return result;
#else
            throw new ChannelFault("operator_bootstrap_disabled");
#endif
        }
        public static PinnedBindingOperatorAdapter PrepareCurrent(out string generation)
        {
            NativeOperatorSnapshot first=ReadNative();
            generation=first.Epoch+":"+first.SessionId;
            var source=new AndroidShellOperatorAuthority(first);
            var binding=new ExpectedChannelBindings(first.Candidate,first.CandidateGrant,first.TransportGrant,first.BackendGrant,
                first.NotBefore,first.CandidateUntil,first.TransportUntil,first.BackendUntil);
            return OperatorBootstrapPreparation.PrepareForTrustedInstall(source,binding,first.Candidate);
        }
        public static string ReadCurrentGeneration()
        { NativeOperatorSnapshot value=ReadNative();return value.Epoch+":"+value.SessionId; }
        public VerifiedOperatorSnapshot VerifyCurrent(string descriptorSha256,string backendManifestSha256)
        {
            if(descriptorSha256!=InternalChannelLease.DescriptorSha256 || backendManifestSha256!=InternalChannelContractV1.Manifest)
                throw new ChannelFault("operator_context_mismatch");
            NativeOperatorSnapshot current=ReadNative(); // Native monotonic heartbeat/revocation checked on EVERY call.
            if(current.Epoch!=epoch || current.SessionId!=session)throw new ChannelFault("operator_generation_changed");
            DateTimeOffset now=DateTimeOffset.UtcNow;
            DateTimeOffset end=new[]{current.CandidateUntil,current.TransportUntil,current.BackendUntil,InternalChannelContractV1.NotAfter}.Min();
            if(now<current.NotBefore || now>=end)throw new ChannelFault("operator_expired");
            return new VerifiedOperatorSnapshot {
                CandidateSha256=current.Candidate,CandidateGrantSha256=current.CandidateGrant,
                TransportLeaseSha256=current.TransportGrant,BackendGrantSha256=current.BackendGrant,
                CandidateExpiresUtc=current.CandidateUntil,TransportExpiresUtc=current.TransportUntil,BackendExpiresUtc=current.BackendUntil,
                Evidence=new OperatorEvidence {
                    DedicatedAndroidBuild=CompiledForDedicatedAndroid,ExplicitInternalChoice=false,
                    // Derived ONLY after the real native authenticated-current-state call above.
                    // No incoming JSON/UI/hash/session boolean supplies these flags.
                    AndroidCandidateGrantVerified=true,TransportLeaseVerified=true,BackendGrantVerified=true,
                    ChannelId=InternalChannelContractV1.ChannelId,ServerManifestSha256=InternalChannelContractV1.Manifest,ExpiresUtc=end
                }
            };
        }
    }
}
