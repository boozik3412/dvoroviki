#nullable enable
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
namespace Dvoroviki.R1Android.Editor
{
    public static class C07Build
    {
        private const string Root="X:/DvorovikiBuilds/dv-r1-final-c07-20261024";
        public static void Windows() => Build(false);
        public static void Android() => Build(true);
        public static void PrepareOnly() { PrepareGlyph(); AssetDatabase.SaveAssets(); Debug.Log("C07_PREPARE_ONLY_PASS"); }
        private static void PrepareGlyph()
        {
            const string fbx="Assets/C07GlyphSource/Glyph_C07.fbx";
            var importer=(ModelImporter)AssetImporter.GetAtPath(fbx);
            importer.animationType=ModelImporterAnimationType.Legacy; importer.importAnimation=true; importer.importBlendShapes=true;
            importer.meshCompression=ModelImporterMeshCompression.Off; importer.isReadable=true; importer.importNormals=ModelImporterNormals.Import;
            importer.weldVertices=false; importer.optimizeMeshPolygons=false; importer.optimizeMeshVertices=false;
            importer.importBlendShapeNormals=ModelImporterNormals.Calculate; importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationCompression=ModelImporterAnimationCompression.Off; importer.SaveAndReimport();
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(fbx); if(asset==null)throw new InvalidDataException("C07 FBX missing");
            var clips=AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__",StringComparison.Ordinal)).ToArray();
            if(clips.Length!=1||clips[0].length<4.9f||!clips[0].legacy)throw new InvalidDataException("C07 recorded clip must retain150frames");
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            try
            {
                Directory.CreateDirectory(Application.dataPath+"/Resources/C07Glyph");
                var textureImporter=(TextureImporter)AssetImporter.GetAtPath("Assets/C07GlyphSource/Atlas.png");
                textureImporter.textureCompression=TextureImporterCompression.Uncompressed;textureImporter.maxTextureSize=2048;textureImporter.sRGBTexture=true;textureImporter.SaveAndReimport();
                var texture=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/C07GlyphSource/Atlas.png");
                Shader shader=Shader.Find("Universal Render Pipeline/Lit"); if(shader==null)throw new InvalidDataException("Pinned URP Lit unavailable");
                var renderers=instance.GetComponentsInChildren<Renderer>();
                foreach(var renderer in renderers)
                {
                    string surface=renderer.name.Contains("Eye")?"Eye":renderer.name.Contains("Curls")?"Hair":renderer.name.Contains("IndependentBase")||renderer.name.Contains("Lids")?"Skin":"Fabric";
                    float roughness=surface=="Eye"?.24f:surface=="Hair"?.50f:surface=="Skin"?.55f:.72f;
                    string matPath="Assets/Resources/C07Glyph/"+surface+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if(material==null){material=new Material(shader);material.SetTexture("_BaseMap",texture);material.SetFloat("_Smoothness",1-roughness);AssetDatabase.CreateAsset(material,matPath);}
                    renderer.sharedMaterials=Enumerable.Repeat(material,renderer.sharedMaterials.Length).ToArray();
                }
                var skins=instance.GetComponentsInChildren<SkinnedMeshRenderer>();
                if(skins.Length==0||!skins.Any(s=>s.sharedMesh.blendShapeCount>60))throw new InvalidDataException("C07 morph geometry absent");
                int joints=skins.SelectMany(s=>s.bones).Distinct().Count();if(joints!=56)throw new InvalidDataException("C07 skeleton joint count "+joints);
                var anim=instance.GetComponent<Animation>()??instance.AddComponent<Animation>();anim.clip=clips[0];anim.AddClip(clips[0],clips[0].name);anim.playAutomatically=true;anim.wrapMode=WrapMode.Loop;
                var curves=AnimationUtility.GetCurveBindings(clips[0]);if(!curves.Any(c=>c.propertyName.StartsWith("blendShape.",StringComparison.Ordinal)))throw new InvalidDataException("FBX dropped recorded cloth curves");
                string validation=Root+"/reports/"+new DirectoryInfo(Path.GetDirectoryName(Argument("-r1Output"))!).Name;Directory.CreateDirectory(validation);
                foreach(string kind in new[]{"bomber","skort"})
                {
                    var renderer=skins.Single(s=>s.name=="G04_Physical_"+kind);var baked=new Mesh();
                    try
                    {
                        using var stream=new BinaryWriter(File.Create(validation+"/"+kind+"-unity.bin"));stream.Write(150);stream.Write(renderer.sharedMesh.vertexCount);
                        for(int frame=0;frame<150;frame++)
                        {
                            clips[0].SampleAnimation(instance,frame/30f);renderer.BakeMesh(baked);
                            foreach(Vector3 v in baked.vertices)
                            {
                                Vector3 point=renderer.transform.TransformPoint(v);
                                if(float.IsNaN(point.x)||float.IsInfinity(point.x)||float.IsNaN(point.y)||float.IsInfinity(point.y)||float.IsNaN(point.z)||float.IsInfinity(point.z))throw new InvalidDataException("Nonfinite C07 sample");
                                stream.Write(point.x);stream.Write(point.y);stream.Write(point.z);
                            }
                            for(int shape=0;shape<renderer.sharedMesh.blendShapeCount;shape++)if(renderer.GetBlendShapeWeight(shape)<-.001f||renderer.GetBlendShapeWeight(shape)>100.001f)throw new InvalidDataException("Nonnegative C07 morph range violated");
                        }
                    }
                    finally{UnityEngine.Object.DestroyImmediate(baked);}
                }
                clips[0].SampleAnimation(instance,0);
                foreach(var renderer in renderers)
                {
                    var baked=new Mesh();
                    try
                    {
                        Mesh originalMesh;
                        if(renderer is SkinnedMeshRenderer skinned){originalMesh=skinned.sharedMesh;skinned.BakeMesh(baked);}
                        else{originalMesh=renderer.GetComponent<MeshFilter>().sharedMesh;UnityEngine.Object.DestroyImmediate(baked);baked=UnityEngine.Object.Instantiate(originalMesh);}
                        Vector3[] points=baked.vertices;Vector2[] uv=originalMesh.uv;if(points.Length!=uv.Length)throw new InvalidDataException("UV0 vertex count mismatch");
                        using(var indices=new BinaryWriter(File.Create(validation+"/"+renderer.name+"-indices.bin"))){int[] triangles=originalMesh.triangles;indices.Write(triangles.Length);foreach(int index in triangles)indices.Write(index);}
                        using var stream=new BinaryWriter(File.Create(validation+"/"+renderer.name+"-uv.bin"));stream.Write(points.Length);
                        for(int i=0;i<points.Length;i++){Vector3 p=renderer.transform.TransformPoint(points[i]);stream.Write(p.x);stream.Write(p.y);stream.Write(p.z);stream.Write(uv[i].x);stream.Write(uv[i].y);}
                    }
                    finally{UnityEngine.Object.DestroyImmediate(baked);}
                }
                PrefabUtility.SaveAsPrefabAsset(instance,"Assets/Resources/C07Glyph/Glyph.prefab");
                File.WriteAllText(Root+"/reports/UNITY-IMPORT.json",JsonUtility.ToJson(new ImportResult{bones=joints,renderers=renderers.Length,clipSeconds=clips[0].length,morphCurves=curves.Count(c=>c.propertyName.StartsWith("blendShape.",StringComparison.Ordinal)),triangles=skins.Sum(s=>s.sharedMesh.triangles.Length/3)},true));
            }
            finally{UnityEngine.Object.DestroyImmediate(instance);}
        }
        private static void Build(bool android)
        {
            if(Application.unityVersion!="6000.3.24f1"||Application.dataPath.Replace('\\','/')!=Root+"/client/Assets")throw new InvalidOperationException("Exact C07 project required");
            if(!Path.GetTempPath().Replace('\\','/').StartsWith(Root+"/tmp",StringComparison.Ordinal))throw new IOException("C07 temp escaped E");
            string output=Argument("-r1Output");if(!Path.GetFullPath(output).Replace('\\','/').StartsWith(Root+"/artifacts/",StringComparison.Ordinal)||File.Exists(output))throw new IOException("Fresh own output required");
            string settings=Application.dataPath+"/../ProjectSettings/ProjectSettings.asset";byte[] original=File.ReadAllBytes(settings);
            string sdk=AndroidExternalToolsSettings.sdkRootPath,ndk=AndroidExternalToolsSettings.ndkRootPath,jdk=AndroidExternalToolsSettings.jdkRootPath;
            try
            {
                EditorSettings.cacheServerMode=CacheServerMode.Disabled;Lightmapping.giWorkflowMode=Lightmapping.GIWorkflowMode.OnDemand;
                PrepareGlyph();C03ApprovedArtGate.ValidateOptional();MvpFirstPlayableBuild.PrepareScene();
                PlayerSettings.companyName="Dvoroviki";PlayerSettings.productName=android?"Дворовики MVP":"DvorovikiMVP";PlayerSettings.bundleVersion="0.4.3";PlayerSettings.defaultInterfaceOrientation=UIOrientation.Portrait;
                var target=android?BuildTarget.Android:BuildTarget.StandaloneWindows64;
                if(android)
                {
                    const string tools="X:/UnityEditors/6000.3.24f1/Editor/Data/PlaybackEngines/AndroidPlayer";
                    AndroidExternalToolsSettings.sdkRootPath=tools+"/SDK";AndroidExternalToolsSettings.ndkRootPath=tools+"/NDK";AndroidExternalToolsSettings.jdkRootPath=tools+"/OpenJDK";
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.dvoroviki.mvp.preview");PlayerSettings.Android.bundleVersionCode=12;
                    PlayerSettings.Android.minSdkVersion=(AndroidSdkVersions)31;PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)36;PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
                    PlayerSettings.Android.useCustomKeystore=false;PlayerSettings.Android.forceInternetPermission=true;PlayerSettings.Android.forceSDCardPermission=false;PlayerSettings.Android.buildApkPerCpuArchitecture=false;
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{GraphicsDeviceType.OpenGLES3});EditorUserBuildSettings.buildAppBundle=false;EditorUserBuildSettings.exportAsGoogleAndroidProject=false;
                }
                else
                {
                    PlayerSettings.defaultScreenWidth=412;PlayerSettings.defaultScreenHeight=915;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.runInBackground=true;
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{GraphicsDeviceType.Direct3D11});
                }
                AssetDatabase.SaveAssets();Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{target=target,locationPathName=output,scenes=new[]{MvpFirstPlayableBuild.ScenePath,"Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity"},options=BuildOptions.None,extraScriptingDefines=new[]{"DV_OFFLINE_MVP","DV_R1_CLIENT","DV_R1_INTERNAL_FIXTURE"}});
                File.WriteAllText(Path.GetDirectoryName(output)+"/build-result.json",JsonUtility.ToJson(new Result{result=report.summary.result.ToString(),errors=report.summary.totalErrors,warnings=report.summary.totalWarnings,bytes=report.summary.totalSize,seconds=report.summary.totalTime.TotalSeconds},true));
                if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("C07 build failed");
            }
            finally{AndroidExternalToolsSettings.sdkRootPath=sdk;AndroidExternalToolsSettings.ndkRootPath=ndk;AndroidExternalToolsSettings.jdkRootPath=jdk;AssetDatabase.SaveAssets();File.WriteAllBytes(settings,original);}
        }
        private static string Argument(string name){var args=Environment.GetCommandLineArgs();return args[Array.IndexOf(args,name)+1];}
        [Serializable]private sealed class ImportResult{public int bones,renderers,morphCurves,triangles;public float clipSeconds;}
        [Serializable]private sealed class Result{public string result="",source="C06-ba328c707+C07-pinned-input-manifest";public int errors,warnings;public ulong bytes;public double seconds;}
    }
}
