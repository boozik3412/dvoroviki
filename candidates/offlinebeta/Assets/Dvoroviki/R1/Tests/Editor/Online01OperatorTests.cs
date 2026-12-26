#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Online01;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests.Online01
{
    // Prepared changed-behavior tests. Not executed in the source-only window.
    // Comparison data never becomes an authority and does not emulate a shell Binder caller.
    public sealed class Online01OperatorTests
    {
        private static JObject Data() => new JObject {
            ["protocol"]="dv-online01-shell/1",["epoch"]=new string('A',32),["session_id"]=new string('a',32),
            ["candidate_sha256"]=new string('b',64),["descriptor_sha256"]=InternalChannelLease.DescriptorSha256,
            ["backend_manifest_sha256"]=InternalChannelContractV1.Manifest,["origin"]=InternalChannelContractV1.Origin,
            ["candidate_grant_sha256"]=new string('c',64),["transport_lease_sha256"]=new string('d',64),
            ["backend_grant_sha256"]=new string('e',64),
            ["not_before_unix_ms"]=DateTimeOffset.Parse("2026-11-07T01:00:00Z").ToUnixTimeMilliseconds(),
            ["candidate_expires_unix_ms"]=DateTimeOffset.Parse("2026-11-07T03:00:00Z").ToUnixTimeMilliseconds(),
            ["transport_expires_unix_ms"]=DateTimeOffset.Parse("2026-11-07T02:00:00Z").ToUnixTimeMilliseconds(),
            ["backend_expires_unix_ms"]=DateTimeOffset.Parse("2026-11-07T04:00:00Z").ToUnixTimeMilliseconds()
        };
        private static NativeOperatorSnapshot Parse(JObject value) => NativeOperatorSnapshot.ParseComparisonData(value.ToString(Formatting.None));
        [Test] public void ValidComparisonDataCannotImplementAuthority()
        {
            var value=Parse(Data());
            Assert.That(value.Candidate,Is.EqualTo(new string('b',64)));
            Assert.That(typeof(IInternalChannelOperatorAuthority).IsAssignableFrom(value.GetType()),Is.False);
        }
        [Test] public void NoNativeAuthorityFallbackInEditor()
        {
            Assert.That(AndroidShellOperatorAuthority.CompiledForDedicatedAndroid,Is.False);
            Assert.Throws<ChannelFault>(()=>AndroidShellOperatorAuthority.PrepareCurrent(out _));
        }
        [Test] public void ClaimedVerifiedFlagIsRejected()
        { var d=Data();d["verified"]=true;Assert.Throws<ChannelFault>(()=>Parse(d)); }
        [Test] public void LocalEntryControlsHaveNoEditorFallback()
        {
            Assert.Throws<ChannelFault>(()=>AndroidShellOperatorAuthority.ReadLocalEntryEnabled());
            Assert.Throws<ChannelFault>(()=>AndroidShellOperatorAuthority.SetLocalEntryEnabled(true));
            Assert.Throws<ChannelFault>(()=>AndroidShellOperatorAuthority.SetLocalEntryEnabled(false));
        }
        [Test] public void DuplicatedJsonKeyIsRejected()
        {
            string text=Data().ToString(Formatting.None);
            text=text.Insert(1,"\"epoch\":\""+new string('B',32)+"\",");
            Assert.Throws<JsonReaderException>(()=>NativeOperatorSnapshot.ParseComparisonData(text));
        }
        [Test] public void MissingFieldsAreRejected()
        { var d=Data();d.Remove("transport_lease_sha256");Assert.Throws<ChannelFault>(()=>Parse(d)); }
        [Test] public void WrongDescriptorBackendOriginAreRejected()
        {
            foreach(string key in new[]{"descriptor_sha256","backend_manifest_sha256","origin"})
            { var d=Data();d[key]="untrusted";Assert.Throws<ChannelFault>(()=>Parse(d)); }
        }
        [Test] public void ZeroSessionIsRejected()
        { var d=Data();d["session_id"]=new string('0',32);Assert.Throws<ChannelFault>(()=>Parse(d)); }
        [Test] public void WrongHashShapeIsRejected()
        { var d=Data();d["candidate_grant_sha256"]=new string('0',64);Assert.Throws<ChannelFault>(()=>Parse(d)); }
        [Test] public void FloatingAndTextDeadlinesAreRejected()
        {
            foreach(JToken invalid in new JToken[]{new JValue(1794016800000.0),new JValue("1794016800000")})
            { var d=Data();d["candidate_expires_unix_ms"]=invalid;Assert.Throws<ChannelFault>(()=>Parse(d)); }
        }
        [Test] public void DeadlineBeyondAcceptedChannelIsRejected()
        { var d=Data();d["backend_expires_unix_ms"]=InternalChannelContractV1.NotAfter.AddSeconds(1).ToUnixTimeMilliseconds();Assert.Throws<ChannelFault>(()=>Parse(d)); }
        [Test] public void TrailingJsonIsRejected()
        { Assert.Throws<JsonReaderException>(()=>NativeOperatorSnapshot.ParseComparisonData(Data().ToString(Formatting.None)+" {}")); }
    }
}
