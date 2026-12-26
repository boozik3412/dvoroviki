#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.InternalChannel02;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests.PreparedChannel02
{
    // Prepared NOT_RUN. Private unit mock is NEVER a production operator source/bootstrap.
    public sealed class PinnedBindingOperatorAdapterTests
    {
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-01T12:00:00Z");
        private static string H(char c) => new string(c, 64);
        private static ExpectedChannelBindings Binding() => new ExpectedChannelBindings(H('a'), H('b'), H('c'), H('d'), Now.AddHours(-1), Now.AddHours(1), Now.AddMinutes(30), Now.AddHours(2));
        private sealed class UnitSource : IInternalChannelOperatorAuthority
        {
            public bool Revoked; public int Reads;
            public readonly VerifiedOperatorSnapshot Data = new VerifiedOperatorSnapshot {
                CandidateSha256 = H('a'), CandidateGrantSha256 = H('b'), TransportLeaseSha256 = H('c'), BackendGrantSha256 = H('d'),
                CandidateExpiresUtc = Now.AddHours(1), TransportExpiresUtc = Now.AddMinutes(30), BackendExpiresUtc = Now.AddHours(2),
                Evidence = new OperatorEvidence { AndroidCandidateGrantVerified = true, TransportLeaseVerified = true, BackendGrantVerified = true,
                    ChannelId = InternalChannelContractV1.ChannelId, ServerManifestSha256 = InternalChannelContractV1.Manifest, ExpiresUtc = Now.AddMinutes(30) }
            };
            public VerifiedOperatorSnapshot VerifyCurrent(string descriptor, string backend)
            { Reads++; if (Revoked) throw new ChannelFault("unit_source_revoked"); return Data; }
        }
        private static VerifiedOperatorSnapshot Read(PinnedBindingOperatorAdapter adapter) => adapter.VerifyCurrent(InternalChannelLease.DescriptorSha256, InternalChannelContractV1.Manifest);
        [Test] public void HashesAndBindingCannotCreateMissingAuthority() => Assert.Throws<ChannelFault>(() => OperatorBootstrapPreparation.PrepareForTrustedInstall(null, Binding(), H('a'), () => Now));
        [Test] public void InstalledCandidateMustMatchPostBuildBinding() => Assert.Throws<ChannelFault>(() => new PinnedBindingOperatorAdapter(new UnitSource(), Binding(), H('f'), () => Now));
        [Test] public void SourceIsReadForEachVerification()
        { var source = new UnitSource(); using var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => Now); Read(adapter); Read(adapter); Assert.That(source.Reads, Is.EqualTo(2)); }
        [Test] public void ChangedCandidateTransportAndBackendReceiptsAreRejected()
        {
            foreach (string field in new[] { "candidate", "transport", "backend" })
            {
                var source = new UnitSource(); using var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => Now);
                if (field == "candidate") source.Data.CandidateGrantSha256 = H('f');
                if (field == "transport") source.Data.TransportLeaseSha256 = H('f');
                if (field == "backend") source.Data.BackendGrantSha256 = H('f');
                Assert.Throws<ChannelFault>(() => Read(adapter));
            }
        }
        [Test] public void EffectiveEarliestExpiryIsExclusive()
        { var source = new UnitSource(); using var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => Now.AddMinutes(30)); Assert.Throws<ChannelFault>(() => Read(adapter)); }
        [Test] public void RevocationDoesNotSilentlyRecoverOnSameAdapter()
        { var source = new UnitSource(); using var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => Now); Read(adapter); source.Revoked = true; Assert.Throws<ChannelFault>(() => Read(adapter)); source.Revoked = false; Assert.Throws<ChannelFault>(() => Read(adapter)); }
        [Test] public void ReturnedMutableSnapshotDoesNotChangeTrustedSource()
        { var source = new UnitSource(); using var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => Now); var returned = Read(adapter); returned.CandidateSha256 = H('f'); returned.Evidence.BackendGrantVerified = false; Assert.That(Read(adapter).CandidateSha256, Is.EqualTo(H('a'))); Assert.That(source.Data.Evidence.BackendGrantVerified, Is.True); }
        [Test] public void ShortenedDeadlineCannotBeWidened()
        { var source = new UnitSource(); using var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => Now); source.Data.Evidence.ExpiresUtc = Now.AddMinutes(10); Read(adapter); source.Data.Evidence.ExpiresUtc = Now.AddMinutes(20); Assert.Throws<ChannelFault>(() => Read(adapter)); }
        [Test] public void ClockRollbackFailsClosed()
        { var source = new UnitSource(); DateTimeOffset clock = Now; using var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => clock); Read(adapter); clock = Now.AddSeconds(-1); Assert.Throws<ChannelFault>(() => Read(adapter)); }
        [Test] public void DisposedInstanceCannotReactivate()
        { var source = new UnitSource(); var adapter = new PinnedBindingOperatorAdapter(source, Binding(), H('a'), () => Now); adapter.Dispose(); Assert.Throws<ChannelFault>(() => Read(adapter)); }
    }
}
