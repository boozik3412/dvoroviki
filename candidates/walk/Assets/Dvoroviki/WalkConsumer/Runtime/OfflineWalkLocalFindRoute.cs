#nullable enable
#if DV_OFFLINE_WALK_LOCAL_FIND && (DV_ANDROID_INTERNAL_TEST_CHANNEL || DV_ONLINE01_SHELL_BOOTSTRAP)
#error Offline walk finding cannot share a network/operator bootstrap build.
#endif
#if DV_OFFLINE_WALK_LOCAL_FIND && DV_OFFLINE_MVP
using System;
using Dvoroviki.Activity.Client;
using Dvoroviki.Headquarters.Client;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.WalkConsumer.Client
{
    /// <summary>Own HQ Route0 and existing status only; no new canvas or server-facing route.</summary>
    [DisallowMultipleComponent]
    public sealed class OfflineWalkLocalFindRoute : MonoBehaviour
    {
        private HeadquartersB0View? view;
        private OfflineWalkServiceFind? consumer;
        private SyntheticProfileSlot owner;
        private Button? route;
        private Text? routeText;
        private string activeSession = "", notice = "";
        private string? shownSession;
        private string phase = "idle";
        private bool bound, interrupted, routeWasAvailable;
        private float nextRead;
        private long measured;

        public void Bind(HeadquartersB0View target)
        {
            if (bound || target == null || target.gameObject != gameObject || !target.IsComposed)
                throw new InvalidOperationException("One composed own HQ is required.");
            view = target;
            route = transform.Find("HeadquartersB0Canvas/Route0")?.GetComponent<Button>()
                ?? throw new InvalidOperationException("Existing HQ Route0 missing.");
            routeText = route.GetComponentInChildren<Text>(true);
            bound = true;
            view.BindSyntheticWalkRoute(slot => consumer != null && slot == owner,
                Tap, () => activeSession.Length == 0, SelectProfile);
            Refresh(); // Read-only restoration; never starts the counter.
        }
        private void EnsureOwner()
        {
            if (view == null) throw new InvalidOperationException("HQ owner unavailable.");
            SyntheticProfileSlot selected = view.CurrentProfileSlot;
            if (activeSession.Length > 0 && selected != owner)
                throw new InvalidOperationException("Active local session cannot change profile.");
            if (consumer != null && owner == selected) return;
            consumer?.Dispose(); owner = selected; shownSession = null;
            consumer = OfflineWalkServiceFind.CreateProduction(owner, () => view.CurrentProfileSlot);
        }
        private void SelectProfile(SyntheticProfileSlot slot)
        {
            try
            {
                if (view == null || view.CurrentProfileSlot != slot) throw new InvalidOperationException("Stale profile callback.");
                EnsureOwner(); notice = "";
            }
            catch (Exception error) { Refuse(error); }
            Refresh();
        }
        private void Tap(SyntheticProfileSlot slot)
        {
            try
            {
                if (view == null || slot != view.CurrentProfileSlot) throw new InvalidOperationException("Stale walk action.");
                EnsureOwner(); notice = "";
                if (activeSession.Length == 0)
                {
                    if (!consumer!.RequestMissingPermission())
                    { notice = "Выбери разрешение, затем отдельно нажми «Начать»."; Refresh(); return; }
                    Apply(consumer.Start()); // Visible explicit tap only, never permission callback.
                }
                else Apply(consumer!.Finish(activeSession));
            }
            catch (Exception error) { Refuse(error); }
            Refresh();
        }
        private void Apply(OfflineWalkServiceFind.Snapshot value)
        {
            phase = value.phase;
            shownSession = value.id.Length == 0 ? null : value.id;
            activeSession = value.Active ? value.id : "";
            interrupted = value.phase == "unproven" || value.phase == "rejected";
            measured = value.steps;
            if (value.phase == "closing") notice = "Завершаем исходный сеанс и ожидаем события датчика.";
            else if (value.phase == "rejected") notice = "Измерение не подтверждено; новой находки нет.";
        }
        private void Update()
        {
            if (!bound || consumer == null || Time.realtimeSinceStartup < nextRead) return;
            nextRead = Time.realtimeSinceStartup + 1f; // Reads native state, never produces steps.
            Refresh();
        }
        private void Refresh()
        {
            if (!bound || view == null) return;
            try
            {
                EnsureOwner();
                Apply(consumer!.Read(shownSession));
                consumer.Present(shownSession, saved => view.ReportLocalNotice(activeSession.Length > 0
                    ? phase == "closing" ? "Завершаем сеанс; ожидаем оставшиеся события датчика." : interrupted ? "Сохранённый сеанс прерван. Нажми «Завершить»." : "Измерено: " + measured + ". Нажми «Завершить», когда вернёшься."
                    : notice.Length > 0 ? notice + " " + saved : saved));
            }
            catch (Exception error) { Refuse(error); view.ReportLocalNotice("Локальная прогулка недоступна. Сохранение не сброшено."); }
            SetRouteLabel();
        }
        private void LateUpdate()
        {
            if (!bound) return;
            bool available = route != null && route.interactable;
            if (available && !routeWasAvailable) Refresh(); // Existing route becomes available after a panel/arena return.
            routeWasAvailable = route != null && route.interactable;
            SetRouteLabel();
        }
        private void SetRouteLabel()
        {
            // HQ can reapply its ordinary layout on return/scale change; retain these same controls.
            if (routeText != null) routeText.text = activeSession.Length == 0 ? "Начать\nпрогулку" : "Завершить\nпрогулку";
            if (route != null) route.GetComponent<HeadquartersAccessibleName>().Name = activeSession.Length == 0
                ? "Начать локальную измеренную прогулку" : "Завершить этот локальный сеанс";
        }
        private void Refuse(Exception error)
        {
            interrupted = activeSession.Length > 0;
            notice = "Локальная прогулка недоступна. Сохранение не сброшено.";
            Debug.LogWarning("OFFLINE_WALK_LOCAL_REFUSED " + error.GetType().Name);
        }
        private void ReleaseUi()
        { consumer?.Dispose(); consumer = null; } // Service/journal stay independent of Activity and Unity.
        private void OnDisable() => ReleaseUi();
        private void OnDestroy() => ReleaseUi();
        private void OnEnable() { if (bound) Refresh(); }
        private void OnApplicationPause(bool paused) { if (!paused && bound) Refresh(); }
    }
}
#endif
