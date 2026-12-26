using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dvoroviki.Arenas.ChalkDuel.Editor
{
    public static class ChalkDuelSceneBuilder
    {
        public const string ScenePath = "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity";
        private const string GeneratedTestScenePrefix =
            "Assets/Dvoroviki/Arenas/ChalkDuel/Editor/Tests/";

        [MenuItem("Dvoroviki/Build Chalk Duel Technical Scene")]
        public static void BuildScene()
        {
            BuildSceneAtPath(ScenePath);
        }

        public static void BuildSceneAtPath(string scenePath)
        {
            scenePath = NormalizeOwnedScenePath(scenePath);
            string relativePath = scenePath.Substring("Assets/".Length).Replace('/', Path.DirectorySeparatorChar);
            string fullScenePath = Path.GetFullPath(Path.Combine(Application.dataPath, relativePath));
            string assetsRoot = Path.GetFullPath(Application.dataPath) + Path.DirectorySeparatorChar;
            if (!fullScenePath.StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Scene path must stay inside the project Assets directory.", nameof(scenePath));
            string fullDirectory = Path.GetDirectoryName(fullScenePath);
            if (string.IsNullOrWhiteSpace(fullDirectory))
                throw new InvalidOperationException("Unable to resolve Chalk Duel scene directory.");
            EnsureFreshTestTarget(scenePath, fullScenePath);
            EnsureNoForeignDirtyAssets(scenePath);
            EnsureTargetSceneIsClosed(scenePath);
            bool replaceDisposableScene = CanReplaceOnlyLoadedScene();
            Directory.CreateDirectory(fullDirectory);
            Scene previousActiveScene = SceneManager.GetActiveScene();
            Scene scene = default;
            try
            {
                scene = EditorSceneManager.NewScene(
                    NewSceneSetup.EmptyScene,
                    replaceDisposableScene ? NewSceneMode.Single : NewSceneMode.Additive);
                if (SceneManager.GetActiveScene().handle != scene.handle && !SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException("Unable to activate the isolated Chalk Duel scene.");

                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null) throw new InvalidOperationException("Unity legacy runtime font is unavailable.");

                var cameraObject = new GameObject("ChalkDuelTechnicalCamera", typeof(Camera));
                cameraObject.tag = "MainCamera";
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.025f, 0.045f, 0.08f, 1f);
                camera.orthographic = true;
                camera.orthographicSize = 5f;
                camera.transform.position = new Vector3(0f, 0f, -10f);

                var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                eventSystemObject.GetComponent<EventSystem>().sendNavigationEvents = true;

                var root = new GameObject(
                    "ChalkDuelTechnicalRoot",
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler),
                    typeof(GraphicRaycaster),
                    typeof(ChalkDuelTechnicalView),
                    typeof(ChalkDuelPresenter));
                Canvas canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                CanvasScaler scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(390f, 844f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0f;

                Image background = CreateImage("Background", root.transform, new Color(0.025f, 0.045f, 0.08f, 1f));
                Stretch(background.rectTransform);
                RectTransform safeArea = CreateRect("SafeArea", root.transform);
                Stretch(safeArea);
                GameObject gamePanel = CreatePanel("GamePanel", safeArea, Color.clear);
                CanvasGroup gameInteractionGroup = gamePanel.AddComponent<CanvasGroup>();
                Stretch((RectTransform)gamePanel.transform);

                Text title = CreateText("Title", gamePanel.transform, "INTERNAL / TECHNICAL —\nМеловая дуэль", font, 24, FontStyle.Bold);
                RectTransform modeRow = CreateRow("ModeRow", gamePanel.transform, 6f);
                Button tutorialButton = CreateButton("TutorialMode", modeRow, "Обучение 3×3 —\nтри в ряд", font, new Color(0.12f, 0.42f, 0.68f, 1f));
                Button mainButton = CreateButton("MainMode", modeRow, "Основной 5×5 —\nчетыре в ряд", font, new Color(0.28f, 0.34f, 0.50f, 1f));
                Text status = CreateText("Status", gamePanel.transform, string.Empty, font, 18, FontStyle.Bold);

                GameObject reactionPanelObject = CreatePanel("ReactionPanel", gamePanel.transform, new Color(0.08f, 0.13f, 0.22f, 0.96f));
                RectTransform reactionPanel = (RectTransform)reactionPanelObject.transform;
                Text training = CreateText("Training", reactionPanel, "Тренировка с ботом", font, 18, FontStyle.Bold);
                SetAnchors(training.rectTransform, new Vector2(0f, 0.5f), Vector2.one, Vector2.zero, Vector2.zero);
                Text reaction = CreateText("Reaction", reactionPanel, "TECH HERO CUE: Welcome", font, 18, FontStyle.Normal);
                SetAnchors(reaction.rectTransform, Vector2.zero, new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);

                RectTransform gridRoot = CreateRect("Grid", gamePanel.transform);
                GridLayoutGroup gridLayout = gridRoot.gameObject.AddComponent<GridLayoutGroup>();
                gridLayout.startCorner = GridLayoutGroup.Corner.UpperLeft;
                gridLayout.startAxis = GridLayoutGroup.Axis.Horizontal;
                gridLayout.childAlignment = TextAnchor.UpperLeft;
                gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                gridLayout.constraintCount = 3;
                gridLayout.spacing = new Vector2(ChalkDuelLayout.CellSpacing, ChalkDuelLayout.CellSpacing);

                RectTransform templates = CreateRect("Templates", root.transform);
                templates.gameObject.SetActive(false);
                Button templateButton = CreateButton("CellTemplate", templates, string.Empty, font, new Color(0.12f, 0.18f, 0.28f, 1f));
                Outline templateOutline = templateButton.gameObject.AddComponent<Outline>();
                templateOutline.enabled = false;
                ChalkDuelCellView cellTemplate = templateButton.gameObject.AddComponent<ChalkDuelCellView>();
                Text templateLabel = templateButton.GetComponentInChildren<Text>(true);
                cellTemplate.ConfigureReferences(templateButton, templateLabel, templateButton.GetComponent<Image>(), templateOutline);
                ((RectTransform)templateButton.transform).sizeDelta = new Vector2(48f, 48f);

                Text selection = CreateText("Selection", gamePanel.transform, "Клетка не выбрана", font, 18, FontStyle.Normal);
                Button confirm = CreateButton("Confirm", gamePanel.transform, "Подтвердить", font, new Color(0.08f, 0.58f, 0.42f, 1f));
                Text confirmText = confirm.GetComponentInChildren<Text>(true);
                Text feedback = CreateText("Feedback", gamePanel.transform, "Выберите клетку и подтвердите ход.", font, 18, FontStyle.Normal);

                GameObject resultPanel = CreatePanel("ResultPanel", gamePanel.transform, new Color(0.16f, 0.32f, 0.22f, 1f));
                Text result = CreateText("Result", resultPanel.transform, string.Empty, font, 18, FontStyle.Bold);
                Stretch(result.rectTransform);
                resultPanel.SetActive(false);

                RectTransform bottomControls = CreateRow("BottomControls", gamePanel.transform, 6f);
                Button explanationButton = CreateButton("RepeatExplanation", bottomControls, "Повторить\nобъяснение", font, new Color(0.22f, 0.30f, 0.46f, 1f));
                Button repeatButton = CreateButton("Repeat", bottomControls, "Ещё раз", font, new Color(0.18f, 0.48f, 0.30f, 1f));
                Button exitButton = CreateButton("Exit", bottomControls, "Выйти", font, new Color(0.48f, 0.24f, 0.24f, 1f));
                repeatButton.gameObject.SetActive(false);

                GameObject exitConfirmPanel = CreatePanel("ExitConfirmPanel", safeArea, new Color(0.01f, 0.02f, 0.04f, 0.82f));
                Stretch((RectTransform)exitConfirmPanel.transform);
                GameObject exitDialog = CreatePanel("ExitDialog", exitConfirmPanel.transform, new Color(0.08f, 0.10f, 0.16f, 1f));
                RectTransform exitRect = (RectTransform)exitDialog.transform;
                exitRect.anchorMin = exitRect.anchorMax = new Vector2(0.5f, 0.5f);
                exitRect.pivot = new Vector2(0.5f, 0.5f);
                exitRect.sizeDelta = new Vector2(350f, 220f);
                Text exitPrompt = CreateText("ExitPrompt", exitDialog.transform, "Партия не завершена. Выйти в техническое начальное состояние?", font, 18, FontStyle.Bold);
                SetAnchors(exitPrompt.rectTransform, new Vector2(0.05f, 0.42f), new Vector2(0.95f, 0.93f), Vector2.zero, Vector2.zero);
                RectTransform exitButtons = CreateRow("ExitButtons", exitDialog.transform, 8f);
                SetAnchors(exitButtons, new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.35f), Vector2.zero, Vector2.zero);
                Button confirmExit = CreateButton("ConfirmExit", exitButtons, "Выйти из партии", font, new Color(0.56f, 0.24f, 0.24f, 1f));
                Button cancelExit = CreateButton("CancelExit", exitButtons, "Отмена", font, new Color(0.24f, 0.38f, 0.58f, 1f));
                exitConfirmPanel.SetActive(false);

                GameObject blockedSavePanel = CreatePanel("BlockedSavePanel", safeArea, new Color(0.01f, 0.02f, 0.04f, 0.96f));
                Stretch((RectTransform)blockedSavePanel.transform);
                Text blockedSaveText = CreateText(
                    "BlockedSaveText",
                    blockedSavePanel.transform,
                    "Сохранение недоступно.",
                    font,
                    18,
                    FontStyle.Bold);
                SetAnchors(blockedSaveText.rectTransform, new Vector2(0.08f, 0.48f), new Vector2(0.92f, 0.78f), Vector2.zero, Vector2.zero);
                Button resetSaveButton = CreateButton(
                    "ResetSave",
                    blockedSavePanel.transform,
                    "Начать заново",
                    font,
                    new Color(0.12f, 0.46f, 0.70f, 1f));
                SetAnchors((RectTransform)resetSaveButton.transform, new Vector2(0.08f, 0.30f), new Vector2(0.92f, 0.42f), Vector2.zero, Vector2.zero);
                blockedSavePanel.SetActive(false);

                GameObject technicalStartPanel = CreatePanel("TechnicalStartPanel", safeArea, new Color(0.025f, 0.045f, 0.08f, 1f));
                Stretch((RectTransform)technicalStartPanel.transform);
                Text technicalStart = CreateText(
                    "TechnicalStartText",
                    technicalStartPanel.transform,
                    "Техническое начальное состояние\nИгровой штаб ещё не подключён.",
                    font,
                    18,
                    FontStyle.Bold);
                SetAnchors(technicalStart.rectTransform, new Vector2(0.08f, 0.46f), new Vector2(0.92f, 0.78f), Vector2.zero, Vector2.zero);
                Button continueButton = CreateButton("ContinueTechnical", technicalStartPanel.transform, "Вернуться к дуэли", font, new Color(0.12f, 0.46f, 0.70f, 1f));
                SetAnchors((RectTransform)continueButton.transform, new Vector2(0.08f, 0.28f), new Vector2(0.92f, 0.38f), Vector2.zero, Vector2.zero);
                technicalStartPanel.SetActive(false);

                ChalkDuelTechnicalView view = root.GetComponent<ChalkDuelTechnicalView>();
                SerializedObject viewObject = new SerializedObject(view);
                SetReference(viewObject, "safeAreaRoot", safeArea);
                SetReference(viewObject, "gamePanel", gamePanel);
                SetReference(viewObject, "gameInteractionGroup", gameInteractionGroup);
                SetReference(viewObject, "titleText", title);
                SetReference(viewObject, "modeRow", modeRow);
                SetReference(viewObject, "tutorialModeButton", tutorialButton);
                SetReference(viewObject, "mainModeButton", mainButton);
                SetReference(viewObject, "trainingText", training);
                SetReference(viewObject, "statusText", status);
                SetReference(viewObject, "reactionPanel", reactionPanel);
                SetReference(viewObject, "reactionText", reaction);
                SetReference(viewObject, "gridRoot", gridRoot);
                SetReference(viewObject, "gridLayout", gridLayout);
                SetReference(viewObject, "cellTemplate", cellTemplate);
                SetReference(viewObject, "selectionText", selection);
                SetReference(viewObject, "confirmButton", confirm);
                SetReference(viewObject, "confirmButtonText", confirmText);
                SetReference(viewObject, "feedbackText", feedback);
                SetReference(viewObject, "resultPanel", resultPanel);
                SetReference(viewObject, "resultText", result);
                SetReference(viewObject, "bottomControls", bottomControls);
                SetReference(viewObject, "repeatExplanationButton", explanationButton);
                SetReference(viewObject, "repeatButton", repeatButton);
                SetReference(viewObject, "exitButton", exitButton);
                SetReference(viewObject, "exitConfirmPanel", exitConfirmPanel);
                SetReference(viewObject, "confirmExitButton", confirmExit);
                SetReference(viewObject, "cancelExitButton", cancelExit);
                SetReference(viewObject, "blockedSavePanel", blockedSavePanel);
                SetReference(viewObject, "blockedSaveText", blockedSaveText);
                SetReference(viewObject, "resetSaveButton", resetSaveButton);
                SetReference(viewObject, "technicalStartPanel", technicalStartPanel);
                SetReference(viewObject, "technicalStartText", technicalStart);
                SetReference(viewObject, "continueButton", continueButton);
                viewObject.ApplyModifiedPropertiesWithoutUndo();

                ChalkDuelPresenter presenter = root.GetComponent<ChalkDuelPresenter>();
                SerializedObject presenterObject = new SerializedObject(presenter);
                SetReference(presenterObject, "view", view);
                presenterObject.FindProperty("botDelayFrames").intValue = 1;
                presenterObject.ApplyModifiedPropertiesWithoutUndo();

                EditorUtility.SetDirty(cellTemplate);
                EditorUtility.SetDirty(view);
                EditorUtility.SetDirty(presenter);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                    throw new InvalidOperationException("Unable to save Chalk Duel technical scene.");
                Debug.Log("DV_CHALK scene=technical state=ready path=" + scenePath);
            }
            finally
            {
                if (!replaceDisposableScene)
                {
                    if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
                        SceneManager.SetActiveScene(previousActiveScene);
                    if (scene.IsValid() && scene.isLoaded)
                        EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        public static void BuildSceneBatch()
        {
            try
            {
                if (!Application.isBatchMode)
                    throw new InvalidOperationException("BuildSceneBatch is only available in Unity batch mode.");
                BuildSceneAtPath(ScenePath);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                throw;
            }
        }

        private static bool CanReplaceOnlyLoadedScene()
        {
            bool disposable = SceneManager.sceneCount == 1;
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene loaded = SceneManager.GetSceneAt(index);
                if (!string.IsNullOrEmpty(loaded.path)) continue;
                bool emptyCleanOnlyScene = disposable && !loaded.isDirty && loaded.GetRootGameObjects().Length == 0;
                if (emptyCleanOnlyScene) return true;
                throw new InvalidOperationException(
                    "Chalk Duel scene generation was not started because an untitled scene is open. " +
                    "Save or close that scene first; the builder will not replace it.");
            }
            return false;
        }

        private static string NormalizeOwnedScenePath(string scenePath)
        {
            if (string.IsNullOrWhiteSpace(scenePath))
                throw new ArgumentException("Scene path is required.", nameof(scenePath));
            string normalized = scenePath.Replace('\\', '/');
            if (!normalized.StartsWith("Assets/", StringComparison.Ordinal))
                throw new ArgumentException("Scene path must be Assets-relative.", nameof(scenePath));
            string assetsDirectory = Path.GetFullPath(Application.dataPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullPath = Path.GetFullPath(Path.Combine(
                assetsDirectory,
                normalized.Substring("Assets/".Length).Replace('/', Path.DirectorySeparatorChar)));
            string assetsPrefix = assetsDirectory + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(assetsPrefix, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Scene path must stay inside the project Assets directory.", nameof(scenePath));
            string canonical = "Assets/" + fullPath.Substring(assetsPrefix.Length)
                .Replace(Path.DirectorySeparatorChar, '/');
            if (!string.Equals(normalized, canonical, StringComparison.Ordinal))
                throw new ArgumentException("Scene path must use its canonical Assets form.", nameof(scenePath));

            if (string.Equals(canonical, ScenePath, StringComparison.Ordinal)) return canonical;
            if (canonical.StartsWith(GeneratedTestScenePrefix, StringComparison.Ordinal))
            {
                string fileName = canonical.Substring(GeneratedTestScenePrefix.Length);
                if (fileName.Length > ".generated.unity".Length &&
                    fileName.EndsWith(".generated.unity", StringComparison.Ordinal) &&
                    fileName.IndexOfAny(new[] { '/', '\\' }) < 0)
                    return canonical;
            }
            throw new ArgumentException(
                "Scene builder may write only its production scene or an owned generated Editor test scene.",
                nameof(scenePath));
        }

        private static void EnsureFreshTestTarget(string scenePath, string fullScenePath)
        {
            if (string.Equals(scenePath, ScenePath, StringComparison.Ordinal)) return;
            if (File.Exists(fullScenePath) || File.Exists(fullScenePath + ".meta") ||
                AssetDatabase.LoadMainAssetAtPath(scenePath) != null)
                throw new InvalidOperationException("Generated Editor test scene target must be fresh: " + scenePath);
        }

        private static void EnsureTargetSceneIsClosed(string scenePath)
        {
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene loaded = SceneManager.GetSceneAt(index);
                if (string.Equals(loaded.path, scenePath, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        "Close the existing Chalk Duel target scene before rebuilding it: " + scenePath);
            }
        }

        private static void EnsureNoForeignDirtyAssets(string scenePath)
        {
            var dirtyPaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnityEngine.Object candidate in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (candidate == null || !EditorUtility.IsPersistent(candidate) || !EditorUtility.IsDirty(candidate))
                    continue;
                string assetPath = AssetDatabase.GetAssetPath(candidate);
                if (string.IsNullOrEmpty(assetPath) ||
                    !assetPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                    string.Equals(assetPath, scenePath, StringComparison.OrdinalIgnoreCase) ||
                    candidate is SceneAsset)
                    continue;
                dirtyPaths.Add(assetPath);
            }
            if (dirtyPaths.Count == 0) return;
            throw new InvalidOperationException(
                "Save or revert dirty assets before building the Chalk Duel scene: " +
                string.Join(", ", dirtyPaths));
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static GameObject CreatePanel(string name, Transform parent, Color color)
        {
            Image image = CreateImage(name, parent, color);
            image.raycastTarget = color.a > 0f;
            return image.gameObject;
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            gameObject.transform.SetParent(parent, false);
            Image image = gameObject.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private static Text CreateText(string name, Transform parent, string value, Font font, int size, FontStyle style)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            gameObject.transform.SetParent(parent, false);
            Text text = gameObject.GetComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private static Button CreateButton(string name, Transform parent, string label, Font font, Color color)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            gameObject.transform.SetParent(parent, false);
            Image image = gameObject.GetComponent<Image>();
            image.color = color;
            Button button = gameObject.GetComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.92f, 0.96f, 1f, 1f);
            colors.pressedColor = new Color(0.78f, 0.86f, 0.94f, 1f);
            colors.disabledColor = new Color(0.46f, 0.50f, 0.58f, 0.72f);
            button.colors = colors;
            Text text = CreateText("Label", gameObject.transform, label, font, 18, FontStyle.Bold);
            Stretch(text.rectTransform);
            return button;
        }

        private static RectTransform CreateRow(string name, Transform parent, float spacing)
        {
            RectTransform rect = CreateRect(name, parent);
            HorizontalLayoutGroup layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            SetAnchors(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        private static void SetAnchors(
            RectTransform rect,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void SetReference(SerializedObject serializedObject, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property == null) throw new InvalidOperationException("Missing serialized property: " + propertyName);
            property.objectReferenceValue = value;
        }
    }
}
