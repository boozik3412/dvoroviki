#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.Headquarters.Client.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.HeadquartersDelivery.Client.Editor
{
    public static class LocalRouteSceneBuilder
    {
        [MenuItem("Dvoroviki/Headquarters/Build B1 B3 Local Route")]
        public static void Build()
        {
            string scenePath=HeadquartersDeliveryRoot.ScenePath;
            string sceneFile=AbsoluteAssetPath(scenePath);
            if(File.Exists(sceneFile)) throw new InvalidOperationException("Local route scene already exists; no overwrite.");
            string baselinePath=HeadquartersB0Composition.BaselineAssetPath;
            string baselineFile=AbsoluteAssetPath(baselinePath);
            if(!File.Exists(baselineFile) ||
                HashFile(baselineFile)!=HeadquartersB0Composition.BaselineSha256)
                throw new InvalidOperationException("Pinned HQ baseline is missing or drifted.");
            TextAsset baseline=AssetDatabase.LoadAssetAtPath<TextAsset>(baselinePath);
            if(baseline==null || !HeadquartersB0Composition.TryBuildRules(baseline.bytes,out _,out _))
                throw new InvalidOperationException("Pinned HQ baseline cannot build typed rules.");
            string courtyardPath=HeadquartersB0SceneBuilder.CourtyardPath;
            string courtyardFile=AbsoluteAssetPath(courtyardPath);
            if(!File.Exists(courtyardFile) ||
                HashFile(courtyardFile)!=HeadquartersB0SceneBuilder.ApprovedCourtyardSha256)
                throw new InvalidOperationException("Approved V4 courtyard is missing or drifted.");
            Sprite courtyard=AssetDatabase.LoadAssetAtPath<Sprite>(courtyardPath);
            if(courtyard==null) throw new InvalidOperationException("V4 courtyard must be imported as Sprite.");
            string? directory=Path.GetDirectoryName(sceneFile);
            if(string.IsNullOrEmpty(directory)) throw new InvalidOperationException("Scene directory unresolved.");
            Directory.CreateDirectory(directory);
            _=AbsoluteAssetPath(scenePath);
            Scene previous=SceneManager.GetActiveScene();
            bool pristine=Application.isBatchMode && previous.IsValid() && previous.isLoaded &&
                string.IsNullOrEmpty(previous.path) && !previous.isDirty && SceneManager.sceneCount==1;
            if(Application.isBatchMode && previous.IsValid() && previous.isLoaded &&
                string.IsNullOrEmpty(previous.path) && !pristine)
                throw new InvalidOperationException("Batch startup scene is not pristine.");
            Scene scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                pristine ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                if(!pristine && !SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException("Cannot activate isolated local route scene.");
                var root=new GameObject("B1B3LocalRouteRoot",typeof(HeadquartersB0View),
                    typeof(HeadquartersDeliveryRoot));
                root.GetComponent<HeadquartersDeliveryRoot>().BindReferences(
                    root.GetComponent<HeadquartersB0View>(),baseline,courtyard);
                if(!EditorSceneManager.SaveScene(scene,scenePath,false))
                    throw new IOException("Unity did not save the local route scene.");
            }
            finally
            {
                if(!pristine)
                {
                    if(previous.IsValid() && previous.isLoaded)SceneManager.SetActiveScene(previous);
                    if(scene.IsValid() && scene.isLoaded)EditorSceneManager.CloseScene(scene,true);
                }
            }
        }

        private static string HashFile(string path)
        {
            using var file=File.OpenRead(path);using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
        }
        private static string AbsoluteAssetPath(string assetPath)
        {
            if(!assetPath.StartsWith("Assets/",StringComparison.Ordinal) || assetPath.Contains(".."))
                throw new ArgumentException("Only fixed Assets paths allowed.",nameof(assetPath));
            string assets=Path.GetFullPath(Application.dataPath);
            string full=Path.GetFullPath(Path.Combine(assets,
                assetPath.Substring(7).Replace('/',Path.DirectorySeparatorChar)));
            if(!full.StartsWith(assets+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Asset escaped Unity Assets.");
            FileSystemInfo? cursor=new FileInfo(full);
            while(cursor!=null)
            {
                if(cursor.Exists && (cursor.Attributes&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Asset path has a reparse ancestor.");
                cursor=cursor is FileInfo file ? file.Directory : ((DirectoryInfo)cursor).Parent;
            }
            return full;
        }
    }
}
