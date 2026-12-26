#nullable enable
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dvoroviki.StoriesPuzzles.Client
{
    /// <summary>Fixed technical additive route; keeps the synthetic HQ instance and its profile alive.</summary>
    public sealed class StoriesPuzzlesDuelBridge : MonoBehaviour
    {
        public const string HeadquartersScenePath =
            "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        public const string ChalkScenePath =
            "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity";

        private GameObject? headquartersRoot;
        private Scene headquartersScene;
        private Scene duelScene;
        private Action<string>? failure;
        private Canvas? returnCanvas;
        private bool transitioning;
        private bool inDuel;

        public bool InDuel => inDuel;
        public bool Transitioning => transitioning;

        public void Enter(GameObject root, Action<string> onFailure)
        {
            if (transitioning || inDuel) return;
            headquartersRoot = root ?? throw new ArgumentNullException(nameof(root));
            failure = onFailure ?? throw new ArgumentNullException(nameof(onFailure));
            headquartersScene = root.scene;
            if (!headquartersScene.IsValid() || !headquartersScene.isLoaded ||
                !Application.CanStreamedLevelBeLoaded(ChalkScenePath))
            {
                failure("Техническая сцена Меловой дуэли недоступна.");
                return;
            }
            StartCoroutine(EnterRoutine());
        }

        public void ReturnToHeadquarters()
        {
            if (!inDuel || transitioning) return;
            StartCoroutine(ReturnRoutine());
        }

        private IEnumerator EnterRoutine()
        {
            transitioning = true;
            headquartersRoot!.SetActive(false);
            AsyncOperation? load = null;
            try { load = SceneManager.LoadSceneAsync(ChalkScenePath, LoadSceneMode.Additive); }
            catch (Exception error)
            { FailAndRestore("Не удалось открыть Меловую дуэль: " + error.GetType().Name); yield break; }
            if (load == null) { FailAndRestore("Не удалось начать переход к Меловой дуэли."); yield break; }
            while (!load.isDone) yield return null;
            duelScene = SceneManager.GetSceneByPath(ChalkScenePath);
            if (!duelScene.IsValid() || !duelScene.isLoaded || !SceneManager.SetActiveScene(duelScene))
            { FailAndRestore("Техническая сцена Меловой дуэли не открылась."); yield break; }
            // The composer's presenter return action owns confirmation and navigation.
            // Never overlay a second canvas/button over the arena's mode selector.
            inDuel = true;
            transitioning = false;
        }

        private IEnumerator ReturnRoutine()
        {
            transitioning = true;
            if (returnCanvas != null) returnCanvas.gameObject.SetActive(false);
            if (duelScene.IsValid() && duelScene.isLoaded)
                foreach (GameObject root in duelScene.GetRootGameObjects()) root.SetActive(false);
            headquartersRoot!.SetActive(true);
            if (headquartersScene.IsValid() && headquartersScene.isLoaded)
                SceneManager.SetActiveScene(headquartersScene);
            if (duelScene.IsValid() && duelScene.isLoaded)
            {
                AsyncOperation? unload = SceneManager.UnloadSceneAsync(duelScene);
                if (unload != null) while (!unload.isDone) yield return null;
            }
            inDuel = false;
            transitioning = false;
        }

        private void FailAndRestore(string message)
        {
            if (headquartersRoot != null) headquartersRoot.SetActive(true);
            if (headquartersScene.IsValid() && headquartersScene.isLoaded)
                SceneManager.SetActiveScene(headquartersScene);
            transitioning = false;
            inDuel = false;
            failure?.Invoke(message);
        }

        private void BuildReturnUi()
        {
            if (returnCanvas != null) return;
            var root = new GameObject("M3TechnicalReturnCanvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            returnCanvas = root.GetComponent<Canvas>();
            returnCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            returnCanvas.sortingOrder = 1000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(412f, 893f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            var buttonObject = new GameObject("ReturnToHQ", typeof(RectTransform),
                typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(root.transform, false);
            buttonObject.GetComponent<Image>().color = new Color(.02f, .18f, .28f, .98f);
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(8f, -Mathf.Max(8f, Screen.height - Screen.safeArea.yMax + 8f));
            rect.sizeDelta = new Vector2(132f, 56f);
            Button button = buttonObject.GetComponent<Button>();
            button.onClick.AddListener(ReturnToHeadquarters);
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) throw new InvalidOperationException("Unity UI font is missing.");
            var labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(buttonObject.transform, false);
            Text label = labelObject.GetComponent<Text>();
            label.font = font; label.fontSize = 18; label.text = "В штаб";
            label.alignment = TextAnchor.MiddleCenter; label.color = Color.white;
            label.raycastTarget = false;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero; labelRect.offsetMax = Vector2.zero;
        }
    }
}
