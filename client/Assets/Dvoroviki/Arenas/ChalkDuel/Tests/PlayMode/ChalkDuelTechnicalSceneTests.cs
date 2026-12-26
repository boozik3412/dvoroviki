using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Dvoroviki.ChalkDuel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.Arenas.ChalkDuel.Tests.PlayMode
{
    public sealed class ChalkDuelTechnicalSceneTests
    {
        private const string ScenePath = "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity";
        private MemorySaveStore store;
        private Scene loadedScene;
        private GameObject root;
        private ChalkDuelTechnicalView view;
        private ChalkDuelPresenter presenter;
        private UnityAction<Scene, LoadSceneMode> sceneLoadedHandler;

        [UnitySetUp]
        public IEnumerator LoadTechnicalScene()
        {
            store = new MemorySaveStore();
            yield return LoadSceneWithStore();
        }

        [UnityTearDown]
        public IEnumerator UnloadTechnicalScene()
        {
            if (sceneLoadedHandler != null)
            {
                SceneManager.sceneLoaded -= sceneLoadedHandler;
                sceneLoadedHandler = null;
            }
            if (loadedScene.IsValid() && loadedScene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(loadedScene);
                if (unload != null) yield return unload;
            }
            root = null;
            view = null;
            presenter = null;
        }

        [Test]
        public void SceneHasTechnicalLabelsTutorialCellsAndNoBuildSettingsEntry()
        {
            Assert.That(root.name, Is.EqualTo("ChalkDuelTechnicalRoot"));
            Assert.That(NormalizeLabel(view.TitleText.text), Is.EqualTo("INTERNAL / TECHNICAL — Меловая дуэль"));
            Assert.That(view.TrainingText.text, Is.EqualTo("Тренировка с ботом"));
            Assert.That(ButtonText(view.TutorialModeButton), Is.EqualTo("Обучение 3×3 — три в ряд"));
            Assert.That(ButtonText(view.MainModeButton), Is.EqualTo("Основной 5×5 — четыре в ряд"));
            Assert.That(view.Cells.Count, Is.EqualTo(9));
            Assert.That(view.Cells.All(cell => cell.TouchSize >= ChalkDuelLayout.MinimumTouchSize), Is.True);
            Assert.That(view.ConfirmButton.interactable, Is.False);
            Assert.That(view.StatusText.text, Does.Contain("Знак игрока: X"));
            Assert.That(view.ReactionText.text, Does.Contain("Welcome"));
            AssertTextFits(view.TitleText);
            AssertTextFits(view.StatusText);
            Assert.That(SceneUtility.GetBuildIndexByScenePath(ScenePath), Is.EqualTo(-1));
        }

        [Test]
        public void MainModeAndLargeTextFitBothRequiredPortraitViewports()
        {
            view.MainModeButton.onClick.Invoke();
            Assert.That(view.Cells.Count, Is.EqualTo(25));

            ChalkDuelLayoutMetrics compact = view.ApplyLayoutForViewport(
                new Vector2(390f, 844f),
                new Rect(0f, 24f, 390f, 796f),
                ChalkDuelLayout.LargeTextScale);
            AssertLayout(compact);
            Assert.That(view.MinimumRenderedFontSize, Is.GreaterThanOrEqualTo(27));
            Assert.That(view.Cells.All(cell => cell.TouchSize >= 48f), Is.True);

            ChalkDuelLayoutMetrics tall = view.ApplyLayoutForViewport(
                new Vector2(1080f, 2280f),
                new Rect(0f, 72f, 1080f, 2136f),
                ChalkDuelLayout.LargeTextScale);
            AssertLayout(tall);
            Assert.That(view.MinimumRenderedFontSize, Is.GreaterThanOrEqualTo(27));
            Assert.That(view.Cells.All(cell => cell.TouchSize >= 48f), Is.True);
        }

        [Test]
        public void LargeTextKeepsRequiredLabelsInsideTheirRects()
        {
            view.MainModeButton.onClick.Invoke();
            view.ApplyLayoutForViewport(
                new Vector2(1080f, 2280f),
                new Rect(0f, 72f, 1080f, 2136f),
                ChalkDuelLayout.LargeTextScale);
            Canvas.ForceUpdateCanvases();

            AssertTextFits(view.TitleText);
            Assert.That(
                view.TitleText.cachedTextGenerator.lineCount,
                Is.EqualTo(2),
                "The large-text title must render both its technical label and arena name.");
            AssertTextFits(ButtonLabel(view.TutorialModeButton));
            AssertTextFits(ButtonLabel(view.MainModeButton));
            AssertTextFits(view.TrainingText);
            AssertTextFits(view.ReactionText);
            AssertTextFits(view.StatusText);
            AssertTextFits(view.SelectionText);
            AssertTextFits(ButtonLabel(view.ConfirmButton));
            AssertTextFits(view.FeedbackText);
            AssertTextFits(ButtonLabel(view.RepeatExplanationButton));
            AssertTextFits(ButtonLabel(view.ExitButton));
        }

        [UnityTest]
        public IEnumerator SelectionMovesWithoutHistoryAndConfirmRunsOneBot()
        {
            view.GetCell(0, 0).Button.onClick.Invoke();
            Assert.That(presenter.Host.Session.Game.History.Count, Is.Zero);
            Assert.That(presenter.Host.Session.SelectedCell.Value.Row, Is.Zero);
            Assert.That(presenter.Host.Session.SelectedCell.Value.Column, Is.Zero);

            view.GetCell(0, 1).Button.onClick.Invoke();
            Assert.That(presenter.Host.Session.Game.History.Count, Is.Zero);
            Assert.That(presenter.Host.Session.SelectedCell.Value.Column, Is.EqualTo(1));
            Assert.That(view.SelectionText.text, Does.Contain("0,1"));
            Assert.That(view.ConfirmButton.interactable, Is.True);

            view.ConfirmButton.onClick.Invoke();
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(1));
            Assert.That(presenter.BotScheduled, Is.True);
            presenter.SelectCell(1, 0);
            Assert.That(view.FeedbackText.text, Does.Contain("ход бота"));
            yield return null;
            yield return null;
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(2));
            Assert.That(presenter.BotScheduled, Is.False);

            presenter.ConfirmSelection();
            yield return null;
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator InvalidInputAndSaveFailureKeepTheVisibleBoardConsistent()
        {
            presenter.SelectCell(0, 1);
            presenter.ConfirmSelection();
            presenter.RunPendingBotNow();
            int beforeInvalid = presenter.Host.Session.Game.History.Count;

            presenter.SelectCell(0, 1);
            Assert.That(view.FeedbackText.text, Does.Contain("занята"));
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(beforeInvalid));

            ChalkDuelCellView empty = FirstEmptyCell();
            presenter.SelectCell(empty.Row, empty.Column);
            store.ThrowOnWrite = true;
            LogAssert.Expect(LogType.Error, "DV_CHALK save stage=confirm error=IOException");
            presenter.ConfirmSelection();
            Assert.That(view.FeedbackText.text, Does.Contain("Итог хода неизвестен"));
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(beforeInvalid));
            Assert.That(empty.Label.text, Is.Empty);
            Assert.That(presenter.Host.CanPlay,Is.False);
            Assert.That(view.GameInteractionEnabled,Is.False);

            store.ThrowOnWrite = false;
            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay,Is.True);
            presenter.ConfirmSelection();
            yield return null;
            yield return null;
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(beforeInvalid + 2));
        }

        [Test]
        public void TerminalStateShowsCanonicalWinningLineAndRepeatAlternatesStarter()
        {
            PlayPlayerMoveAndBot(0, 0);
            PlayPlayerMoveAndBot(0, 1);
            PlayPlayerMoveAndBot(1, 0);

            Assert.That(presenter.Host.Session.Game.Outcome, Is.EqualTo(GameOutcome.OWins));
            Assert.That(presenter.Host.Session.Reaction, Is.EqualTo(HeroReactionCue.Encourage));
            Assert.That(view.ResultPanel.activeSelf, Is.True);
            Assert.That(view.StatusText.text, Does.Contain("Ход: итог"));
            Assert.That(view.ResultPanel.GetComponent<Image>().color.a, Is.EqualTo(1f));
            Assert.That(view.ResultText.text, Is.EqualTo("Поражение"));
            Assert.That(view.WinningCellCount, Is.EqualTo(3));
            Assert.That(view.WinningCellCount, Is.EqualTo(presenter.Host.Session.Game.WinningLine.Count));
            Assert.That(view.ReactionText.text, Does.Contain("Encourage"));
            Assert.That(view.RepeatButton.gameObject.activeSelf, Is.True);

            view.ApplyLayoutForViewport(
                new Vector2(1080f, 2280f),
                new Rect(0f, 72f, 1080f, 2136f),
                ChalkDuelLayout.LargeTextScale);
            view.RepeatExplanationButton.onClick.Invoke();
            Assert.That(view.FeedbackText.text, Does.Contain("Клетка"));
            Assert.That(view.ResultPanel.activeSelf, Is.False, "Result overlay hides the requested explanation.");
            Assert.That(view.FeedbackText.gameObject.activeInHierarchy, Is.True);
            AssertTextFits(view.FeedbackText);

            store.ThrowOnWrite = true;
            LogAssert.Expect(LogType.Error, "DV_CHALK save stage=new-round error=IOException");
            view.RepeatButton.onClick.Invoke();
            Assert.That(view.FeedbackText.text, Does.Contain("Итог хода неизвестен"));
            Assert.That(view.ResultPanel.activeSelf, Is.False, "Result overlay hides the repeat-save error.");
            Assert.That(presenter.Host.Session.Game.Outcome, Is.EqualTo(GameOutcome.OWins));
            AssertTextFits(view.FeedbackText);

            store.ThrowOnWrite = false;
            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay,Is.True);
            view.RepeatButton.onClick.Invoke();
            Assert.That(presenter.Host.Session.RoundIndex, Is.EqualTo(1));
            Assert.That(presenter.Host.Session.PlayerMark, Is.EqualTo(Mark.O));
            Assert.That(presenter.Host.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            presenter.RunPendingBotNow();
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(1));
        }

        [Test]
        public void ResultCopyCoversWinLossAndDraw()
        {
            Assert.That(ChalkDuelTechnicalView.ResultTextFor(GameOutcome.XWins, Mark.X), Is.EqualTo("Победа"));
            Assert.That(ChalkDuelTechnicalView.ResultTextFor(GameOutcome.OWins, Mark.X), Is.EqualTo("Поражение"));
            Assert.That(ChalkDuelTechnicalView.ResultTextFor(GameOutcome.Draw, Mark.X), Is.EqualTo("Ничья"));
        }

        [UnityTest]
        public IEnumerator ExitRequiresConfirmationAndReturnsToTechnicalStart()
        {
            PlayPlayerMoveAndBot(0, 0);
            Assert.That(presenter.Host.Session.Game.Outcome, Is.EqualTo(GameOutcome.InProgress));
            Assert.That(view.GameInteractionEnabled, Is.True);
            Assert.That(RaycastAt(view.TutorialModeButton).Any(hit => IsUnder(hit.gameObject, view.GamePanel)), Is.True);

            view.ExitButton.onClick.Invoke();
            yield return null;
            Assert.That(view.ExitConfirmPanel.activeSelf, Is.True);
            Assert.That(view.TechnicalStartPanel.activeSelf, Is.False);
            Assert.That(view.GameInteractionEnabled, Is.False);
            Assert.That(view.ExitConfirmPanel.GetComponent<Image>().raycastTarget, Is.True);
            RectTransform exitOverlay = (RectTransform)view.ExitConfirmPanel.transform;
            Vector2 blockedPoint = ScreenPointAt(view.TutorialModeButton);
            Assert.That(
                RectTransformUtility.RectangleContainsScreenPoint(exitOverlay, blockedPoint, root.GetComponent<Canvas>().worldCamera),
                Is.True,
                "Exit overlay does not cover the game control point. Rect=" + exitOverlay.rect + " point=" + blockedPoint);
            List<RaycastResult> blockedHits = RaycastAt(view.TutorialModeButton);
            Assert.That(
                blockedHits.Any(hit => IsUnder(hit.gameObject, view.GamePanel)),
                Is.False,
                "The exit modal must block the game's actual raycast path.");
            Assert.That(
                blockedHits.Any(hit => IsUnder(hit.gameObject, view.ExitConfirmPanel)),
                Is.True,
                "The full-screen exit overlay must intercept input outside the dialog card. Hits: " +
                string.Join(", ", blockedHits.Select(hit => hit.gameObject.name)));
            view.CancelExitButton.onClick.Invoke();
            yield return null;
            Assert.That(view.ExitConfirmPanel.activeSelf, Is.False);
            Assert.That(view.GameInteractionEnabled, Is.True);
            Assert.That(RaycastAt(view.TutorialModeButton).Any(hit => IsUnder(hit.gameObject, view.GamePanel)), Is.True);

            view.ExitButton.onClick.Invoke();
            view.ConfirmExitButton.onClick.Invoke();
            Assert.That(view.GamePanel.activeSelf, Is.False);
            Assert.That(view.TechnicalStartPanel.activeSelf, Is.True);
            Assert.That(view.TechnicalStartText.text, Does.Contain("Техническое начальное состояние"));

            view.ContinueButton.onClick.Invoke();
            Assert.That(view.GamePanel.activeSelf, Is.True);
            Assert.That(view.TechnicalStartPanel.activeSelf, Is.False);
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator BlockedSavesRequireExplicitResetAndKeepFailuresVisible()
        {
            store.Seed("{broken-save");
            yield return ReloadSceneWithSameStore();
            AssertBlockedSave(TrainingHostStatus.CorruptSave, "повреждено");

            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay, Is.True);
            Assert.That(presenter.Host.Status, Is.EqualTo(TrainingHostStatus.Ready));
            Assert.That(view.BlockedSavePanel.activeSelf, Is.False);
            Assert.That(view.GameInteractionEnabled, Is.True);
            Assert.That(store.SuccessfulWrites, Is.EqualTo(1));

            string unsupported = ChalkDuelSaveCodec.Encode(ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0))
                .Replace("\"schema_version\":1", "\"schema_version\":2");
            store.Seed(unsupported);
            yield return ReloadSceneWithSameStore();
            AssertBlockedSave(TrainingHostStatus.UnsupportedVersion, "не поддерживается");

            store.ThrowOnWrite = true;
            LogAssert.Expect(LogType.Error, "DV_CHALK save stage=reset error=IOException");
            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay, Is.False);
            Assert.That(view.BlockedSavePanel.activeSelf, Is.True);
            Assert.That(view.BlockedSaveText.text, Does.Contain("Не удалось начать заново"));
            Assert.That(view.ResetSaveButton.IsInteractable(), Is.True);
            Assert.That(view.GameInteractionEnabled, Is.False);

            store.ThrowOnWrite = false;
            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay, Is.True);
            Assert.That(view.BlockedSavePanel.activeSelf, Is.False);
            Assert.That(view.GameInteractionEnabled, Is.True);
        }

        [UnityTest]
        public IEnumerator StartupReadFailureCanRetryWithoutDeletingSavedRound()
        {
            ChalkDuelTrainingSession pending = ChalkDuelTrainingSession.Create(GameMode.Main, 1);
            store.Seed(ChalkDuelSaveCodec.Encode(pending));
            string originalSave = store.Json;
            store.ThrowOnRead = true;
            LogAssert.Expect(LogType.Error, "DV_CHALK save stage=start error=IOException");

            yield return ReloadSceneWithSameStore(false);

            Assert.That(presenter.IsInitialized, Is.False);
            Assert.That(presenter.Host, Is.Null);
            Assert.That(view.BlockedSavePanel.activeSelf, Is.True);
            Assert.That(ButtonText(view.ResetSaveButton), Is.EqualTo("Повторить запуск"));
            Assert.That(view.ResetSaveButton.IsInteractable(), Is.True);
            Assert.That(view.GameInteractionEnabled, Is.False);
            Assert.That(store.Json, Is.EqualTo(originalSave));
            Assert.That(store.DeleteCount, Is.Zero);
            Assert.That(store.SuccessfulWrites, Is.Zero);

            store.ThrowOnRead = false;
            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.IsInitialized, Is.True);
            Assert.That(presenter.Host.CanPlay, Is.True);
            Assert.That(presenter.Host.Session.Mode, Is.EqualTo(GameMode.Main));
            Assert.That(presenter.Host.Session.RoundIndex, Is.EqualTo(1));
            Assert.That(presenter.Host.Session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            Assert.That(view.BlockedSavePanel.activeSelf, Is.False);
            Assert.That(store.Json, Is.EqualTo(originalSave));
            Assert.That(store.DeleteCount, Is.Zero);
            Assert.That(store.SuccessfulWrites, Is.Zero);
        }

        [UnityTest]
        public IEnumerator PostPromotionFaultBlocksUiUntilRetryAndReopenKeepsOnePlayerMove()
        {
            view.GetCell(0,0).Button.onClick.Invoke();
            store.ThrowAfterWriteOnce=true;
            LogAssert.Expect(LogType.Error,"DV_CHALK save stage=confirm error=IOException");
            view.ConfirmButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay,Is.False);
            Assert.That(presenter.Host.ReconciliationRequired,Is.True);
            Assert.That(presenter.Host.Session.Game.History.Count,Is.Zero);
            Assert.That(view.BlockedSavePanel.activeSelf,Is.True);
            Assert.That(view.GameInteractionEnabled,Is.False);
            Assert.That(ButtonText(view.ResetSaveButton),Is.EqualTo("Проверить сохранение"));
            string committed=store.Json;
            Assert.That(ChalkDuelSaveCodec.Decode(committed).Session.Game.History.Count,Is.EqualTo(1));
            presenter.SelectCell(0,1);
            presenter.ConfirmSelection();
            Assert.That(store.Json,Is.EqualTo(committed));
            Assert.That(presenter.Host.Session.Game.History.Count,Is.Zero);
            store.ThrowOnReadOnce=true;
            LogAssert.Expect(LogType.Error,"DV_CHALK save stage=reconcile error=IOException");
            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay,Is.False);
            view.ResetSaveButton.onClick.Invoke();
            Assert.That(presenter.Host.CanPlay,Is.True);
            Assert.That(presenter.Host.Session.Game.History.Count,Is.EqualTo(1));
            Assert.That(view.BlockedSavePanel.activeSelf,Is.False);
            yield return ReloadSceneWithSameStore();
            Assert.That(presenter.Host.Session.Game.History.Count,Is.GreaterThanOrEqualTo(1));
            Assert.That(presenter.Host.Session.Game.History.Count(move=>
                move.Mark==Mark.X && move.Row==0 && move.Column==0),Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RestoreSchedulesOnePendingBotAndNeverDuplicatesSavedBotMove()
        {
            ChalkDuelTrainingSession pending = ChalkDuelTrainingSession.Create(GameMode.Main, 1);
            store.Seed(ChalkDuelSaveCodec.Encode(pending));
            yield return ReloadSceneWithSameStore();
            yield return null;
            yield return null;
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(1));
            Assert.That(store.SuccessfulWrites, Is.EqualTo(1));

            yield return ReloadSceneWithSameStore();
            yield return null;
            yield return null;
            Assert.That(presenter.Host.Session.Game.History.Count, Is.EqualTo(1));
            Assert.That(store.SuccessfulWrites, Is.EqualTo(1));
            Assert.That(presenter.BotScheduled, Is.False);
        }

        [UnityTest]
        public IEnumerator StartupDiagnosticsReportLoadedModelVersions()
        {
            Assert.That(Game.RuntimeRulesVersion, Is.EqualTo("chalk-duel-0.1.0"));
            Assert.That(TeachingBot.RuntimePolicyVersion, Is.EqualTo("teaching-bot-0.1.0"));
            var messages = new List<string>();
            Application.LogCallback capture = (message, stack, type) => messages.Add(message);
            Application.logMessageReceived += capture;
            try { yield return ReloadSceneWithSameStore(); }
            finally { Application.logMessageReceived -= capture; }
            foreach (string prefix in new[] { "DV_CHALK restore ", "DV_CHALK ready " })
            {
                string message = messages.Single(item => item.StartsWith(prefix, StringComparison.Ordinal));
                Assert.That(message, Does.Contain("rules=chalk-duel-0.1.0"));
                Assert.That(message, Does.Contain("bot_policy=teaching-bot-0.1.0"));
            }
        }

        [Test]
        public void LayoutDiagnosticsMatchActualControlScreenBounds()
        {
            var messages = new List<string>();
            Application.LogCallback capture = (message, stack, type) => messages.Add(message);
            Application.logMessageReceived += capture;
            try { view.ApplyLayoutForViewport(new Vector2(390f, 844f), new Rect(0f, 24f, 390f, 796f), 1f); }
            finally { Application.logMessageReceived -= capture; }
            foreach (Button button in view.Cells.Select(cell => cell.Button).Concat(new[]
                     { view.ConfirmButton, view.TutorialModeButton, view.MainModeButton, view.ExitButton, view.RepeatExplanationButton }))
            {
                string prefix = "DV_CHALK bounds name=" + button.name + " ";
                string message = messages.SingleOrDefault(item => item.StartsWith(prefix, StringComparison.Ordinal));
                Assert.That(message, Is.Not.Null, "Missing actual bounds for " + button.name);
                Assert.That(message, Does.Contain("units=px origin=top-left adb=identity"));
                Match match = Regex.Match(message, @"rect=(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)");
                Assert.That(match.Success, Is.True);
                float left = float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                float top = float.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                float right = float.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                float bottom = float.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
                Vector2 actualCenter = ScreenPointAt(button);
                Assert.That((left + right) / 2f, Is.EqualTo(actualCenter.x).Within(0.02f));
                Assert.That((top + bottom) / 2f, Is.EqualTo(Screen.height - actualCenter.y).Within(0.02f));
                Vector3 localCorner = button.transform.TransformPoint(((RectTransform)button.transform).rect.min);
                Vector2 projectedCorner = RectTransformUtility.WorldToScreenPoint(root.GetComponent<Canvas>().worldCamera, localCorner);
                Assert.That(left, Is.EqualTo(projectedCorner.x).Within(0.02f));
                Assert.That(bottom, Is.EqualTo(Screen.height - projectedCorner.y).Within(0.02f));
            }
        }

        [Test]
        public void ModalAndTechnicalStartTransitionsEmitCurrentInputBounds()
        {
            PlayPlayerMoveAndBot(0, 0);
            List<string> modal = CaptureInputDiagnostics(() => view.ExitButton.onClick.Invoke());
            AssertInputDiagnostic(modal, "exit-confirm", view.ConfirmExitButton, true);
            AssertInputDiagnostic(modal, "exit-confirm", view.CancelExitButton, true);
            AssertInputDiagnostic(modal, "exit-confirm", view.TutorialModeButton, false);
            List<string> start = CaptureInputDiagnostics(() => view.ConfirmExitButton.onClick.Invoke());
            AssertInputDiagnostic(start, "technical-start", view.ContinueButton, true);
            AssertInputDiagnostic(start, "technical-start", view.TutorialModeButton, false);
        }

        [Test]
        public void BlockedSaveTransitionEmitsResetBoundsAndDisablesCoveredControls()
        {
            List<string> blocked = CaptureInputDiagnostics(() => view.ShowBlockedSave(TrainingHostStatus.CorruptSave));
            AssertInputDiagnostic(blocked, "blocked-save", view.ResetSaveButton, true);
            AssertInputDiagnostic(blocked, "blocked-save", view.TutorialModeButton, false);
        }

        private static List<string> CaptureInputDiagnostics(Action transition)
        {
            var messages = new List<string>();
            Application.LogCallback capture = (message, stack, type) => messages.Add(message);
            Application.logMessageReceived += capture;
            try { transition(); }
            finally { Application.logMessageReceived -= capture; }
            return messages;
        }

        private void AssertInputDiagnostic(List<string> messages, string context, Button button, bool actionable)
        {
            Assert.That(messages, Does.Contain("DV_CHALK input context=" + context));
            string prefix = "DV_CHALK bounds name=" + button.name + " ";
            string message = messages.LastOrDefault(item => item.StartsWith(prefix, StringComparison.Ordinal));
            Assert.That(message, Is.Not.Null, "Transition lacks bounds for " + button.name);
            Assert.That(message, Does.Contain("context=" + context));
            Assert.That(message, Does.Contain("actionable=" + actionable));
            Assert.That(message, Does.Contain("active=" + button.gameObject.activeInHierarchy));
            if (!actionable) return;
            Match match = Regex.Match(message, @"rect=(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)");
            Assert.That(match.Success, Is.True);
            float[] bounds = Enumerable.Range(1, 4).Select(index => float.Parse(match.Groups[index].Value, CultureInfo.InvariantCulture)).ToArray();
            Vector2 actualCenter = ScreenPointAt(button);
            Assert.That((bounds[0] + bounds[2]) / 2f, Is.EqualTo(actualCenter.x).Within(0.02f));
            Assert.That((bounds[1] + bounds[3]) / 2f, Is.EqualTo(Screen.height - actualCenter.y).Within(0.02f));
        }

        private IEnumerator LoadSceneWithStore(bool expectInitialized = true)
        {
            sceneLoadedHandler = (scene, mode) =>
            {
                if (scene.path != ScenePath) return;
                GameObject sceneRoot = scene.GetRootGameObjects().Single(item => item.name == "ChalkDuelTechnicalRoot");
                sceneRoot.GetComponent<ChalkDuelPresenter>().ConfigureStore(store);
            };
            SceneManager.sceneLoaded += sceneLoadedHandler;
            loadedScene = LoadSceneAssetInPlayMode(ScenePath);
            for (int frame = 0; frame < 120; frame++)
            {
                if (loadedScene.IsValid() && loadedScene.isLoaded &&
                    loadedScene.GetRootGameObjects().Any(item => item.name == "ChalkDuelTechnicalRoot"))
                    break;
                yield return null;
            }
            SceneManager.sceneLoaded -= sceneLoadedHandler;
            sceneLoadedHandler = null;
            Assert.That(loadedScene.IsValid() && loadedScene.isLoaded, Is.True, "Technical scene did not finish loading.");
            root = loadedScene.GetRootGameObjects().Single(item => item.name == "ChalkDuelTechnicalRoot");
            view = root.GetComponent<ChalkDuelTechnicalView>();
            presenter = root.GetComponent<ChalkDuelPresenter>();
            yield return null;
            Assert.That(presenter.IsInitialized, Is.EqualTo(expectInitialized));
        }

        private IEnumerator ReloadSceneWithSameStore(bool expectInitialized = true)
        {
            if (loadedScene.IsValid() && loadedScene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(loadedScene);
                if (unload != null) yield return unload;
            }
            root = null;
            view = null;
            presenter = null;
            yield return LoadSceneWithStore(expectInitialized);
        }

        private static Scene LoadSceneAssetInPlayMode(string path)
        {
            Type editorSceneManager = Type.GetType(
                "UnityEditor.SceneManagement.EditorSceneManager, UnityEditor.CoreModule",
                true);
            MethodInfo method = editorSceneManager.GetMethod(
                "LoadSceneInPlayMode",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(string), typeof(LoadSceneParameters) },
                null);
            Assert.That(method, Is.Not.Null);
            return (Scene)method.Invoke(
                null,
                new object[] { path, new LoadSceneParameters(LoadSceneMode.Additive) });
        }

        private void PlayPlayerMoveAndBot(int row, int column)
        {
            presenter.SelectCell(row, column);
            presenter.ConfirmSelection();
            presenter.RunPendingBotNow();
        }

        private ChalkDuelCellView FirstEmptyCell()
        {
            return view.Cells.First(cell => presenter.Host.Session.Game.GetCell(cell.Row, cell.Column) == Mark.Empty);
        }

        private void AssertBlockedSave(TrainingHostStatus expectedStatus, string messageFragment)
        {
            Assert.That(presenter.IsInitialized, Is.True);
            Assert.That(presenter.Host.Status, Is.EqualTo(expectedStatus));
            Assert.That(presenter.Host.CanPlay, Is.False);
            Assert.That(view.BlockedSavePanel.activeSelf, Is.True);
            Assert.That(view.BlockedSaveText.text, Does.Contain(messageFragment));
            Assert.That(view.ResetSaveButton.gameObject.activeInHierarchy, Is.True);
            Assert.That(view.ResetSaveButton.IsInteractable(), Is.True);
            Assert.That(view.GameInteractionEnabled, Is.False);
            Assert.That(view.ConfirmButton.IsInteractable(), Is.False);
        }

        private List<RaycastResult> RaycastAt(Button button)
        {
            var results = new List<RaycastResult>();
            var pointer = new PointerEventData(EventSystem.current) { position = ScreenPointAt(button) };
            root.GetComponent<GraphicRaycaster>().Raycast(pointer, results);
            return results;
        }

        private Vector2 ScreenPointAt(Button button)
        {
            Canvas canvas = root.GetComponent<Canvas>();
            Vector3 worldCenter = button.transform.TransformPoint(((RectTransform)button.transform).rect.center);
            return RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, worldCenter);
        }

        private static bool IsUnder(GameObject candidate, GameObject ancestor)
        {
            return candidate == ancestor || candidate.transform.IsChildOf(ancestor.transform);
        }

        private static string ButtonText(Button button)
        {
            return NormalizeLabel(ButtonLabel(button).text);
        }

        private static Text ButtonLabel(Button button)
        {
            return button.GetComponentInChildren<Text>(true);
        }

        private static string NormalizeLabel(string value)
        {
            return string.Join(
                " ",
                value.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private static void AssertTextFits(Text text)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(text.rectTransform);
            Assert.That(
                text.preferredHeight,
                Is.LessThanOrEqualTo(text.rectTransform.rect.height + 1f),
                text.name + " text is vertically truncated");
        }

        private static void AssertLayout(ChalkDuelLayoutMetrics metrics)
        {
            Assert.That(metrics.Fits, Is.True);
            Assert.That(metrics.CellSize, Is.GreaterThanOrEqualTo(48f));
            Assert.That(Contains(metrics.SafeRect, metrics.GridRect), Is.True);
            Assert.That(Contains(metrics.SafeRect, metrics.ConfirmRect), Is.True);
            Assert.That(Contains(metrics.SafeRect, metrics.ResultRect), Is.True);
            Assert.That(metrics.BodyFontSize, Is.GreaterThanOrEqualTo(27));
        }

        private static bool Contains(Rect outer, Rect inner)
        {
            const float tolerance = 0.01f;
            return inner.xMin >= outer.xMin - tolerance && inner.xMax <= outer.xMax + tolerance &&
                inner.yMin >= outer.yMin - tolerance && inner.yMax <= outer.yMax + tolerance;
        }

        private sealed class MemorySaveStore : IChalkDuelSaveStore
        {
            public string Json { get; private set; }
            public bool ThrowOnWrite { get; set; }
            public bool ThrowOnRead { get; set; }
            public bool ThrowAfterWriteOnce { get; set; }
            public bool ThrowOnReadOnce { get; set; }
            public int SuccessfulWrites { get; private set; }
            public int DeleteCount { get; private set; }

            public bool TryRead(out string json)
            {
                if (ThrowOnRead || ThrowOnReadOnce)
                {
                    ThrowOnReadOnce=false;
                    throw new IOException("simulated UI read failure");
                }
                json = Json;
                return json != null;
            }

            public void Write(string json)
            {
                if (ThrowOnWrite) throw new IOException("simulated UI save failure");
                Json = json;
                SuccessfulWrites++;
                if (ThrowAfterWriteOnce)
                {
                    ThrowAfterWriteOnce=false;
                    throw new IOException("simulated post-promotion failure");
                }
            }

            public void Delete()
            {
                Json = null;
                DeleteCount++;
            }

            public void Seed(string json)
            {
                Json = json;
                SuccessfulWrites = 0;
                ThrowOnWrite = false;
                ThrowOnRead = false;
                ThrowAfterWriteOnce = false;
                ThrowOnReadOnce = false;
                DeleteCount = 0;
            }
        }
    }
}
