#nullable enable
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.R1Android.Editor
{
    // Replacement overlay only. Frozen old project/entry are never patched in place.
    public static class Beta01Build
    {
        public static void Windows()=>Build("StandaloneWindows64");
        public static void Android()=>Build("Android");
        private static string Argument(string name)
        {
            string[] args=Environment.GetCommandLineArgs();int[] matches=args.Select((x,i)=>(x,i)).Where(p=>p.x==name).Select(p=>p.i).ToArray();
            if(matches.Length!=1||matches[0]+1>=args.Length)throw new ArgumentException("One exact "+name+" required.");return args[matches[0]+1];
        }
        private static void Build(string requestedTarget)
        {
            // Only an externally supplied exact current coordinator grant can construct this verifier.
            // Missing/old/source/compiler/UNIT_TEST_ONLY documents fail closed; no injection/default allow.
            var authority=Beta01ProductionAuthority.Load(Argument("-betaGrant"),Argument("-betaGrantSha256"));
            string contractPath=Argument("-betaContract"),contractHash=Argument("-betaContractSha256");
            authority.VerifyRequestedContract(contractPath,contractHash);
            Beta01BoundBuild plan=Beta01BuildGuard.Validate(contractPath,contractHash,Path.GetFullPath(Application.dataPath+"/.."),Application.unityVersion,requestedTarget,EditorUserBuildSettings.activeBuildTarget.ToString(),DateTimeOffset.UtcNow,authority);
            // Only read-only observations until every guard below has passed.
            bool android=plan.Target=="Android";BuildTarget target=android?BuildTarget.Android:BuildTarget.StandaloneWindows64;
            NamedBuildTarget named=android?NamedBuildTarget.Android:NamedBuildTarget.Standalone;
            if(!android)throw new InvalidOperationException("This delivery grant is Android-only.");
            if(PlayerSettings.GetScriptingDefineSymbols(named).Split(';').Any(x=>x=="DV_ANDROID_INTERNAL_TEST_CHANNEL"||x=="DV_ONLINE01_SHELL_BOOTSTRAP"||x=="DV_C08_QA"||x=="DV_R1_INTERNAL_FIXTURE"))throw new InvalidOperationException("No implicit channel/proof activation.");
            // Dedicated symbols are added by the bound plan; the operator IPC MUST remain disabled.
            const string androidNs="http://schemas.android.com/apk/res/android";
            var manifest=new System.Xml.XmlDocument {XmlResolver=null};
            using(var reader=System.Xml.XmlReader.Create(Path.Combine(plan.ProjectRoot,"Assets/Plugins/Android/DvorovikiActivity.androidlib/src/main/AndroidManifest.xml"),
                new System.Xml.XmlReaderSettings {DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null}))manifest.Load(reader);
            var providers=manifest.SelectNodes("/manifest/application/provider")!.Cast<System.Xml.XmlElement>()
                .Where(p=>p.GetAttribute("name",androidNs)=="com.dvoroviki.r1.online.OnlineOperatorProvider").ToArray();
            if(providers.Length!=1||providers[0].GetAttribute("enabled",androidNs)!="false"||
                providers[0].GetAttribute("exported",androidNs)!="false"||providers[0].GetAttribute("grantUriPermissions",androidNs)!="false")
                throw new InvalidOperationException("Disabled exact ONLINE01 provider required; activation is separate.");
            // The saved source settings were restored after earlier builds (code1/prototype/x86_64).
            // Previous published/candidate code16 is bound by reservation, not inferred from this file.
            if(PlayerSettings.Android.bundleVersionCode>=plan.AndroidVersionCode||PlayerSettings.Android.bundleVersionCode<1||EditorUserBuildSettings.buildAppBundle||EditorUserBuildSettings.exportAsGoogleAndroidProject||PlayerSettings.Android.useCustomKeystore)throw new InvalidOperationException("Occupied/uncertain source version or unsupported output/signing mode.");
            const string tools="X:/UnityEditors/6000.3.24f1/Editor/Data/PlaybackEngines/AndroidPlayer";
            if(Path.GetFullPath(UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath)!=Path.GetFullPath(tools+"/SDK")||Path.GetFullPath(UnityEditor.Android.AndroidExternalToolsSettings.ndkRootPath)!=Path.GetFullPath(tools+"/NDK")||Path.GetFullPath(UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath)!=Path.GetFullPath(tools+"/OpenJDK"))throw new InvalidOperationException("Configured Android tool paths differ from granted installed toolchain.");
            foreach(string scene in plan.Scenes)if(!File.Exists(Path.Combine(plan.ProjectRoot,scene)))throw new FileNotFoundException("Pinned normal scene absent.",scene);
            string settings=Path.Combine(plan.ProjectRoot,"ProjectSettings/ProjectSettings.asset");byte[] original=File.ReadAllBytes(settings);
            string previousProductName=PlayerSettings.productName;string previousVersion=PlayerSettings.bundleVersion;int previousCode=PlayerSettings.Android.bundleVersionCode;
            string previousPackage=PlayerSettings.GetApplicationIdentifier(named);var previousBackend=PlayerSettings.GetScriptingBackend(named);var previousArchitectures=PlayerSettings.Android.targetArchitectures;
            var previousMin=PlayerSettings.Android.minSdkVersion;var previousTarget=PlayerSettings.Android.targetSdkVersion;var previousGraphics=PlayerSettings.GetGraphicsAPIs(target);bool previousDefaultGraphics=PlayerSettings.GetUseDefaultGraphicsAPIs(target);
            bool previousInternet=PlayerSettings.Android.forceInternetPermission,previousStorage=PlayerSettings.Android.forceSDCardPermission,previousSplit=PlayerSettings.Android.buildApkPerCpuArchitecture;
            string outputDirectory=Path.GetDirectoryName(plan.Output)!;
            // Exclusive claim and collision recheck before any mutable Unity API. No overwrite/retry.
            authority.VerifyImmediatelyBeforeEffects(plan.ContractSha256);
            Directory.CreateDirectory(outputDirectory);
            using(var claim=new FileStream(Path.Combine(outputDirectory,"build-entry.claim"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                if(Directory.EnumerateFileSystemEntries(outputDirectory).Count()!=1||File.Exists(plan.Output))throw new IOException("Output collision after validation.");
                try
                {
                    PlayerSettings.productName="Дворовики — закрытая бета";PlayerSettings.bundleVersion=plan.Version;
                    if(android)PlayerSettings.Android.bundleVersionCode=plan.AndroidVersionCode;
                    PlayerSettings.SetApplicationIdentifier(named,"com.dvoroviki.mvp.offlinebeta");PlayerSettings.SetScriptingBackend(named,ScriptingImplementation.IL2CPP);
                    PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;PlayerSettings.Android.minSdkVersion=(AndroidSdkVersions)31;PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)36;
                    PlayerSettings.Android.forceInternetPermission=false;PlayerSettings.Android.forceSDCardPermission=false;PlayerSettings.Android.buildApkPerCpuArchitecture=false;
                    PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{GraphicsDeviceType.OpenGLES3});
                    // Existing exact normal C08 scene is reused; no art import, scene rewrite or proof cleanup.
                    BuildReport report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {target=target,locationPathName=plan.Output,scenes=plan.Scenes,options=BuildOptions.None,extraScriptingDefines=plan.Defines});
                    using(var result=new FileStream(Path.Combine(outputDirectory,"build-result.json"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using(var writer=new StreamWriter(result))writer.Write(JsonUtility.ToJson(new Result {result=report.summary.result.ToString(),errors=report.summary.totalErrors,warnings=report.summary.totalWarnings,version=plan.Version,versionCode=plan.AndroidVersionCode,target=plan.Target,contractSha256=plan.ContractSha256,inputManifestSha256=plan.InputManifestSha256,defines=plan.Defines},true));
                    if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Bound beta build failed; original evidence retained.");
                }
                finally
                {
                    try
                    {
                    PlayerSettings.productName=previousProductName;PlayerSettings.bundleVersion=previousVersion;if(android)PlayerSettings.Android.bundleVersionCode=previousCode;
                    PlayerSettings.SetApplicationIdentifier(named,previousPackage);PlayerSettings.SetScriptingBackend(named,previousBackend);PlayerSettings.Android.targetArchitectures=previousArchitectures;
                    PlayerSettings.Android.minSdkVersion=previousMin;PlayerSettings.Android.targetSdkVersion=previousTarget;PlayerSettings.SetGraphicsAPIs(target,previousGraphics);PlayerSettings.SetUseDefaultGraphicsAPIs(target,previousDefaultGraphics);
                    PlayerSettings.Android.forceInternetPermission=previousInternet;PlayerSettings.Android.forceSDCardPermission=previousStorage;PlayerSettings.Android.buildApkPerCpuArchitecture=previousSplit;
                    }
                    finally { File.WriteAllBytes(settings,original); }
                }
            }
        }
        [Serializable]private sealed class Result {public string result="",version="",target="",contractSha256="",inputManifestSha256="";public int errors,warnings,versionCode;public string[] defines=Array.Empty<string>();}
    }
}
