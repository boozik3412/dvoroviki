#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1Android.Editor
{
    // Entry constructs the concrete production authority from external exact grant anchors.
    // Missing/expired/source/compiler grants deny. A source manifest is never authority;
    // owner acceptance of automatic effects is NOT an OS/device isolation claim.
    public interface IBeta01UnityBuildAuthority
    {
        void VerifyCurrentUnityGrantAndVersionReservation(string contractSha256, JObject boundContract, DateTimeOffset now);
    }
    public sealed class Beta01BoundBuild
    {
        internal Beta01BoundBuild(string root,string output,string target,string contractHash,string inputHash)
        { ProjectRoot=root;Output=output;Target=target;ContractSha256=contractHash;InputManifestSha256=inputHash; }
        public string ProjectRoot { get; }
        public string Output { get; }
        public string Target { get; }
        public string ContractSha256 { get; }
        public string InputManifestSha256 { get; }
        public string Version => "0.4.29";
        public int AndroidVersionCode => 37;
        public string[] Defines => Target=="Android" ? new[]{"DV_OFFLINE_MVP","DV_R1_CLIENT","DV_OFFLINE_NARROW_BETA"} : new[]{"DV_OFFLINE_MVP","DV_R1_CLIENT","DV_C08_LOCAL_SERVER"};
        public string[] Scenes => new[]{"Assets/Dvoroviki/HeadquartersDelivery/Scenes/C08Playable.unity","Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity"};
    }
    public static class Beta01BuildGuard
    {
        public const string Revision="BETA01-OFFLINE-NARROW-ORDINARY37-v1";
        public const string Scope="X:/DvorovikiBuilds/dv-offlinebeta-narrow01";
        public const string BaseComposition="71e32832894bf95ae4d718a313045b2427b68caf2895f2fde115d79bffc53b15";
        private static void Need(bool value,string reason) { if(!value)throw new InvalidDataException(reason); }
        public static string Hash(byte[] bytes) { using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant(); }
        private static string FileHash(string path) { using var f=File.OpenRead(Full(path));using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant(); }
        private static bool Digest(string value)=>value.Length==64&&value.All(c=>"0123456789abcdef".Contains(c));
        private static void NoReparse(string path)
        {
            for(string? p=path;p!=null;p=Path.GetDirectoryName(p))
            {
                FileAttributes attributes;
                try { attributes=File.GetAttributes(p); }
                catch(FileNotFoundException) { continue; } // Fresh output leaf can be absent.
                catch(DirectoryNotFoundException) { continue; }
                // Access/other IO errors propagate: never turn unknown attributes into acceptance.
                Need((attributes&FileAttributes.ReparsePoint)==0,"Reparse input/output denied.");
            }
        }
        private static string Full(string path)
        {
            Need(Path.IsPathFullyQualified(path),"Absolute bound path required.");
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            Need(full.Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar).All(p=>!p.Equals("secrets",StringComparison.OrdinalIgnoreCase)&&!p.StartsWith(".env",StringComparison.OrdinalIgnoreCase)&&!new[]{".key",".pem",".pfx",".p12",".jks",".keystore"}.Any(ext=>p.EndsWith(ext,StringComparison.OrdinalIgnoreCase))),"Private input forbidden before read.");NoReparse(full);return full;
        }
        private static string Under(string path,string root)
        {
            string value=Full(path),parent=Full(root);Need(value.StartsWith(parent+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Path outside owned boundary.");return value;
        }
        private static string Text(JObject obj,string key)=>obj[key]?.Type==JTokenType.String ? (string)obj[key]! : throw new InvalidDataException("Missing typed "+key);
        private static void Keys(JObject obj,params string[] fields)=>Need(obj.Properties().Select(p=>p.Name).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(fields.OrderBy(x=>x,StringComparer.Ordinal)),"Record fields differ.");
        private static JObject Json(byte[] bytes)
        {
            Need(bytes.Length<=8*1024*1024,"Bounded JSON required.");
            using var reader=new JsonTextReader(new StringReader(new UTF8Encoding(false,true).GetString(bytes))) {DateParseHandling=DateParseHandling.None,MaxDepth=32};
            var obj=JObject.Load(reader,new JsonLoadSettings {DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});Need(!reader.Read(),"Trailing JSON denied.");return obj;
        }
        private static JObject Record(JObject reference,string root,out string hash)
        {
            Keys(reference,"path","sha256");string path=Under(Text(reference,"path"),root);hash=Text(reference,"sha256");
            Need(Digest(hash)&&Path.GetExtension(path)==".json","Pinned JSON required.");byte[] bytes=File.ReadAllBytes(path);Need(Hash(bytes)==hash,"Record hash drift.");return Json(bytes);
        }
        private static string Relative(string value)
        {
            Need(!Path.IsPathRooted(value)&&!value.Contains('\\')&&!value.Contains(':'),"Relative source path required.");
            string normalized=value.Normalize(NormalizationForm.FormC);string[] parts=normalized.Split('/');
            Need(parts.All(p=>p.Length>0&&p!="."&&p!=".."&&!p.EndsWith(".")&&!p.EndsWith(" ")&&!p.Any(char.IsControl)&&!p.Equals("secrets",StringComparison.OrdinalIgnoreCase)&&!p.StartsWith(".env",StringComparison.OrdinalIgnoreCase)&&p.IndexOfAny(Path.GetInvalidFileNameChars())<0),"Unsafe/private source path.");
            Need(parts.All(p=>!new[]{".key",".pem",".pfx",".p12",".jks",".keystore"}.Any(ext=>p.EndsWith(ext,StringComparison.OrdinalIgnoreCase))),"Private source extension denied.");
            Need(parts.All(p=>!System.Text.RegularExpressions.Regex.IsMatch(p,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\..*)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)),"Reserved source name denied.");
            Need(parts[0]=="Assets"||parts[0]=="Packages"||parts[0]=="ProjectSettings","Explicit immutable source-tree scope required.");return normalized;
        }
        private static Dictionary<string,string> Rows(JArray rows)
        {
            var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(JObject row in rows){Keys(row,"path","sha256");string path=Relative(Text(row,"path")),hash=Text(row,"sha256");Need(Digest(hash)&&!result.ContainsKey(path),"Duplicate/colliding inventory row.");result.Add(path,hash);}return result;
        }
        private static void VerifySourceTree(string root,Dictionary<string,string> expected)
        {
            // Same traversal invariant as the accepted Python fullinventory scanner:
            // root/ancestors checked, every actual directory/file checked before use, exact set+hash.
            // No per-file replay of the entire ancestry and no cached hash/mtime acceptance.
            root=Full(root);string prefix=root+Path.DirectorySeparatorChar;
            var actual=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories=new List<DirectoryInfo>();
            void Regular(FileSystemInfo item)
            {
                item.Refresh();Need((item.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Device))==0,"Reparse/nonregular source entry denied.");
            }
            void Walk(DirectoryInfo folder)
            {
                Regular(folder);Need((folder.Attributes&FileAttributes.Directory)!=0,"Source directory missing.");directories.Add(folder);
                foreach(FileSystemInfo item in folder.EnumerateFileSystemInfos())
                {
                    Regular(item);string full=Path.GetFullPath(item.FullName);
                    Need(full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase),"Source path escape.");
                    string rel=Relative(Path.GetRelativePath(root,full).Replace('\\','/'));
                    Need(seen.Add(rel),"Actual normalized path collision.");
                    if(item is DirectoryInfo child)Walk(child);
                    else
                    {
                        Need(item is FileInfo&&(item.Attributes&FileAttributes.Directory)==0,"Nonregular source file.");
                        var file=(FileInfo)item;long length=file.Length;DateTime modified=file.LastWriteTimeUtc;
                        // Recheck direct parent and leaf before opening. FileShare.Read denies concurrent writers/deletion.
                        Regular(folder);Regular(file);
                        // Keep canonical paths for all guards; use the extended Windows spelling only for IO.
                        string ioPath=Path.DirectorySeparatorChar=='\\' ? @"\\?\"+full : full;
                        using(var stream=new FileStream(ioPath,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.SequentialScan))
                        using(var hash=SHA256.Create())actual.Add(rel,BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant());
                        Regular(file);Need(file.Length==length&&file.LastWriteTimeUtc==modified,"Source changed during hashing.");
                    }
                }
            }
            foreach(string name in new[]{"Assets","Packages","ProjectSettings"})Walk(new DirectoryInfo(Path.Combine(root,name)));
            foreach(var folder in directories)Regular(folder);NoReparse(root);
            Need(actual.Count==expected.Count&&expected.All(p=>actual.TryGetValue(p.Key,out string? hash)&&hash==p.Value),"Exact materialized source set/bytes differ.");
        }
        internal static JObject ReadAuthorityRecord(string path,string digest)
        {
            return Record(new JObject { ["path"]=path,["sha256"]=digest },"X:/Workspace/Project/coordination",out _);
        }
        internal static string CanonicalPath(string path)=>Full(path);
        internal static string HashPublicFile(string path)=>FileHash(path);
        public static Beta01BoundBuild Validate(string contractPath,string contractHash,string actualProject,string unityVersion,string requestedTarget,string activeTarget,DateTimeOffset now,IBeta01UnityBuildAuthority? authority)
        {
            // All operations below are read-only; no mutable Unity API appears in this class.
            Need(authority!=null,"Fresh trusted Unity grant/reservation verifier not installed; source is not authority.");
            byte[] bytes=File.ReadAllBytes(Under(contractPath,Scope+"/bindings"));Need(Digest(contractHash)&&Hash(bytes)==contractHash,"Contract bytes differ.");var c=Json(bytes);
            Keys(c,"kind","state","entry_revision","project_root","base_composition_sha256","base_manifest","delta","input_manifest","target","version","android_version_code","previous_android_version_code","output","unity_grant_sha256","launch_lease_sha256","version_reservation_sha256","expires_utc");
            Need(Text(c,"kind")=="BETA01_BOUND_BUILD_CONTRACT_V1"&&Text(c,"state")=="MATERIALIZED_REQUIRES_VERIFIED_UNITY_GRANT"&&Text(c,"entry_revision")==Revision,"Wrong contract/revision/state.");
            string root=Under(Text(c,"project_root"),Scope);Need(root==Full(Scope+"/client37")&&Full(actualProject)==root&&unityVersion=="6000.3.24f1","Wrong actual project or Unity revision.");
            string target=Text(c,"target");Need((target=="Android"||target=="StandaloneWindows64")&&target==requestedTarget&&target==activeTarget,"Target differs; entry never switches active platform.");
            Need(Text(c,"base_composition_sha256")==BaseComposition&&Text(c,"version")=="0.4.29"&&c["android_version_code"]?.Type==JTokenType.Integer&&(int)c["android_version_code"]! ==37&&c["previous_android_version_code"]?.Type==JTokenType.Integer&&(int)c["previous_android_version_code"]! ==36,"Wrong/uncertain next version; code36 forbidden.");
            foreach(string field in new[]{"unity_grant_sha256","launch_lease_sha256","version_reservation_sha256"})Need(Digest(Text(c,field))&&Text(c,field).Any(x=>x!='0'),"Verified future authority pins required.");
            Need(DateTimeOffset.Parse(Text(c,"expires_utc"),CultureInfo.InvariantCulture)>now,"Build contract expired.");
            string output=Under(Text(c,"output"),Scope+"/artifacts");string expectedName=target=="Android"?"Dvoroviki-Beta01-v37-arm64.apk":"Dvoroviki-Beta01-v37.exe";
            Need(Path.GetFileName(output)==expectedName&&!File.Exists(output)&&!Directory.Exists(output)&&!Directory.Exists(Path.GetDirectoryName(output))&&!File.Exists(Path.GetDirectoryName(output)),"Output/version namespace occupied or wrong filename.");
            JObject baseManifest=Record((JObject)c["base_manifest"]!,Scope+"/bindings",out string baseHash);Need(baseHash==BaseComposition,"Wrong base composition bytes.");
            // Base report rows are already exact pinned; drop its optional byte metadata explicitly.
            var baseRows=new JArray(((JArray)baseManifest["files"]!).OfType<JObject>().Select(r=>new JObject { ["path"]=r["path"],["sha256"]=r["sha256"] }));
            var expected=Rows(baseRows);JObject delta=Record((JObject)c["delta"]!,Scope+"/bindings",out string deltaHash);
            Need(Text(delta,"base_composition_sha256")==BaseComposition&&Text(delta,"entry_revision")==Revision,"Delta predecessor/revision mismatch.");
            var changed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(JObject row in (JArray)delta["files"]!)
            {
                string path=Relative(Text(row,"path"));Need(path.StartsWith("Assets/R1Android/Editor/",StringComparison.Ordinal)&&changed.Add(path),"Duplicate delta or entry outside owned Editor assembly.");
                string? before=(string?)row["before_sha256"];Need((expected.TryGetValue(path,out string old)?old:null)==before,"Delta predecessor bytes differ.");
                string after=Text(row,"after_sha256");Need(Digest(after),"Delta after hash invalid.");expected[path]=after;
            }
            JObject input=Record((JObject)c["input_manifest"]!,Scope+"/bindings",out string inputHash);
            Need(Text(input,"state")=="MATERIALIZED_EXACT_SOURCE"&&Full(Text(input,"project_root"))==root&&Text(input,"delta_sha256")==deltaHash,"Input manifest not bound to applied delta.");
            var listed=Rows((JArray)input["files"]!);Need(listed.Count==expected.Count&&expected.All(p=>listed.TryGetValue(p.Key,out string h)&&h==p.Value),"Materialized source not exact base+entry delta.");
            authority!.VerifyCurrentUnityGrantAndVersionReservation(contractHash,(JObject)c.DeepClone(),DateTimeOffset.UtcNow);
            VerifySourceTree(root,expected);
            // Runtime-generated Library/Temp/Logs are outside this explicitly source-only manifest.
            // Their bounds and pre-effect child effects are the independent future Unity grant's duty.
            DateTimeOffset finalNow=DateTimeOffset.UtcNow;Need(DateTimeOffset.Parse(Text(c,"expires_utc"),CultureInfo.InvariantCulture)>finalNow,"Build contract expired during file verification.");
            authority!.VerifyCurrentUnityGrantAndVersionReservation(contractHash,(JObject)c.DeepClone(),finalNow);
            return new Beta01BoundBuild(root,output,target,contractHash,inputHash);
        }
    }
}
