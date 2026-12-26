using System;
using System.Collections.Generic;
using System.IO;
using Dvoroviki.ChalkDuel;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.Arenas.ChalkDuel.Editor
{
    public static class ChalkDuelEvidenceCapture
    {
        public static void CaptureBatch()
        {
            string output = GetArgument("-dvChalkCaptureOutput");
            if (string.IsNullOrWhiteSpace(output))
                throw new InvalidOperationException("-dvChalkCaptureOutput is required.");
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string allowedRoot = Path.GetFullPath(Path.Combine(projectRoot, "..", "builds", "DV-T011-UI"));
            string resolvedOutput = Path.GetFullPath(output);
            if (!resolvedOutput.StartsWith(allowedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Capture output must stay under builds/DV-T011-UI.");
            if (Directory.Exists(resolvedOutput) || File.Exists(resolvedOutput))
                throw new InvalidOperationException("Fresh capture output is required: " + resolvedOutput);
            Directory.CreateDirectory(resolvedOutput);

            Scene scene = EditorSceneManager.OpenScene(ChalkDuelSceneBuilder.ScenePath, OpenSceneMode.Single);
            GameObject root = FindRoot(scene, "ChalkDuelTechnicalRoot");
            ChalkDuelPresenter presenter = root.GetComponent<ChalkDuelPresenter>();
            ChalkDuelTechnicalView view = root.GetComponent<ChalkDuelTechnicalView>();
            Camera camera = FindRoot(scene, "ChalkDuelTechnicalCamera").GetComponent<Camera>();
            var store = new CaptureSaveStore();
            presenter.ConfigureStore(store);
            presenter.InitializeNow();

            PlayPlayerMoveAndBot(presenter, 0, 0);
            Capture(camera, view, resolvedOutput, "01_tutorial_bot_390x844.png", 390, 844, new Rect(0f, 24f, 390f, 796f), 1f);

            presenter.StartMode(GameMode.Main);
            presenter.RunPendingBotNow();
            Capture(camera, view, resolvedOutput, "02_main_bot_1080x2280.png", 1080, 2280, new Rect(0f, 72f, 1080f, 2136f), 1f);

            presenter.StartMode(GameMode.Tutorial);
            PlayPlayerMoveAndBot(presenter, 0, 0);
            PlayPlayerMoveAndBot(presenter, 0, 1);
            PlayPlayerMoveAndBot(presenter, 1, 0);
            if (presenter.Host.Session.Game.Outcome == GameOutcome.InProgress)
                throw new InvalidOperationException("Terminal capture sequence did not finish the game.");
            Capture(camera, view, resolvedOutput, "03_outcome_390x844.png", 390, 844, new Rect(0f, 24f, 390f, 796f), 1f);

            presenter.StartMode(GameMode.Main);
            presenter.RunPendingBotNow();
            Capture(
                camera,
                view,
                resolvedOutput,
                "04_large_text_1080x2280.png",
                1080,
                2280,
                new Rect(0f, 72f, 1080f, 2136f),
                ChalkDuelLayout.LargeTextScale);
            Debug.Log("DV_CHALK capture count=4 output=" + resolvedOutput);
        }

        private static void PlayPlayerMoveAndBot(ChalkDuelPresenter presenter, int row, int column)
        {
            presenter.SelectCell(row, column);
            presenter.ConfirmSelection();
            presenter.RunPendingBotNow();
        }

        private static void Capture(
            Camera camera,
            ChalkDuelTechnicalView view,
            string directory,
            string fileName,
            int width,
            int height,
            Rect safeArea,
            float textScale)
        {
            view.ApplyLayoutForViewport(
                new Vector2(width, height),
                safeArea,
                textScale);
            Canvas.ForceUpdateCanvases();
            var renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = renderTexture;
                renderTexture.Create();
                camera.Render();
                RenderTexture.active = renderTexture;
                texture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
                texture.Apply(false, false);
                byte[] png = texture.EncodeToPNG();
                if (png == null || png.Length == 0) throw new InvalidOperationException("Unity produced an empty PNG.");
                string path = Path.Combine(directory, fileName);
                File.WriteAllBytes(path, png);
                Debug.Log(
                    "DV_CHALK capture file=" + fileName + " size=" + width + "x" + height +
                    " textScale=" + textScale.ToString("0.##") + " bytes=" + png.Length);
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                renderTexture.Release();
                UnityEngine.Object.DestroyImmediate(renderTexture);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject candidate in scene.GetRootGameObjects())
                if (candidate.name == name) return candidate;
            throw new InvalidOperationException("Scene root is missing: " + name);
        }

        private static string GetArgument(string name)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index < arguments.Length - 1; index++)
                if (string.Equals(arguments[index], name, StringComparison.Ordinal)) return arguments[index + 1];
            return string.Empty;
        }

        private sealed class CaptureSaveStore : IChalkDuelSaveStore
        {
            private string json;

            public bool TryRead(out string value)
            {
                value = json;
                return json != null;
            }

            public void Write(string value)
            {
                json = value;
            }

            public void Delete()
            {
                json = null;
            }
        }
    }
}
