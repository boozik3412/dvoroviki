#nullable enable
using System;
using System.IO;
using System.Threading;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
namespace Dvoroviki.R1.Tests
{
    // Prepared only. No operator grants, native HTTP or device transport are created by these fixtures.
    public sealed class InternalChannelConsumerTests
    {
        private static readonly DateTimeOffset Now=DateTimeOffset.Parse("2026-10-30T00:00:00Z");
        private sealed class Authority : IInternalChannelOperatorAuthority
        {
            public bool Revoked;public string Candidate=new string('a',64);public DateTimeOffset Until=Now.AddMinutes(5);
            public VerifiedOperatorSnapshot VerifyCurrent(string descriptor,string backend)
            {
                if(Revoked)throw new ChannelFault("channel_expired");
                return new VerifiedOperatorSnapshot { CandidateSha256=Candidate,CandidateGrantSha256=new string('b',64),TransportLeaseSha256=new string('c',64),BackendGrantSha256=new string('d',64),
                    CandidateExpiresUtc=Until,TransportExpiresUtc=Until,BackendExpiresUtc=Until,
                    Evidence=new OperatorEvidence { AndroidCandidateGrantVerified=true,TransportLeaseVerified=true,BackendGrantVerified=true,ChannelId=InternalChannelContractV1.ChannelId,ServerManifestSha256=InternalChannelContractV1.Manifest,ExpiresUtc=Until } };
            }
        }
        private static byte[] Descriptor()=>Resources.Load<TextAsset>("InternalChannel01/channel-v1").bytes;
        private static InternalChannelLease Lease(Authority authority)=>new InternalChannelLease(Descriptor(),new string('a',64),authority,true,true,()=>Now);
        private static Capabilities Caps()=>new Capabilities { contract_version=InternalChannelContractV1.Envelope,fixture_only=true,real_users_enabled=false,modes=new[]{"chalk","automatics","varezhka"},policy_gates=new[]{"real_users_age_consent_channel","production_content_approval","store_provider","pilot_acceptance"} };
        private static R1Credentials Session(string age)=>R1Credentials.FromSession(new Session { access_token="synthetic-fixture-token",token_type="Bearer",profile_key="11111111-1111-4111-8111-111111111111",purpose="profile_login",fixture_only=true,age_policy_state=age,expires_utc=Now.AddMinutes(1).ToString("o") },new Uri(InternalChannelContractV1.Origin));
        private static JObject Replay()=>new JObject { ["schema"]=1,["profile_key"]="11111111-1111-4111-8111-111111111111",["origin"]=InternalChannelContractV1.Origin,["channel_id"]=InternalChannelContractV1.ChannelId,["descriptor_sha256"]=InternalChannelLease.DescriptorSha256,["backend_manifest_sha256"]=InternalChannelContractV1.Manifest,["command_id"]="22222222-2222-4222-8222-222222222222",["event_id"]="33333333-3333-4333-8333-333333333333",["body_sha256"]=new string('a',64),["path"]="/v1/completions" };
        [Test] public void WrongCandidateRejectedBeforeNetwork()=>Assert.Throws<ChannelFault>(()=>Lease(new Authority { Candidate=new string('f',64) }));
        [Test] public void ExplicitChoiceRequired()=>Assert.Throws<ChannelFault>(()=>new InternalChannelLease(Descriptor(),new string('a',64),new Authority(),true,false,()=>Now));
        [Test] public void ProductionBuildRejected()=>Assert.Throws<ChannelFault>(()=>new InternalChannelLease(Descriptor(),new string('a',64),new Authority(),false,true,()=>Now));
        [Test] public void RevocationCancelsLinkedOperationWithoutClearingData()
        {
            var authority=new Authority();using var lease=Lease(authority);using var operation=lease.Operation(CancellationToken.None,null);authority.Revoked=true;
            Assert.Throws<ChannelFault>(()=>lease.CheckOperator());Assert.That(operation.IsCancellationRequested,Is.True);
        }
        [Test] public void UnknownAgeAcceptedButReviewedAgeNotInvented()
        {
            using var lease=Lease(new Authority());lease.AcceptCapabilities(Caps());using var unknown=Session("unknown");lease.ValidateSession(unknown);
            using var reviewed=Session("reviewed");Assert.Throws<ChannelFault>(()=>lease.ValidateSession(reviewed));
        }
        [Test] public void ForeignOriginRejectedEverySend()
        {
            using var lease=Lease(new Authority());Assert.Throws<ChannelFault>(()=>lease.CheckSend(new Uri("http://127.0.0.1:18080"),"/health/live",null));
        }
        [Test] public void ImmutableSavedReplayCannotBeRebound()
        {
            JObject saved=Replay();InternalChannelLease.CompareReplay(saved,(JObject)saved.DeepClone());
            foreach(string field in new[]{"profile_key","channel_id","origin","command_id","event_id","body_sha256","path"})
            {var changed=(JObject)saved.DeepClone();changed[field]="foreign";Assert.Throws<ChannelFault>(()=>InternalChannelLease.CompareReplay(saved,changed));}
        }
        [Test] public void UnverifiedSchoolOrganizerDenied()=>Assert.Throws<ChannelFault>(()=>InternalChannelContractV1.ValidateInviteRole("school",true,false));
    }
}
