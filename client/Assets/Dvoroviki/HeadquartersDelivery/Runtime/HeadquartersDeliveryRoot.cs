#nullable enable
using System;
using System.Collections;
using System.IO;
using Dvoroviki.Arenas.ChalkDuel;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.StoriesPuzzles.Client;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    /// <summary>An explicit Editor-only synthetic route; never a production account or walk.</summary>
    [DisallowMultipleComponent]
    public sealed class HeadquartersDeliveryRoot : MonoBehaviour
    {
        public const string ScenePath =
            "Assets/Dvoroviki/HeadquartersDelivery/Scenes/LocalRoute.unity";
        public const string SaveRootEnvironment = "DV_B1B3_LOCAL_SAVE_ROOT";
        public const string HeroSaveRootEnvironment = "DV_B1_HERO001_SAVE_ROOT";
        private const string SaveRelative = "builds/DV-B1B3-LOCAL-ROUTE/saves";
        private const string HeroSaveRelative = "builds/DV-B1-HERO001/saves";
        private const string HeroCorrectionSaveRelative =
            "builds/DV-B1-HERO001/correction01/primary/saves";

        [SerializeField] private HeadquartersB0View? view;
        [SerializeField] private TextAsset? baseline;
        [SerializeField] private Sprite? courtyardV4;
        [SerializeField] private bool heroScene;
        private string? saveRoot;
        private bool configured;

        public bool IsConfigured => configured;
        public string? SaveRoot => saveRoot;
        public HeadquartersB0View? View => view;
        public bool IsHeroScene => heroScene;

        public void MarkHeroScene()
        {
            if (Application.isPlaying || heroScene)
                throw new InvalidOperationException("A fresh Editor hero scene is required.");
            heroScene = true;
        }

        public void BindReferences(HeadquartersB0View target, TextAsset rulesAsset,
            Sprite courtyard)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Bind only in Editor scene construction.");
            if (target == null || target.gameObject != gameObject)
                throw new ArgumentException("The HQ view must share the delivery root.",nameof(target));
            view=target;baseline=rulesAsset ?? throw new ArgumentNullException(nameof(rulesAsset));
            courtyardV4=courtyard ?? throw new ArgumentNullException(nameof(courtyard));
        }

        private void Awake()
        {
            if (!Application.isPlaying) return;
            HeadquartersB0View? target=view ?? GetComponent<HeadquartersB0View>();
            if (target==null) { Debug.LogError("B1B3 local route has no HQ view."); return; }
            if (!Application.isEditor || view!=target || baseline==null || courtyardV4==null ||
                !HeadquartersB0Composition.TryBuildRules(baseline.bytes,
                    out var rules,out _))
            {
                target.ReportCompositionFailure(HeadquartersFailure.UnsupportedSchema,
                    "Внутренний маршрут недоступен. Проверенные данные не подключены.");
                return;
            }
            try
            {
                string root=heroScene ?
                    ResolveHeroSaveRoot(Environment.GetEnvironmentVariable(HeroSaveRootEnvironment)) :
                    ResolveOwnedSaveRoot(Environment.GetEnvironmentVariable(SaveRootEnvironment));
                Directory.CreateDirectory(root);
                VerifyNoReparse(root);
                saveRoot=root;
                SceneManager.sceneLoaded+=OnSceneLoaded;
                SceneManager.sceneUnloaded+=OnSceneUnloaded;
                target.SetCourtyardV4(courtyardV4!);
                target.ConfigureLocalDemo(rules!,new SystemUtcClock(),root);
                configured=target.IsComposed;
                if (!configured)
                {SceneManager.sceneLoaded-=OnSceneLoaded;
                    SceneManager.sceneUnloaded-=OnSceneUnloaded;}
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is ArgumentException || error is NotSupportedException)
            {
                SceneManager.sceneLoaded-=OnSceneLoaded;
                SceneManager.sceneUnloaded-=OnSceneUnloaded;
                target.ReportCompositionFailure(HeadquartersFailure.StoreFailure,
                    "Локальное сохранение маршрута недоступно. Действия заблокированы.");
            }
        }

        private void OnDestroy()
        {SceneManager.sceneLoaded-=OnSceneLoaded;
            SceneManager.sceneUnloaded-=OnSceneUnloaded;}

        private void OnSceneUnloaded(Scene scene)
        {
            if(scene.path!=StoriesPuzzlesDuelBridge.ChalkScenePath ||
                !configured || !gameObject.activeInHierarchy) return;
            StartCoroutine(RefreshHeroAfterReturn());
            GameObject? route=transform.Find("HeadquartersB0Canvas/Route1")?.gameObject;
            if(route!=null && route.activeInHierarchy && EventSystem.current!=null)
                EventSystem.current.SetSelectedGameObject(route);
        }

        private IEnumerator RefreshHeroAfterReturn()
        {
            // The bridge drops InDuel after its additive unload completes.
            yield return null;
            view?.RefreshHeroAfterRouteReturn();
        }

        private void OnSceneLoaded(Scene scene,LoadSceneMode mode)
        {
            if (scene.path!=StoriesPuzzlesDuelBridge.ChalkScenePath) return;
            try
            {
                if (saveRoot==null || view==null || !configured)
                    throw new InvalidOperationException("HQ route has no active owned save root.");
                GameObject? arena=null;
                foreach(GameObject root in scene.GetRootGameObjects())
                    if(root.name=="ChalkDuelTechnicalRoot")
                    {if(arena!=null) throw new InvalidOperationException("Duplicate technical duel root.");
                        arena=root;}
                if(arena==null) throw new InvalidOperationException("Technical duel root is missing.");
                ChalkDuelPresenter? presenter=arena.GetComponent<ChalkDuelPresenter>();
                if(presenter==null) throw new InvalidOperationException("Technical duel presenter is missing.");
                string slot=view.CurrentProfileSlot==SyntheticProfileSlot.A ? "A" : "B";
                presenter.ConfigureStore(new LocalChalkDuelSaveStore(saveRoot,slot,heroScene));
            }
            catch (Exception error)
            {
                foreach(GameObject root in scene.GetRootGameObjects()) root.SetActive(false);
                Debug.LogError("B1B3 local duel save binding failed closed: "+error.GetType().Name);
            }
        }

        public static string ResolveOwnedSaveRoot(string? requested)
            => ResolveSaveRoot(requested, SaveRelative);

        public static string ResolveHeroSaveRoot(string? requested)
        {
            if (string.IsNullOrWhiteSpace(requested))
                return ResolveSaveRoot(null, HeroSaveRelative);
            if (!Path.IsPathFullyQualified(requested))
                throw new ArgumentException("An absolute synthetic save root is required.");
            string candidate = Path.GetFullPath(requested);
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string correctionParent = Path.GetFullPath(Path.Combine(project,
                HeroCorrectionSaveRelative.Replace('/', Path.DirectorySeparatorChar)));
            return ResolveSaveRoot(candidate,
                candidate.StartsWith(correctionParent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) ?
                    HeroCorrectionSaveRelative : HeroSaveRelative);
        }

        private static string ResolveSaveRoot(string? requested, string relative)
        {
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string parent=Path.GetFullPath(Path.Combine(project,
                relative.Replace('/',Path.DirectorySeparatorChar)));
            string candidate=string.IsNullOrWhiteSpace(requested) ?
                Path.Combine(parent,"interactive") : requested;
            if (!Path.IsPathFullyQualified(candidate))
                throw new ArgumentException("An absolute synthetic save root is required.");
            candidate=Path.GetFullPath(candidate);
            if (!candidate.StartsWith(parent+Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Synthetic save root escaped the owned output.");
            VerifyNoReparse(candidate);
            return candidate;
        }

        private static void VerifyNoReparse(string path)
        {
            DirectoryInfo? cursor=new DirectoryInfo(path);
            while(cursor!=null)
            {
                if(cursor.Exists && (cursor.Attributes&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Synthetic save root has a reparse ancestor.");
                cursor=cursor.Parent;
            }
        }
    }
}
