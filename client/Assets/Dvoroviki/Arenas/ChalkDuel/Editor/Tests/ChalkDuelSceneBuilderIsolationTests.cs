using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.Arenas.ChalkDuel.Editor.Tests
{
    public sealed class ChalkDuelSceneBuilderIsolationTests
    {
        private const string TestPrefix = "Assets/Dvoroviki/Arenas/ChalkDuel/Editor/Tests/";
        private readonly List<Scene> ownedScenes = new List<Scene>();
        private readonly List<string> ownedCandidatePaths = new List<string>();
        private Scene originalActiveScene;
        private SceneHandle[] originalSceneHandles;
        private string generatedScenePath;
        private string foreignAssetPath;
        private string contextScenePath;
        private string existingFileTargetPath;
        private string existingMetaTargetPath;

        [SetUp]
        public void SetUp()
        {
            originalActiveScene = SceneManager.GetActiveScene();
            originalSceneHandles = LoadedSceneHandles();
            ownedScenes.Clear();
            ownedCandidatePaths.Clear();
            string suffix = Guid.NewGuid().ToString("N");
            generatedScenePath = TestPrefix + "SceneBuilder-" + suffix + ".generated.unity";
            foreignAssetPath = TestPrefix + "ForeignAsset-" + suffix + ".generated.asset";
            contextScenePath = TestPrefix + "Context-" + suffix + ".context.unity";
            existingFileTargetPath = TestPrefix + "ExistingFile-" + suffix + ".generated.unity";
            existingMetaTargetPath = TestPrefix + "ExistingMeta-" + suffix + ".generated.unity";
            ownedCandidatePaths.Add(generatedScenePath);
            ownedCandidatePaths.Add(foreignAssetPath);
            ownedCandidatePaths.Add(contextScenePath);
            ownedCandidatePaths.Add(existingFileTargetPath);
            ownedCandidatePaths.Add(existingMetaTargetPath);
            foreach (string path in ownedCandidatePaths) AssertFreshCandidate(path);
        }

        [TearDown]
        public void TearDown()
        {
            if (originalActiveScene.IsValid() && originalActiveScene.isLoaded &&
                SceneManager.GetActiveScene().handle != originalActiveScene.handle)
                SceneManager.SetActiveScene(originalActiveScene);
            for (int index = ownedScenes.Count - 1; index >= 0; index--)
            {
                Scene scene = ownedScenes[index];
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
            foreach (string path in ownedCandidatePaths) DeleteCreatedCandidate(path);
            if (originalSceneHandles != null)
                Assert.That(originalSceneHandles.All(IsSceneHandleLoaded), Is.True, "A pre-existing scene was closed by the test.");
        }

        [Test]
        public void BuildSceneRejectsForeignDirtyAssetBeforeSceneMutation()
        {
            SceneHandle activeHandle = SceneManager.GetActiveScene().handle;
            SceneBuilderSentinel foreignAsset = ScriptableObject.CreateInstance<SceneBuilderSentinel>();
            foreignAsset.Value = 1;
            AssetDatabase.CreateAsset(foreignAsset, foreignAssetPath);
            AssetDatabase.SaveAssetIfDirty(foreignAsset);
            string foreignAssetFullPath = FullAssetPath(foreignAssetPath);
            string savedAsset = File.ReadAllText(foreignAssetFullPath);
            foreignAsset.Value = 2;
            EditorUtility.SetDirty(foreignAsset);

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
                ChalkDuelSceneBuilder.BuildSceneAtPath(generatedScenePath));

            Assert.That(exception.Message, Does.Contain("dirty assets"));
            Assert.That(SceneManager.GetActiveScene().handle == activeHandle, Is.True);
            Assert.That(EditorUtility.IsDirty(foreignAsset), Is.True);
            Assert.That(foreignAsset.Value, Is.EqualTo(2));
            Assert.That(File.ReadAllText(foreignAssetFullPath), Is.EqualTo(savedAsset));
            Assert.That(CandidateExists(generatedScenePath), Is.False);
            Assert.That(originalSceneHandles.All(IsSceneHandleLoaded), Is.True);
        }

        [Test]
        public void BuildSceneRefusesUntitledSceneAndPreservesOwnedAdditiveContext()
        {
            Scene contextScene = OpenOwnedContextScene();
            string contextFullPath = FullAssetPath(contextScenePath);
            string savedContext = File.ReadAllText(contextFullPath);
            SetActive(contextScene);
            GameObject foreignObject = new GameObject("ForeignDirtyObject");
            EditorSceneManager.MarkSceneDirty(contextScene);
            Scene untitledScene = EnsureUntitledSceneIsLoaded();
            SetActive(contextScene);

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
                ChalkDuelSceneBuilder.BuildSceneAtPath(generatedScenePath));

            Assert.That(exception.Message, Does.Contain("untitled scene"));
            Assert.That(contextScene.isLoaded, Is.True);
            Assert.That(untitledScene.isLoaded, Is.True);
            Assert.That(SceneManager.GetActiveScene().handle == contextScene.handle, Is.True);
            Assert.That(contextScene.isDirty, Is.True);
            Assert.That(contextScene.GetRootGameObjects().Any(item => item == foreignObject), Is.True);
            Assert.That(File.ReadAllText(contextFullPath), Is.EqualTo(savedContext));
            Assert.That(CandidateExists(generatedScenePath), Is.False);
            Assert.That(originalSceneHandles.All(IsSceneHandleLoaded), Is.True);
        }

        [Test]
        public void BuildSceneRejectsPathsOutsideOwnedTargetsAndTraversal()
        {
            const string protectedScenePath = "Assets/Dvoroviki/Scenes/Bootstrap.unity";
            SceneAsset protectedScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(protectedScenePath);
            Assert.That(protectedScene, Is.Not.Null);
            string traversal = TestPrefix + "../Tests/Traversal.generated.unity";

            Assert.Throws<ArgumentException>(() => ChalkDuelSceneBuilder.BuildSceneAtPath(protectedScenePath));
            Assert.Throws<ArgumentException>(() => ChalkDuelSceneBuilder.BuildSceneAtPath(traversal));

            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(protectedScenePath), Is.SameAs(protectedScene));
            Assert.That(originalSceneHandles.All(IsSceneHandleLoaded), Is.True);
        }

        [Test]
        public void BuildSceneRequiresFreshGeneratedTestFileAndMetaTargets()
        {
            string existingFileFullPath = FullAssetPath(existingFileTargetPath);
            const string fileSentinel = "pre-existing generated scene fixture";
            File.WriteAllText(existingFileFullPath, fileSentinel);
            InvalidOperationException fileException = Assert.Throws<InvalidOperationException>(() =>
                ChalkDuelSceneBuilder.BuildSceneAtPath(existingFileTargetPath));
            Assert.That(fileException.Message, Does.Contain("must be fresh"));
            Assert.That(File.ReadAllText(existingFileFullPath), Is.EqualTo(fileSentinel));

            string existingMetaFullPath = FullAssetPath(existingMetaTargetPath) + ".meta";
            const string metaSentinel = "pre-existing generated scene meta fixture";
            File.WriteAllText(existingMetaFullPath, metaSentinel);
            InvalidOperationException metaException = Assert.Throws<InvalidOperationException>(() =>
                ChalkDuelSceneBuilder.BuildSceneAtPath(existingMetaTargetPath));
            Assert.That(metaException.Message, Does.Contain("must be fresh"));
            Assert.That(File.ReadAllText(existingMetaFullPath), Is.EqualTo(metaSentinel));
            Assert.That(File.Exists(FullAssetPath(existingMetaTargetPath)), Is.False);
            Assert.That(originalSceneHandles.All(IsSceneHandleLoaded), Is.True);
        }

        private Scene OpenOwnedContextScene()
        {
            File.Copy(FullAssetPath(ChalkDuelSceneBuilder.ScenePath), FullAssetPath(contextScenePath));
            AssetDatabase.ImportAsset(
                contextScenePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Scene scene = EditorSceneManager.OpenScene(contextScenePath, OpenSceneMode.Additive);
            ownedScenes.Add(scene);
            return scene;
        }

        private Scene EnsureUntitledSceneIsLoaded()
        {
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene loaded = SceneManager.GetSceneAt(index);
                if (string.IsNullOrEmpty(loaded.path)) return loaded;
            }
            Scene previousActive = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            ownedScenes.Add(scene);
            SetActive(scene);
            new GameObject("OwnedUntitledBlocker");
            EditorSceneManager.MarkSceneDirty(scene);
            if (previousActive.IsValid() && previousActive.isLoaded) SetActive(previousActive);
            return scene;
        }

        private static void SetActive(Scene scene)
        {
            if (SceneManager.GetActiveScene().handle != scene.handle)
                Assert.That(SceneManager.SetActiveScene(scene), Is.True);
        }

        private static SceneHandle[] LoadedSceneHandles()
        {
            return Enumerable.Range(0, SceneManager.sceneCount)
                .Select(index => SceneManager.GetSceneAt(index).handle)
                .ToArray();
        }

        private static bool IsSceneHandleLoaded(SceneHandle handle)
        {
            for (int index = 0; index < SceneManager.sceneCount; index++)
                if (SceneManager.GetSceneAt(index).handle == handle) return true;
            return false;
        }

        private static string FullAssetPath(string assetPath)
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length)));
        }

        private static void AssertFreshCandidate(string assetPath)
        {
            Assert.That(CandidateExists(assetPath), Is.False, "GUID candidate unexpectedly existed before the test: " + assetPath);
        }

        private static bool CandidateExists(string assetPath)
        {
            string fullPath = FullAssetPath(assetPath);
            return File.Exists(fullPath) || File.Exists(fullPath + ".meta") ||
                AssetDatabase.LoadMainAssetAtPath(assetPath) != null;
        }

        private static void DeleteCreatedCandidate(string assetPath)
        {
            string fullPath = FullAssetPath(assetPath);
            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
                AssetDatabase.DeleteAsset(assetPath);
            else
            {
                if (File.Exists(fullPath)) File.Delete(fullPath);
                if (File.Exists(fullPath + ".meta")) File.Delete(fullPath + ".meta");
            }
        }
    }
}
