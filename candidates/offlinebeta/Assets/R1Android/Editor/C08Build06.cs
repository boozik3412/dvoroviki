#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
namespace Dvoroviki.R1Android.Editor
{
    public static class C08Build06
    {
        private const string Scratch="X:/DvorovikiBuilds/dv-playable-c08-20261030/resume06";
        public static void Prepare()=>C08Build05.Prepare();
        public static void Android()
        {
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-c08Output");
            if(index<0||index+1>=args.Length)throw new ArgumentException("-c08Output required");
            string output=Path.GetFullPath(args[index+1]).Replace('\\','/');
            if(!output.StartsWith(Scratch+"/artifacts/",StringComparison.Ordinal)||File.Exists(output))throw new IOException("Fresh RESUME06 APK path required");
            if(!Path.GetTempPath().Replace('\\','/').StartsWith(Scratch+"/tmp/",StringComparison.Ordinal))throw new IOException("RESUME06 TEMP required");
            string gradle=Environment.GetEnvironmentVariable("GRADLE_USER_HOME")??"";
            if(Path.GetFullPath(gradle).Replace('\\','/')!=Scratch+"/cache/gradle"||!File.Exists(Path.Combine(gradle,"init.d/c08-offline.gradle")))throw new IOException("Owned offline Gradle configuration required");
            Prepare();
            string settings=Application.dataPath+"/../ProjectSettings/ProjectSettings.asset";byte[] original=File.ReadAllBytes(settings);
            string sdk=AndroidExternalToolsSettings.sdkRootPath,ndk=AndroidExternalToolsSettings.ndkRootPath,jdk=AndroidExternalToolsSettings.jdkRootPath;
            try
            {
                const string tools="X:/UnityEditors/6000.3.24f1/Editor/Data/PlaybackEngines/AndroidPlayer";
                AndroidExternalToolsSettings.sdkRootPath=tools+"/SDK";AndroidExternalToolsSettings.ndkRootPath=tools+"/NDK";AndroidExternalToolsSettings.jdkRootPath=tools+"/OpenJDK";
                EditorSettings.cacheServerMode=CacheServerMode.Disabled;
                PlayerSettings.companyName="Dvoroviki";PlayerSettings.productName="Дворовики MVP";PlayerSettings.bundleVersion="0.4.4";PlayerSettings.defaultInterfaceOrientation=UIOrientation.Portrait;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.dvoroviki.mvp.preview");PlayerSettings.Android.bundleVersionCode=13;
                PlayerSettings.Android.minSdkVersion=(AndroidSdkVersions)31;PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)36;PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
                PlayerSettings.Android.useCustomKeystore=false;PlayerSettings.Android.forceInternetPermission=true;PlayerSettings.Android.forceSDCardPermission=false;PlayerSettings.Android.buildApkPerCpuArchitecture=false;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.OpenGLES3});
                EditorUserBuildSettings.buildAppBundle=false;EditorUserBuildSettings.exportAsGoogleAndroidProject=false;
                AssetDatabase.SaveAssets();Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                string[] defines={"DV_OFFLINE_MVP","DV_R1_CLIENT"};
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{target=BuildTarget.Android,locationPathName=output,scenes=new[]{"Assets/Dvoroviki/HeadquartersDelivery/Scenes/C08Playable.unity","Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity"},options=BuildOptions.None,extraScriptingDefines=defines});
                File.WriteAllText(Path.GetDirectoryName(output)+"/build-result.json",JsonUtility.ToJson(new Result{result=report.summary.result.ToString(),errors=report.summary.totalErrors,warnings=report.summary.totalWarnings,bytes=report.summary.totalSize,seconds=report.summary.totalTime.TotalSeconds,defines=defines},true));
                if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("C08 RESUME06 build failed");
            }
            finally{AndroidExternalToolsSettings.sdkRootPath=sdk;AndroidExternalToolsSettings.ndkRootPath=ndk;AndroidExternalToolsSettings.jdkRootPath=jdk;AssetDatabase.SaveAssets();File.WriteAllBytes(settings,original);}
        }
        [Serializable]private sealed class Result{public string result="",version="0.4.4";public int errors,warnings,versionCode=13;public ulong bytes;public double seconds;public string[] defines=Array.Empty<string>();}
    }
}
