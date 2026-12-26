#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;

namespace Dvoroviki.R1.InternalChannel02
{
    // Comparison data ONLY. Constructor validates shape/bounds, not who authorized the grants.
    // Supply only from an already accepted trusted post-build bootstrap, NEVER UI/descriptor/JSON.
    public sealed class ExpectedChannelBindings
    {
        public string CandidateSha256 { get; }
        public string CandidateGrantSha256 { get; }
        public string TransportLeaseSha256 { get; }
        public string BackendGrantSha256 { get; }
        public DateTimeOffset NotBeforeUtc { get; }
        public DateTimeOffset CandidateExpiresUtc { get; }
        public DateTimeOffset TransportExpiresUtc { get; }
        public DateTimeOffset BackendExpiresUtc { get; }
        public ExpectedChannelBindings(string candidate, string candidateGrant, string transportLease, string backendGrant,
            DateTimeOffset notBefore, DateTimeOffset candidateUntil, DateTimeOffset transportUntil, DateTimeOffset backendUntil)
        {
            if (!Hash(candidate) || !Hash(candidateGrant) || !Hash(transportLease) || !Hash(backendGrant) ||
                new[] { candidateUntil, transportUntil, backendUntil }.Any(end => end <= notBefore || end > InternalChannelContractV1.NotAfter))
                throw new ChannelFault("operator_binding_invalid");
            CandidateSha256 = candidate; CandidateGrantSha256 = candidateGrant; TransportLeaseSha256 = transportLease; BackendGrantSha256 = backendGrant;
            NotBeforeUtc = notBefore; CandidateExpiresUtc = candidateUntil; TransportExpiresUtc = transportUntil; BackendExpiresUtc = backendUntil;
        }
        internal static bool Hash(string value) => value != null && value.Length == 64 && value.All(c => "0123456789abcdef".IndexOf(c) >= 0) && value.Any(c => c != '0');
    }

    // Executable independent adapter, NOT an authority issuer/authenticator. The missing production
    // source remains the EXISTING upstream interface. No new grant framework, parser or trust root.
    public sealed class PinnedBindingOperatorAdapter : IInternalChannelOperatorAuthority, IDisposable
    {
        private readonly IInternalChannelOperatorAuthority source;
        private readonly ExpectedChannelBindings binding;
        private readonly string installedCandidate;
        private readonly Func<DateTimeOffset> clock;
        private readonly object sync = new object();
        private DateTimeOffset deadline;
        private DateTimeOffset? lastClock;
        private bool stopped;
        public PinnedBindingOperatorAdapter(IInternalChannelOperatorAuthority? acceptedLiveSource, ExpectedChannelBindings binding,
            string installedCandidateSha256, Func<DateTimeOffset>? clock = null)
        {
            // Source must already authenticate provenance/currentness/revocation. A local test Authority
            // or receipt-reader cannot be promoted to that status by wrapping it here.
            source = acceptedLiveSource ?? throw new ChannelFault("trusted_operator_source_missing");
            this.binding = binding ?? throw new ChannelFault("operator_binding_missing");
            if (!ExpectedChannelBindings.Hash(installedCandidateSha256) || installedCandidateSha256 != binding.CandidateSha256)
                throw new ChannelFault("candidate_identity_mismatch");
            installedCandidate = installedCandidateSha256; this.clock = clock ?? (() => DateTimeOffset.UtcNow);
            deadline = new[] { binding.CandidateExpiresUtc, binding.TransportExpiresUtc, binding.BackendExpiresUtc, InternalChannelContractV1.NotAfter }.Min();
        }
        public VerifiedOperatorSnapshot VerifyCurrent(string descriptorSha256, string backendManifestSha256)
        {
            lock (sync)
            {
                if (stopped) throw new ChannelFault("operator_stopped");
                try
                {
                    DateTimeOffset now = ReadClock();
                    if (descriptorSha256 != InternalChannelLease.DescriptorSha256 || backendManifestSha256 != InternalChannelContractV1.Manifest)
                        throw new ChannelFault("operator_context_mismatch");
                    if (now < binding.NotBeforeUtc || now >= deadline) throw new ChannelFault("operator_expired");
                    // Always re-read the accepted source; never cache a once-valid mutable proof.
                    VerifiedOperatorSnapshot? current = source.VerifyCurrent(descriptorSha256, backendManifestSha256);
                    if (current == null || current.Evidence == null) throw new ChannelFault("operator_evidence_missing");
                    // Private value copy first. Returned snapshot can be mutated by callers without
                    // altering our binding/deadline or feeding back into an upstream-owned object.
                    var proof = Copy(current);
                    if (proof.CandidateSha256 != installedCandidate || proof.CandidateSha256 != binding.CandidateSha256 ||
                        proof.CandidateGrantSha256 != binding.CandidateGrantSha256 || proof.TransportLeaseSha256 != binding.TransportLeaseSha256 || proof.BackendGrantSha256 != binding.BackendGrantSha256)
                        throw new ChannelFault("operator_binding_mismatch");
                    if (proof.CandidateExpiresUtc != binding.CandidateExpiresUtc || proof.TransportExpiresUtc != binding.TransportExpiresUtc || proof.BackendExpiresUtc != binding.BackendExpiresUtc)
                        throw new ChannelFault("operator_deadline_mismatch");
                    // Existing source performs real grant verification. These flags are checked, not
                    // generated from hashes, data presence, UI choice or the descriptor.
                    if (!proof.Evidence.AndroidCandidateGrantVerified || !proof.Evidence.TransportLeaseVerified || !proof.Evidence.BackendGrantVerified ||
                        proof.Evidence.ChannelId != InternalChannelContractV1.ChannelId || proof.Evidence.ServerManifestSha256 != InternalChannelContractV1.Manifest)
                        throw new ChannelFault("operator_evidence_denied");
                    if (proof.Evidence.ExpiresUtc > deadline || proof.Evidence.ExpiresUtc <= now)
                        throw new ChannelFault("operator_expired");
                    // Deadlines only shorten. Renewal/replacement needs an explicit NEW trusted
                    // bootstrap and new lease, not same-object widening after grant mutation.
                    deadline = proof.Evidence.ExpiresUtc;
                    if (ReadClock() >= deadline) throw new ChannelFault("operator_expired");
                    return proof;
                }
                catch { stopped = true; throw; } // Sticky fail closed, no writes/deletes to profile/outbox.
            }
        }
        private DateTimeOffset ReadClock()
        {
            DateTimeOffset value = clock();
            if (lastClock.HasValue && value < lastClock.Value) throw new ChannelFault("operator_clock_rollback");
            lastClock = value; return value;
        }
        private static VerifiedOperatorSnapshot Copy(VerifiedOperatorSnapshot value)
        {
            OperatorEvidence e = value.Evidence;
            return new VerifiedOperatorSnapshot {
                CandidateSha256 = value.CandidateSha256, CandidateGrantSha256 = value.CandidateGrantSha256,
                TransportLeaseSha256 = value.TransportLeaseSha256, BackendGrantSha256 = value.BackendGrantSha256,
                CandidateExpiresUtc = value.CandidateExpiresUtc, TransportExpiresUtc = value.TransportExpiresUtc, BackendExpiresUtc = value.BackendExpiresUtc,
                Evidence = new OperatorEvidence {
                    DedicatedAndroidBuild = e.DedicatedAndroidBuild, ExplicitInternalChoice = e.ExplicitInternalChoice,
                    AndroidCandidateGrantVerified = e.AndroidCandidateGrantVerified, TransportLeaseVerified = e.TransportLeaseVerified,
                    BackendGrantVerified = e.BackendGrantVerified, ChannelId = e.ChannelId, ServerManifestSha256 = e.ServerManifestSha256,
                    ExpiresUtc = e.ExpiresUtc
                }
            };
        }
        public void Dispose() { lock (sync) stopped = true; } // No source/queue/profile/file mutation.
    }

    public static class OperatorBootstrapPreparation
    {
        // Return a checked adapter for the EXISTING InstallTrustedOperatorAuthority hook; does not
        // itself install, invent, discover, deserialize, sign or authorize an operator source.
        public static PinnedBindingOperatorAdapter PrepareForTrustedInstall(IInternalChannelOperatorAuthority? acceptedLiveSource,
            ExpectedChannelBindings binding, string ownInstalledCandidateSha256, Func<DateTimeOffset>? clock = null)
        {
            var adapter = new PinnedBindingOperatorAdapter(acceptedLiveSource, binding, ownInstalledCandidateSha256, clock);
            try { adapter.VerifyCurrent(InternalChannelLease.DescriptorSha256, InternalChannelContractV1.Manifest); return adapter; }
            catch { adapter.Dispose(); throw; } // Caller must not invoke C08 installer on this path.
        }
    }
}
