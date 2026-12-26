#nullable enable
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1Android.Editor
{
    // Production, read-only verifier for an EXTERNAL coordinator grant. This class issues no grants.
    // Trust anchors (both path+SHA arguments) must come from the authorized bounded launcher.
    // Hashes identify bytes, not the issuer; source proposals and unit verifiers cannot supply authority.
    public sealed class Beta01ProductionAuthority : IBeta01UnityBuildAuthority
    {
        private const string UnityPath="X:/UnityEditors/6000.3.24f1/Editor/Unity.exe";
        private const string UnitySha="80cabdc2aa9a3dc8385410d14031f234f9437472157f82a1671ca73153e71ea0";
        private const string Resource="DV-C08-BETA01-ANDROID-DELIVERY01";
        private readonly string grantPath,grantSha;
        private string? requestedPath,requestedHash;
        private JObject? validatedContract;
        private Beta01ProductionAuthority(string path,string sha) {grantPath=path;grantSha=sha;}
        private static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
        private static string Text(JObject obj,string key)=>obj[key]?.Type==JTokenType.String?(string)obj[key]!:throw new InvalidDataException("Typed authority field missing: "+key);
        private static bool Yes(JObject obj,string key)=>obj[key]?.Type==JTokenType.Boolean&&(bool)obj[key]!;
        private static int Number(JObject obj,string key)=>obj[key]?.Type==JTokenType.Integer?(int)obj[key]!:throw new InvalidDataException("Typed integer missing: "+key);
        private static string Digest(JObject obj,string key)
        {string value=Text(obj,key);Need(value.Length==64&&value.All(c=>"0123456789abcdef".Contains(c))&&value.Any(c=>c!='0'),"Exact nonzero authority digest required.");return value;}
        private static DateTimeOffset Time(JObject obj,string key)
        {
            string value=Text(obj,key);Need(value.EndsWith("Z",StringComparison.Ordinal)||System.Text.RegularExpressions.Regex.IsMatch(value,@"[+-][0-9]{2}:[0-9]{2}$"),"Explicit timezone required.");
            return DateTimeOffset.Parse(value,CultureInfo.InvariantCulture,DateTimeStyles.None);
        }
        private static void Current(JObject obj,DateTimeOffset now)
        {Need(Time(obj,"not_before_utc")<=now&&now<Time(obj,"expires_utc"),"Authority expired/not yet valid.");}
        private static void Same(JObject obj,JObject grant,params string[] fields)
        {foreach(string field in fields)Need(JToken.DeepEquals(obj[field],grant[field])&&obj[field]!=null,"Authority binding differs: "+field);}
        private static JObject Linked(JObject grant,string field)
        {
            var reference=grant[field] as JObject??throw new InvalidDataException("Authority reference missing.");
            Need(reference.Properties().Count()==2&&reference["path"]!=null&&reference["sha256"]!=null,"Reference shape differs.");
            return Beta01BuildGuard.ReadAuthorityRecord(Text(reference,"path"),Digest(reference,"sha256"));
        }
        public static Beta01ProductionAuthority Load(string path,string sha)
        {
            var result=new Beta01ProductionAuthority(path,sha);result.ReadAndVerify(DateTimeOffset.UtcNow);
            using(var self=Process.GetCurrentProcess())
            {
                string executable=self.MainModule?.FileName??throw new InvalidDataException("Current executable unavailable.");
                Need(string.Equals(Beta01BuildGuard.CanonicalPath(executable),Beta01BuildGuard.CanonicalPath(UnityPath),StringComparison.OrdinalIgnoreCase),"Only exact pinned Unity can use build authority.");
                Need(Beta01BuildGuard.HashPublicFile(executable)==UnitySha,"Executing Unity byte pin differs.");
            }
            return result;
        }
        private JObject ReadAndVerify(DateTimeOffset now)
        {
            JObject g=Beta01BuildGuard.ReadAuthorityRecord(grantPath,grantSha);Current(g,now);
            Need(Text(g,"kind")=="BETA01_UNITY_ANDROID_BUILD_GRANT_V1"&&Text(g,"state")=="ACTIVE"&&Yes(g,"unity_authorized"),"Real current Unity grant required; source/compiler grants denied.");
            Need(Text(g,"resource")==Resource&&Text(g,"turn").Length>0,"Wrong delivery resource/turn.");
            Need(Text(g,"entry_revision")==Beta01BuildGuard.Revision&&Text(g,"target")=="Android"&&Text(g,"package")=="com.dvoroviki.mvp.offlinebeta"&&Text(g,"version")=="0.4.29"&&Number(g,"version_code")==37&&Number(g,"previous_version_code")==36,"Build/version scope differs.");
            Need(g["operator_provider_enabled"]?.Type==JTokenType.Boolean&&!(bool)g["operator_provider_enabled"]!,"This build cannot enable the shell capability.");
            Need(Number(g,"max_build_roots")==2&&Number(g,"attempt")>=1&&Number(g,"attempt")<=2,"Bounded planned/corrective attempts required.");
            if(Number(g,"attempt")==2)Digest(g,"changed_cause_sha256");
            Need(Text(g,"automatic_adb_effects")=="OWNER_ACCEPTED_REACHABLE_TEST_TARGET_RISK"&&Text(g,"unity_path")==UnityPath&&Digest(g,"unity_sha256")==UnitySha,"Automatic effects/tool scope not accepted.");
            Need(Digest(g,"base_composition_sha256")==Beta01BuildGuard.BaseComposition,"Wrong game source.");Digest(g,"delta_sha256");Digest(g,"input_manifest_sha256");
            JObject owner=Linked(g,"owner_decision");Current(owner,now);
            Need(Text(owner,"kind")=="BETA01_ANDROID_BUILD_EFFECT_DECISION_V1"&&Text(owner,"state")=="APPROVED"&&Yes(owner,"approved")&&Text(owner,"reachable_adb_targets")=="ALL_TEST_NO_VALUABLE_DATA"&&Yes(owner,"automatic_adb_external_effects_accepted"),"Owner fact and explicit effect approval are both required.");
            Same(owner,g,"resource","turn","project_root","output","package","version_code","automatic_adb_effects","operator_provider_enabled");
            JObject lease=Linked(g,"launch_lease");Current(lease,now);
            Need(Text(lease,"kind")=="BETA01_ANDROID_BUILD_LAUNCH_LEASE_V1"&&Text(lease,"state")=="HELD"&&Yes(lease,"heavy_exclusive")&&Yes(lease,"source_exclusive"),"Current exclusive launch/source lease required.");
            Same(lease,g,"resource","turn","project_root","output","attempt");
            JObject reservation=Linked(g,"version_reservation");Current(reservation,now);
            Need(Text(reservation,"kind")=="BETA01_ANDROID_VERSION_RESERVATION_V1"&&Text(reservation,"state")=="RESERVED"&&Yes(reservation,"unpublished"),"Version is not reserved/unpublished.");
            Same(reservation,g,"resource","turn","package","version","version_code","output");
            Need(new[]{owner,lease,reservation}.All(r=>Time(r,"expires_utc")>=Time(g,"expires_utc")),"Grant outlives supporting owner/lease/reservation authority.");
            return g;
        }
        public void VerifyRequestedContract(string path,string hash)
        {
            JObject g=ReadAndVerify(DateTimeOffset.UtcNow);
            Need(string.Equals(Beta01BuildGuard.CanonicalPath(path),Beta01BuildGuard.CanonicalPath(Text(g,"contract_path")),StringComparison.OrdinalIgnoreCase),"Wrong contract path.");
            Need(hash.Length==64&&hash.All(c=>"0123456789abcdef".Contains(c)),"External exact contract digest required.");requestedPath=path;requestedHash=hash;
        }
        public void VerifyCurrentUnityGrantAndVersionReservation(string contractSha256,JObject c,DateTimeOffset now)
        {
            Need(requestedPath!=null&&requestedHash==contractSha256,"Contract anchor not supplied by launcher.");JObject g=ReadAndVerify(now);
            Need(Text(c,"unity_grant_sha256")==grantSha,"Contract is not bound to exact grant bytes.");
            foreach(string field in new[]{"project_root","output","target","version","entry_revision","base_composition_sha256"})Same(c,g,field);
            Need(Number(c,"android_version_code")==Number(g,"version_code")&&Number(c,"previous_android_version_code")==Number(g,"previous_version_code"),"Contract version differs.");
            Need((string?)c["delta"]?["sha256"]==Digest(g,"delta_sha256")&&(string?)c["input_manifest"]?["sha256"]==Digest(g,"input_manifest_sha256"),"Exact materialized manifest/delta not granted.");
            Need(Text(c,"launch_lease_sha256")==Text((JObject)g["launch_lease"]!,"sha256")&&Text(c,"version_reservation_sha256")==Text((JObject)g["version_reservation"]!,"sha256"),"Lease/reservation binding differs.");
            Need(now<Time(c,"expires_utc")&&Time(c,"expires_utc")<=Time(g,"expires_utc"),"Contract expired or outlives grant.");validatedContract=(JObject)c.DeepClone();
        }
        public void VerifyImmediatelyBeforeEffects(string contractSha256)
        {
            Need(validatedContract!=null&&requestedPath!=null&&requestedHash==contractSha256,"No validated contract.");
            Need(Beta01BuildGuard.HashPublicFile(requestedPath!)==contractSha256,"Contract changed before effects.");
            VerifyCurrentUnityGrantAndVersionReservation(contractSha256,validatedContract!,DateTimeOffset.UtcNow);
        }
    }
}
