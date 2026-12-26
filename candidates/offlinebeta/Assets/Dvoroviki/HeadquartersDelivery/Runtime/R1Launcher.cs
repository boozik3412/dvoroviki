#nullable enable
using System;
using System.IO;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Platform;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    public sealed class R1Launcher : MonoBehaviour
    {
        private HeadquartersDeliveryRoot? owner;
        private R1Panel? panel;
        private CanvasGroup? offlineUi;
        private GameObject? returnFocus;
#if DV_OFFLINE_NARROW_BETA
        private OfflineBetaRecording? recording;
        private string RecordingPrivatePage()
        {
            if (this == null || owner == null || !owner.IsConfigured) return "owner_surface_unbound";
            var duel = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(Dvoroviki.StoriesPuzzles.Client.StoriesPuzzlesDuelBridge.ChalkScenePath);
            if (duel.IsValid() && duel.isLoaded)
            {
                foreach (GameObject item in duel.GetRootGameObjects())
                    if (item.name == "ChalkDuelTechnicalRoot" && item.activeInHierarchy) return "";
                return "arena_surface_unbound";
            }
            if (!owner.gameObject.activeInHierarchy) return "HQ_surface_unbound";
            if (panel != null && panel.IsOpen)
            {
                if (panel.CurrentPage == "reflection") return "private_reflection";
                if (!Array.Exists(new[] { "menu", "stories", "story-page", "story-question", "story-result", "puzzles", "puzzle", "puzzle-result", "games" }, x => x == panel.CurrentPage))
                    return "private_or_unknown_page";
            }
            return "";
        }
#endif
        public R1Panel? Panel => panel;
        private void Start()
        {
            owner = GetComponent<HeadquartersDeliveryRoot>();
            if (owner == null || !owner.IsConfigured || !owner.IsOfflineMvp) return;
            var view = owner.View;
            if (view == null) return;
            Transform ui = transform.Find("HeadquartersB0Canvas");
            offlineUi = RequireOfflineUi();
#if DV_OFFLINE_NARROW_BETA
            try { recording = OfflineBetaRecording.Attach(RecordingPrivatePage); }
            catch (Exception error) { Debug.LogWarning("OFFLINE_RECORDING_UNAVAILABLE type=" + error.GetType().Name); }
#endif
            Button launch = ui.Find("TeamButton").GetComponent<Button>();
            launch.onClick.RemoveAllListeners(); launch.onClick.AddListener(() => Open("menu"));
#if DV_OFFLINE_NARROW_BETA
            launch.GetComponent<HeadquartersAccessibleName>().Name = "Занятия и выход";
#else
            launch.GetComponent<HeadquartersAccessibleName>().Name = "Команда, сеть и полный каталог занятий";
#endif
            view.LocalProfileSelected += CarrierSelected;
            CarrierSelected(view.CurrentProfileSlot); // Also reconciles UI-process re-entry in another selected slot.
#if UNITY_STANDALONE_WIN
            if (!Application.isEditor && Array.Exists(Environment.GetCommandLineArgs(), x => x.StartsWith("--r1-proof=", StringComparison.Ordinal)))
                gameObject.AddComponent<R1PlayerProof>();
#endif
        }
        private CanvasGroup RequireOfflineUi()
        {
            // Unity missing-component wrappers are not ordinary C# null values: do not use ?? here.
            Transform ui = transform.Find("HeadquartersB0Canvas");
            if (ui == null) throw new InvalidOperationException("Headquarters input canvas is unavailable.");
            if (offlineUi != null && offlineUi.transform == ui) return offlineUi;
            if (!ui.TryGetComponent<CanvasGroup>(out CanvasGroup group)) group = ui.gameObject.AddComponent<CanvasGroup>();
            if (group == null) throw new InvalidOperationException("Headquarters input group is unavailable.");
            offlineUi = group;
            return group;
        }
        private void CarrierSelected(SyntheticProfileSlot selected)
        {
#if !DV_OFFLINE_NARROW_BETA
            try { C02NativeWalk.CarrierSelected(selected == SyntheticProfileSlot.A ? "A" : "B"); }
            catch (Exception error) { Debug.LogWarning("R1_CARRIER_RECONCILE_REFUSED type=" + error.GetType().Name); owner?.View?.ReportLocalNotice("Проверка прежнего интервала не завершена. Новая прогулка не перенимает его шаги."); }
#endif
        }
        public void Open(string destination)
        {
            if (owner == null || !owner.IsConfigured || owner.View == null || owner.SaveRoot == null) return;
            string phase = "hq-input";
            try
            {
                CanvasGroup inputGroup = RequireOfflineUi(); // Validate the gate before opening a child panel.
                // Retain the actual HQ entry, not a forced jump to Team after every route.
                if (panel == null || !panel.IsOpen)
                    returnFocus = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
                if (panel == null)
                {
                    var root = new GameObject("R1Experience"); root.transform.SetParent(transform, false);
                    panel = root.AddComponent<R1Panel>();
                    string suffix = new DirectoryInfo(owner.SaveRoot).Name;
                    string contentNamespace = Path.Combine(Application.persistentDataPath, "R1-v1");
#if UNITY_STANDALONE_WIN
                    contentNamespace = Path.Combine(contentNamespace, "C08-local"); // New explicit local server realm; old server identity/outbox stays intact.
#endif
                    string storage = Path.Combine(contentNamespace, suffix.StartsWith("proof-", StringComparison.Ordinal) ? suffix : "interactive");
#if UNITY_STANDALONE_WIN
                    string requested = Array.Find(Environment.GetCommandLineArgs(), x => x.StartsWith("--c05-fixture-root=", StringComparison.Ordinal)) ?? "";
                    if (!Application.isEditor && requested.Length > 0)
                    {
                        const string owned = "X:/Workspace/BuildTools/builds/dv-r1-android-20261023-c05";
                        string candidate = Path.GetFullPath(requested.Substring("--c05-fixture-root=".Length)).Replace((char)92, '/');
                        if (!Array.Exists(Environment.GetCommandLineArgs(), x => x == "--r1-fixture") || !Application.dataPath.Replace((char)92, '/').StartsWith(owned + "/builds/DV-R1-ANDROID-C05/", StringComparison.Ordinal) ||
                            Path.GetDirectoryName(candidate)!.Replace((char)92, '/') != owned + "/targeted" || !Guid.TryParseExact(Path.GetFileName(candidate), "N", out _))
                            throw new IOException("Exact new synthetic C05 proof profile root required.");
                        storage = candidate;
                    }
#endif
                    panel.Configure(owner.SaveRoot, Path.GetFullPath(storage), () =>
                    {
                        CanvasGroup restoredInput = RequireOfflineUi();
                        restoredInput.interactable = true; restoredInput.blocksRaycasts = true;
                        owner.View.SetActivityPresentation(false);
                        GameObject fallback = transform.Find("HeadquartersB0Canvas/TeamButton").gameObject;
                        GameObject? target = returnFocus != null && returnFocus.activeInHierarchy &&
                            returnFocus.transform.IsChildOf(transform.Find("HeadquartersB0Canvas")) &&
                            returnFocus.GetComponent<Selectable>()?.IsInteractable() == true ? returnFocus :
                            fallback.GetComponent<Selectable>().IsInteractable() ? fallback : null;
                        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(target);
                        returnFocus = null;
                    });
                }
                panel.ConfigureLocalTraining(() => owner.View.OpenTechnicalArena());
#if DV_OFFLINE_NARROW_BETA
                panel.ConfigureLocalExit(() => owner.View.HomeFeedbackIsConfirmed, () => { recording?.PrepareNormalQuit(); Application.Quit(); });
                panel.ConfigureLocalRecording(() => recording != null && recording.BeginVoluntary(), () => recording?.FinishByUser(),
                    () => recording == null ? "Запись недоступна; игра работает без неё." : recording.Status);
#endif
                phase = "panel-open";
                panel.Open(destination, owner.View.CurrentProfileSlot == SyntheticProfileSlot.A ? "A" : "B", owner.View.TextScale);
                phase = "hq-suspend";
                inputGroup.interactable = false; inputGroup.blocksRaycasts = false;
                owner.View.SetActivityPresentation(true);
            }
            catch (Exception error)
            { Debug.LogWarning("R1_OPEN_REFUSED type=" + error.GetType().Name + " phase=" + phase); owner.View.ReportLocalNotice("Новый раздел пока не открылся. Старый прогресс доступен."); }
        }
        private void OnDestroy() { if (owner != null && owner.View != null) owner.View.LocalProfileSelected -= CarrierSelected; }
    }
}
