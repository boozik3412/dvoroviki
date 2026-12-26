#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
namespace Dvoroviki.R1Android.Editor
{
    public static class C08Build
    {
        private const string Root="X:/DvorovikiBuilds/dv-playable-c08-20261027";
        private const string Scene="Assets/Dvoroviki/HeadquartersDelivery/Scenes/C08Playable.unity";
        public static void Prepare()
        {
            if(Application.unityVersion!="6000.3.24f1"||Application.dataPath.Replace('\\','/')!=Root+"/client/Assets")throw new InvalidOperationException("Exact C08 project required");
            var scene=EditorSceneManager.OpenScene(MvpFirstPlayableBuild.ScenePath);
            foreach(var root in scene.GetRootGameObjects())foreach(var component in root.GetComponents<MonoBehaviour>())
                if(component!=null&&(component.GetType().Name=="WalkConsumerDemoRoot"||component.GetType().Name=="SyntheticEventPreview"||component.GetType().Name.EndsWith("Proof",StringComparison.Ordinal)))UnityEngine.Object.DestroyImmediate(component);
            if(!EditorSceneManager.SaveScene(scene,Scene,true))throw new IOException("C08 scene save failed");
            AssetDatabase.SaveAssets();Debug.Log("C08_NORMAL_SCENE_PREPARED no walk/event/proof components");
        }
        public static void Windows()=>Build(false);
        public static void Android()=>Build(true);
        private static void Build(bool android)
        {
            const string scratch="X:/DvorovikiBuilds/dv-playable-c08-20261029/resume04";
            Prepare();string output=Argument("-c08Output");if(!Path.GetFullPath(output).Replace('\\','/').StartsWith(scratch+"/artifacts/",StringComparison.Ordinal)||File.Exists(output))throw new IOException("Fresh C08 RESUME04 output required");
            if(!Path.GetTempPath().Replace('\\','/').StartsWith(scratch+"/tmp",StringComparison.Ordinal))throw new IOException("C08 RESUME04 temp escaped E");
            string gradle=Environment.GetEnvironmentVariable("GRADLE_USER_HOME")??"";if(!File.Exists(Path.Combine(gradle,"init.d/c08-offline.gradle")))throw new IOException("Offline Gradle init missing");
            var settings=Application.dataPath+"/../ProjectSettings/ProjectSettings.asset";byte[] original=File.ReadAllBytes(settings);
            string sdk=AndroidExternalToolsSettings.sdkRootPath,ndk=AndroidExternalToolsSettings.ndkRootPath,jdk=AndroidExternalToolsSettings.jdkRootPath;
            try
            {
                EditorSettings.cacheServerMode=CacheServerMode.Disabled;PlayerSettings.companyName="Dvoroviki";PlayerSettings.productName=android?"Дворовики MVP":"DvorovikiMVP";PlayerSettings.bundleVersion="0.4.4";PlayerSettings.defaultInterfaceOrientation=UIOrientation.Portrait;
                var target=android?BuildTarget.Android:BuildTarget.StandaloneWindows64;
                if(android)
                {
                    const string tools="X:/UnityEditors/6000.3.24f1/Editor/Data/PlaybackEngines/AndroidPlayer";
                    AndroidExternalToolsSettings.sdkRootPath=tools+"/SDK";AndroidExternalToolsSettings.ndkRootPath=tools+"/NDK";AndroidExternalToolsSettings.jdkRootPath=tools+"/OpenJDK";
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.dvoroviki.mvp.preview");PlayerSettings.Android.bundleVersionCode=13;
                    PlayerSettings.Android.minSdkVersion=(AndroidSdkVersions)31;PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)36;PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;PlayerSettings.Android.useCustomKeystore=false;
                    PlayerSettings.Android.forceInternetPermission=true;PlayerSettings.Android.forceSDCardPermission=false;PlayerSettings.Android.buildApkPerCpuArchitecture=false;
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{GraphicsDeviceType.OpenGLES3});EditorUserBuildSettings.buildAppBundle=false;EditorUserBuildSettings.exportAsGoogleAndroidProject=false;
                }
                else
                {
                    PlayerSettings.defaultScreenWidth=412;PlayerSettings.defaultScreenHeight=915;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.runInBackground=true;
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{GraphicsDeviceType.Direct3D11});
                }
                AssetDatabase.SaveAssets();Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                string[] defines=android?new[]{"DV_OFFLINE_MVP","DV_R1_CLIENT"}:new[]{"DV_OFFLINE_MVP","DV_R1_CLIENT","DV_C08_LOCAL_SERVER","DV_C08_QA","DV_R1_INTERNAL_FIXTURE"};
                var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{target=target,locationPathName=output,scenes=new[]{Scene,"Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity"},options=BuildOptions.None,extraScriptingDefines=defines});
                File.WriteAllText(Path.GetDirectoryName(output)+"/build-result.json",JsonUtility.ToJson(new Result{result=result.summary.result.ToString(),errors=result.summary.totalErrors,warnings=result.summary.totalWarnings,bytes=result.summary.totalSize,seconds=result.summary.totalTime.TotalSeconds,defines=defines},true));
                if(result.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("C08 build failed");
            }
            finally{AndroidExternalToolsSettings.sdkRootPath=sdk;AndroidExternalToolsSettings.ndkRootPath=ndk;AndroidExternalToolsSettings.jdkRootPath=jdk;AssetDatabase.SaveAssets();File.WriteAllBytes(settings,original);}
        }
        private static string Argument(string name){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,name);if(i<0||i+1>=args.Length)throw new ArgumentException(name);return args[i+1];}
        [Serializable]private sealed class Result{public string result="",version="0.4.4",source="Exact C08 input manifest + C07/C06 source layers";public int errors,warnings,versionCode=13;public ulong bytes;public double seconds;public string[] defines=Array.Empty<string>();}
    }
}
