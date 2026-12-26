using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace Dvoroviki.ReceiptPrototype.Client
{
    public enum ReceiptDiagnosticAction { None, Ticket, QueueOffline, Sync, ProfileA, ProfileB }

    // A deliberately separate INTERNAL fixture surface. It is never referenced by ChalkDuel.
    public sealed class ReceiptDiagnosticBehaviour : MonoBehaviour
    {
        public const int DevicePort = 18081;
        private ReceiptDelivery delivery;
        private ReceiptDiagnosticController controller;
        private ReceiptHttpTransport transport;
        private bool busy;

        private void Awake()
        {
            delivery = new ReceiptDelivery(new PlayerPrefsReceiptJournalStore());
            controller = new ReceiptDiagnosticController(delivery);
            transport = new ReceiptHttpTransport("http://127.0.0.1:" + DevicePort + "/", DevicePort);
        }

        public static ReceiptDiagnosticAction ActionForKey(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.Alpha1: return ReceiptDiagnosticAction.Ticket;
                case KeyCode.Alpha2: return ReceiptDiagnosticAction.QueueOffline;
                case KeyCode.Alpha3: return ReceiptDiagnosticAction.Sync;
                case KeyCode.Alpha4: return ReceiptDiagnosticAction.ProfileA;
                case KeyCode.Alpha5: return ReceiptDiagnosticAction.ProfileB;
                default: return ReceiptDiagnosticAction.None;
            }
        }

        private void Update()
        {
            foreach (KeyCode key in new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3,
                         KeyCode.Alpha4, KeyCode.Alpha5 })
            {
                if (!Input.GetKeyDown(key)) continue;
                InvokeAction(ActionForKey(key));
                break;
            }
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(24, 24, Mathf.Max(240, Screen.width - 48), Screen.height - 48));
            GUILayout.Label("DV-Q012 / INTERNAL / PUZ-001");
            GUILayout.Label("Клавиши 1=ticket, 2=офлайн, 3=доставить, 4=A, 5=B");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Профиль A", GUILayout.Height(64))) InvokeAction(ReceiptDiagnosticAction.ProfileA);
            if (GUILayout.Button("Профиль B", GUILayout.Height(64))) InvokeAction(ReceiptDiagnosticAction.ProfileB);
            GUILayout.EndHorizontal();
            ReceiptView view;
            try { view = controller.CurrentView; }
            catch (InvalidOperationException error)
            {
                GUILayout.Label("Локальная очередь заблокирована: " + error.Message);
                GUILayout.EndArea();
                return;
            }
            GUILayout.Label("Профиль: " + (controller.SelectedProfile == ReceiptDelivery.ProfileA ? "A" : "B"));
            GUILayout.Label("Состояние: " + view.Phase);
            GUILayout.Label("Revision: " + view.Revision + " / Искры: " + view.WalletSparks);
            GUILayout.Label("Event: " + view.EventId);
            GUILayout.Label("Receipt: " + view.ReceiptId);
            string visibleMessage = controller.CurrentMessage;
            GUILayout.Label("Ответ: " + (view.LastError.Length > 0 ? view.LastError :
                visibleMessage.Length > 0 ? visibleMessage : "INTERNAL / synthetic profiles only"));
            if (!busy && GUILayout.Button("1. Получить ticket (онлайн)", GUILayout.Height(72)))
                InvokeAction(ReceiptDiagnosticAction.Ticket);
            if (!busy && GUILayout.Button("2. Решить PUZ-001 офлайн", GUILayout.Height(72)))
                InvokeAction(ReceiptDiagnosticAction.QueueOffline);
            if (!busy && GUILayout.Button("3. Доставить / сверить", GUILayout.Height(72)))
                InvokeAction(ReceiptDiagnosticAction.Sync);
            GUILayout.EndArea();
        }

        private void InvokeAction(ReceiptDiagnosticAction action)
        {
            if (action == ReceiptDiagnosticAction.ProfileA) { controller.SelectProfile(ReceiptDelivery.ProfileA); return; }
            if (action == ReceiptDiagnosticAction.ProfileB) { controller.SelectProfile(ReceiptDelivery.ProfileB); return; }
            if (busy) return;
            if (action == ReceiptDiagnosticAction.Ticket) StartCoroutine(IssueTicket(controller.SelectedProfile));
            if (action == ReceiptDiagnosticAction.Sync) StartCoroutine(Synchronize(controller.SelectedProfile));
            if (action == ReceiptDiagnosticAction.QueueOffline)
            {
                try
                {
                    controller.QueueOfflinePuzzle(Guid.NewGuid(), DateTimeOffset.UtcNow);
                    controller.SetMessage(controller.SelectedProfile, "Результат сохранён; XP локально не начислены.");
                }
                catch (InvalidOperationException error) { controller.SetMessage(controller.SelectedProfile, error.Message); }
            }
        }

        private IEnumerator IssueTicket(Guid capturedProfile)
        {
            busy = true;
            try
            {
                if (!controller.TryPrepareTicket(capturedProfile, out string json))
                {
                    controller.SetMessage(capturedProfile, "Сначала завершите сохранённую квитанцию; новый ticket не запрошен.");
                    yield break;
                }
                using (UnityWebRequest request = transport.CreateRequest(capturedProfile, "POST", "/v1/tickets", json))
                {
                    yield return request.SendWebRequest();
                    if (request.responseCode == 201)
                    {
                        delivery.SaveTicket(capturedProfile, request.downloadHandler.text);
                        controller.SetMessage(capturedProfile, "Ticket сохранён. Офлайн-решение разрешено.");
                    }
                    else controller.SetMessage(capturedProfile, ErrorCode(request));
                }
            }
            finally { busy = false; }
        }

        private IEnumerator Synchronize(Guid capturedProfile)
        {
            busy = true;
            try
            {
                string pending = delivery.PendingRequest(capturedProfile);
                if (pending != null)
                {
                    using (UnityWebRequest request = transport.CreateRequest(
                        capturedProfile, "POST", "/v1/completions", pending))
                    {
                        yield return request.SendWebRequest();
                        if (request.responseCode == 200)
                        {
                            delivery.AcceptReceipt(capturedProfile, request.downloadHandler.text);
                            controller.SetMessage(capturedProfile, "Серверная квитанция сохранена; сверяем состояние.");
                        }
                        else
                        {
                            if (request.responseCode == 400 || request.responseCode == 403 || request.responseCode == 409)
                                delivery.RecordError(capturedProfile, (int)request.responseCode, ErrorCode(request));
                            controller.SetMessage(capturedProfile, ErrorCode(request));
                        }
                    }
                }
                if (delivery.View(capturedProfile).Phase == "needs_state")
                {
                    string path = "/v1/profiles/" + capturedProfile.ToString("D") + "/state";
                    using (UnityWebRequest request = transport.CreateRequest(capturedProfile, "GET", path, null))
                    {
                        yield return request.SendWebRequest();
                        if (request.responseCode == 200)
                        {
                            delivery.AcceptState(capturedProfile, request.downloadHandler.text);
                            controller.SetMessage(capturedProfile, "Серверное состояние сохранено.");
                        }
                        else controller.SetMessage(capturedProfile, ErrorCode(request));
                    }
                }
                if (delivery.View(capturedProfile).Phase == "state_reconciled")
                {
                    delivery.Acknowledge(capturedProfile);
                    controller.SetMessage(capturedProfile, "Квитанция подтверждена.");
                }
            }
            finally { busy = false; }
        }

        private static string ErrorCode(UnityWebRequest request)
        {
            if (request.responseCode == 0) return "offline_or_timeout";
            try
            {
                ApiError error = JsonUtility.FromJson<ApiError>(request.downloadHandler.text);
                if (error != null && !string.IsNullOrWhiteSpace(error.code)) return error.code;
            }
            catch (ArgumentException) { }
            return "http_" + request.responseCode;
        }

        [Serializable] private sealed class ApiError { public string code; }
    }
}
