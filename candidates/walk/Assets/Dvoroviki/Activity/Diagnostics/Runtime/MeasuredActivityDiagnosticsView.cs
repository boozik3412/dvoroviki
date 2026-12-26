#nullable enable
using System;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.Activity.Diagnostics
{
    /// <summary>Standalone adult measurement screen. It cannot start game expeditions.</summary>
    public sealed class MeasuredActivityDiagnosticsView : MonoBehaviour
    {
        private MeasuredActivityDiagnosticsSession? session;
        private LocalActivityJournal? journal;
        private string notice = "Проверка датчика…";
        private string exportPath = string.Empty;
        private bool fatal;
        private bool paused;
        private float nextPoll;
        private int priorTargetFrameRate;
        private Vector2 scroll;
        private float diagnosticTextScale = 1f;
        private bool testPreview;

#if UNITY_EDITOR
        // Editor-only visual seam. No fixture provider or synthetic fallback exists in Android Player.
        public bool EditorProductionUnsupportedForTest => !testPreview && !fatal &&
            session != null && session.Capability == CounterAvailability.UnsupportedPlatform;

        public void ConfigureEditorTextScaleForTest(float multiplier)
        {
            if (multiplier != 1f && multiplier != 1.5f)
                throw new ArgumentOutOfRangeException(nameof(multiplier));
            diagnosticTextScale = multiplier;
        }

        public void ConfigureEditorFixturePreviewForTest(
            MeasuredActivityDiagnosticsSession fixture, string label)
        {
            if (fixture == null || string.IsNullOrWhiteSpace(label) ||
                !label.StartsWith("СИНТЕТИЧЕСКИЙ ТЕСТ", StringComparison.Ordinal))
                throw new ArgumentException("Explicit synthetic preview label required.");
            session = fixture;
            journal = fixture.Journal;
            notice = label;
            testPreview = true;
            nextPoll = float.PositiveInfinity;
        }

        public void SetEditorScrollForTest(float y)
        {
            if (y < 0f) throw new ArgumentOutOfRangeException(nameof(y));
            scroll.y = y;
        }
#endif

        private void Awake()
        {
            priorTargetFrameRate = Application.targetFrameRate;
            Application.targetFrameRate = 30;
            try
            {
                // The committed scene has no camera. A real player camera must clear the
                // framebuffer before every IMGUI pass, including after scale/scroll changes.
                Camera clearCamera = GetComponent<Camera>();
                if (clearCamera == null) clearCamera = gameObject.AddComponent<Camera>();
                clearCamera.clearFlags = CameraClearFlags.SolidColor;
                clearCamera.backgroundColor = Color.black;
                clearCamera.cullingMask = 0;
                clearCamera.depth = -100f;
                // No fake, manual or Editor fallback in the shipped scene.
                session = MeasuredActivityDiagnosticsSession.CreateProduction();
                RefreshJournal();
                notice = session.HasUnclosedPriorSegment
                    ? "Прежний сегмент не доказан после перезапуска. Закройте его как разрыв."
                    : "Датчик: " + AvailabilityText(session.Capability);
            }
            catch (Exception error) { Fail(error); }
        }

        private void Update()
        {
            if (fatal || paused || testPreview || session == null || Time.unscaledTime < nextPoll) return;
            Execute(() =>
            {
                if (session.HasUnclosedPriorSegment)
                {
                    nextPoll = Time.unscaledTime + 2f;
                    return;
                }
                if (session.HasActiveSegment) ShowCapture(session.Read());
                else
                {
                    CounterAvailability previous = session.Capability;
                    CounterAvailability current = session.RefreshCapability();
                    if (current != previous) notice = "Датчик: " + AvailabilityText(current);
                }
                RefreshJournal();
                bool measuring = journal != null && journal.active_segment_id.Length > 0 &&
                    journal.segments.Length > 0 &&
                    journal.segments[journal.segments.Length - 1].phase ==
                    SegmentPhase.Measuring.ToString();
                nextPoll = Time.unscaledTime + (measuring ? 30f : 2f);
            });
        }

        private void OnApplicationPause(bool value)
        {
            paused = value;
            if (value)
            {
                notice = "Пауза приложения. Фоновая непрерывность не доказана.";
            }
            else
            {
                nextPoll = 0f;
                notice = "Возврат: проверяем свежий счётчик и возможный разрыв.";
            }
        }

        private void OnDestroy()
        {
            Application.targetFrameRate = priorTargetFrameRate;
            if (session == null) return;
            try
            {
                if (session.HasActiveSegment && !session.HasUnclosedPriorSegment)
                    session.Finish(); // Graceful scene exit closes the native registration.
            }
            catch (Exception error) { Debug.LogError("Diagnostic close failed: " + error); }
            // An abrupt process death cannot run this callback; the journal is closed on next launch.
        }

        private void OnGUI()
        {
            float scale = Mathf.Clamp(Screen.width / 480f, 0.85f, 1.8f) * diagnosticTextScale;
            GUI.skin.label.fontSize = Mathf.RoundToInt(20f * scale);
            GUI.skin.button.fontSize = Mathf.RoundToInt(23f * scale);
            GUI.skin.box.fontSize = Mathf.RoundToInt(20f * scale);
            GUI.skin.label.wordWrap = true;
            GUI.skin.button.wordWrap = true;
            GUI.skin.box.wordWrap = true;
            GUI.skin.textArea.wordWrap = true;
            GUI.skin.box.alignment = TextAnchor.MiddleLeft;
            Rect safe = Screen.safeArea;
            Rect bounds = new Rect(safe.x + 12f, safe.y + 12f,
                safe.width - 24f, safe.height - 24f);
            float width = bounds.width - 24f; // Reserve the visible vertical scrollbar.
            GUILayout.BeginArea(bounds);
            scroll = GUILayout.BeginScrollView(scroll, false, true, GUILayout.Width(bounds.width));
            scroll.x = 0f;
            GUILayout.BeginVertical(GUILayout.Width(width));
            GUILayout.Label("ДВОРОВИКИ · СТЕНД ШАГОВ", GUILayout.Width(width));
            if (testPreview)
                GUILayout.Box("СИНТЕТИЧЕСКИЙ ТЕСТОВЫЙ КАДР · НЕ ШАГИ ANDROID",
                    GUILayout.Width(width), GUILayout.MinHeight(65f * scale));
            GUILayout.Label("Внутренняя диагностика для взрослого. Это не прогулка G3: " +
                "нет наград, профиля и серверного завершения.", GUILayout.Width(width));
            GUILayout.Box(notice, GUILayout.Width(width), GUILayout.MinHeight(70f * scale));
            GUILayout.Label("ACTIVITY_RECOGNITION / датчик: " +
                (session == null ? "не инициализирован" : AvailabilityText(session.Capability)),
                GUILayout.Width(width));
            if (fatal || session == null)
            {
                GUILayout.Label("Стенд остановлен после ошибки. Не считайте этот запуск измеренным.",
                    GUILayout.Width(width));
                GUILayout.EndVertical();
                GUILayout.EndScrollView(); GUILayout.EndArea(); return;
            }

            if (GUILayout.Button("Проверить датчик и разрешение",
                    GUILayout.Width(width), GUILayout.MinHeight(64f * scale)))
                Execute(() => { session.RefreshCapability(); RefreshJournal();
                    notice = "Датчик: " + AvailabilityText(session.Capability); });
            if (session.Capability == CounterAvailability.PermissionRequired &&
                GUILayout.Button("Запросить разрешение на шаги",
                    GUILayout.Width(width), GUILayout.MinHeight(74f * scale)))
                Execute(() => { session.RequestPermission();
                    notice = "Ответ Android асинхронный. Проверка повторится после возврата."; });

            bool active = journal != null && journal.active_segment_id.Length != 0;
            GUILayout.Label("Носитель: " + session.SelectedCarrier +
                " (условная метка, не личность)", GUILayout.Width(width));
            GUI.enabled = !active;
            GUILayout.BeginHorizontal(GUILayout.Width(width));
            float carrierWidth = (width - 8f) / 2f;
            if (GUILayout.Button("A", GUILayout.Width(carrierWidth),
                    GUILayout.MinHeight(65f * scale)))
                Execute(() => session.SelectCarrier(SyntheticCarrier.A));
            if (GUILayout.Button("B", GUILayout.Width(carrierWidth),
                    GUILayout.MinHeight(65f * scale)))
                Execute(() => session.SelectCarrier(SyntheticCarrier.B));
            GUILayout.EndHorizontal();
            GUI.enabled = true;

            if (session.HasUnclosedPriorSegment)
            {
                if (GUILayout.Button("Закрыть прежний сегмент как разрыв",
                        GUILayout.Width(width), GUILayout.MinHeight(82f * scale)))
                    Execute(() => { ShowCapture(session.CloseUnprovenAfterRestart()); RefreshJournal(); });
            }
            else if (!active)
            {
                if (GUILayout.Button("НАЧАТЬ", GUILayout.Width(width),
                        GUILayout.MinHeight(100f * scale)))
                    Execute(() => { ShowCapture(session.Start()); RefreshJournal(); nextPoll = 0f; });
            }
            else
            {
                if (GUILayout.Button("Проверить счётчик сейчас", GUILayout.Width(width),
                        GUILayout.MinHeight(65f * scale)))
                    Execute(() => { ShowCapture(session.Read()); RefreshJournal(); });
                if (GUILayout.Button("ЗАКОНЧИТЬ", GUILayout.Width(width),
                        GUILayout.MinHeight(100f * scale)))
                    Execute(() => { ShowCapture(session.Finish()); RefreshJournal(); });
            }

            DrawSegments(width);
            GUILayout.Label("Raw counter — накопительное значение Android после загрузки, " +
                "не шаги этой прогулки. Измеренное и неподтверждённое показаны отдельно.",
                GUILayout.Width(width));
            GUILayout.Label("Можно убрать телефон во время движения. Фоновые 30 минут здесь " +
                "не гарантированы; после паузы или перезапуска возможен разрыв.",
                GUILayout.Width(width));
            if (GUILayout.Button("ЭКСПОРТ В ЛОКАЛЬНЫЙ ФАЙЛ", GUILayout.Width(width),
                    GUILayout.MinHeight(76f * scale)))
                Execute(() => { RefreshJournal();
                    DiagnosticTimingSnapshot timing = session.TimingSnapshot(journal!);
                    exportPath = MeasuredActivityDiagnosticsExport.ExportProductionV2(journal!, timing);
                    notice = "Экспорт сохранён в новый файл. Данные времени: " +
                        (timing.status == "COMPLETE" ? "связаны с журналом." : "неполные (" + timing.reason + ")."); });
            if (exportPath.Length > 0) GUILayout.TextArea(exportPath, GUILayout.Width(width));
            GUILayout.EndVertical();
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }

        private void DrawSegments(float width)
        {
            if (journal == null || journal.segments.Length == 0)
            {
                GUILayout.Label("Сегментов пока нет.", GUILayout.Width(width)); return;
            }
            for (int i = journal.segments.Length - 1;
                 i >= 0 && i >= journal.segments.Length - 8; i--)
            {
                LocalStepSegment item = journal.segments[i];
                string raw = item.checkpoints.Length == 0 ? "нет baseline" :
                    item.checkpoints[item.checkpoints.Length - 1].counter.ToString();
                string id = item.segment_id.Length == 32 ?
                    item.segment_id.Substring(0, 16) + "\n" + item.segment_id.Substring(16) :
                    item.segment_id;
                float fieldWidth = width - 20f;
                GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(width));
                GUILayout.Label("Сегмент " + id + " · " + item.synthetic_carrier,
                    GUILayout.Width(fieldWidth));
                GUILayout.Label("Состояние: " + PhaseText(item.phase),
                    GUILayout.Width(fieldWidth));
                GUILayout.Label("Измерено: " + item.measured_steps +
                    " · Неподтверждено: " + item.unattributed_steps,
                    GUILayout.Width(fieldWidth));
                GUILayout.Label("Raw counter: " + raw, GUILayout.Width(fieldWidth));
                GUILayout.Label("Разрыв: " + item.gap_reason, GUILayout.Width(fieldWidth));
                GUILayout.EndVertical();
            }
        }

        private void RefreshJournal() { journal = session!.Journal; }

        private void Execute(Action action)
        {
            if (fatal) return;
            try { action(); }
            catch (Exception error) { Fail(error); }
        }

        private void Fail(Exception error)
        {
            fatal = true;
            notice = "Ошибка стенда: " + error.GetType().Name + " — " + error.Message +
                ". Данные не объявлены достоверными.";
            Debug.LogError(error);
        }

        private void ShowCapture(CaptureResult result)
        {
            notice = result.Code switch
            {
                CaptureCode.AwaitingBaseline => "Начато. Ожидаем первое реальное событие датчика; измерения ещё нет.",
                CaptureCode.BaselineStored => "Реальный baseline сохранён. Теперь измеряем только доказанную разность.",
                CaptureCode.ReadingStored => "Новое событие датчика сохранено.",
                CaptureCode.NoNewReading => "Нового события датчика нет; checkpoint не добавлен.",
                CaptureCode.Completed => "Сегмент завершён.",
                CaptureCode.Gap => "Сегмент закрыт с разрывом: " + result.GapReason,
                CaptureCode.CapabilityUnavailable => "Измерение недоступно: " + AvailabilityText(result.Availability),
                CaptureCode.CarrierBusy => "Сначала завершите активный или прежний сегмент.",
                CaptureCode.InterruptedPriorCapture => "После перезапуска интервал не доказан.",
                _ => "Нет активного измерения."
            };
        }

        private static string PhaseText(string phase) => phase switch
        {
            "AwaitingBaseline" => "ожидание baseline",
            "Measuring" => "измерение",
            "Completed" => "завершён",
            "Gap" => "разрыв",
            _ => "неизвестно"
        };

        private static string AvailabilityText(CounterAvailability value) => value switch
        {
            CounterAvailability.Ready => "готов",
            CounterAvailability.AwaitingEvent => "ожидание события",
            CounterAvailability.PermissionRequired => "нужно разрешение",
            CounterAvailability.SensorUnavailable => "датчика нет",
            CounterAvailability.BootUnavailable => "нет счётчика загрузок",
            CounterAvailability.UnsupportedPlatform => "платформа не поддерживается",
            CounterAvailability.InvalidReading => "некорректное показание",
            _ => "ошибка Android-моста"
        };
    }
}
