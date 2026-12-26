#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using Dvoroviki.ActivityDelivery.Client;
using Dvoroviki.Headquarters.Client;

namespace Dvoroviki.WalkConsumer.Client
{
    /// <summary>Visible INTERNAL state, never a wallet or real-profile projection.</summary>
    public sealed class WalkConsumerState
    {
        internal WalkConsumerState(SyntheticProfileSlot slot, ActivityDeliveryPhase phase,
            CounterAvailability capability, CaptureResult? capture, ActivityReceiptView? receipt,
            string text, bool busy, bool canStart, bool canFinish, bool canSync,
            bool canSwitchProfile, Guid eventId)
        {
            Slot = slot; Phase = phase; Capability = capability; Capture = capture;
            Receipt = receipt; Text = text; Busy = busy; CanStart = canStart;
            CanFinish = canFinish; CanSync = canSync;
            CanSwitchProfile = canSwitchProfile; EventId = eventId;
        }
        public SyntheticProfileSlot Slot { get; }
        public ActivityDeliveryPhase Phase { get; }
        public CounterAvailability Capability { get; }
        public CaptureResult? Capture { get; }
        public ActivityReceiptView? Receipt { get; }
        public string Text { get; }
        public bool Busy { get; }
        public bool CanStart { get; }
        public bool CanFinish { get; }
        public bool CanSync { get; }
        public bool CanSwitchProfile { get; }
        public Guid EventId { get; }
        public string Boundary => "INTERNAL / SYNTHETIC";
    }

    /// <summary>One synthetic G3 route over the accepted recorder and delivery journals.</summary>
    public sealed class WalkConsumerController
    {
        private readonly MeasuredActivityRecorder recorder;
        private readonly ActivityDeliveryCoordinator delivery;
        private readonly Func<bool> online;
        private readonly long syntheticRevision;
        private SyntheticProfileSlot slot;
        private CounterAvailability capability;
        private CaptureResult? lastCapture;
        private string localBlocker = string.Empty;
        private int busy;

        public WalkConsumerController(MeasuredActivityRecorder recorder,
            ActivityDeliveryJournalStore deliveryStore, IActivityDeliveryTransport transport,
            Func<bool> online, long syntheticRevision = 1, Func<Guid>? eventIds = null)
        {
            this.recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
            this.online = online ?? throw new ArgumentNullException(nameof(online));
            if (syntheticRevision != 1)
                throw new ArgumentOutOfRangeException(nameof(syntheticRevision),
                    "Only the exact INTERNAL revision-one fixture is supported.");
            this.syntheticRevision = syntheticRevision;
            delivery = new ActivityDeliveryCoordinator(recorder,
                deliveryStore ?? throw new ArgumentNullException(nameof(deliveryStore)),
                transport ?? throw new ArgumentNullException(nameof(transport)), eventIds);
            // Restore the validated persisted owner, not a user-requested profile switch.
            Guid owner = delivery.View().ProfileId;
            slot = owner == Guid.Empty || owner == ActivityDeliveryFixtures.ProfileA ? SyntheticProfileSlot.A :
                owner == ActivityDeliveryFixtures.ProfileB ? SyntheticProfileSlot.B :
                throw new InvalidOperationException("Unknown persisted synthetic walk owner.");
            capability = recorder.Capability();
        }

        public SyntheticProfileSlot Slot => slot;
        public bool IsBusy => Volatile.Read(ref busy) != 0;

        public static SyntheticCarrier CarrierFor(SyntheticProfileSlot selected) => selected switch
        {
            SyntheticProfileSlot.A => SyntheticCarrier.A,
            SyntheticProfileSlot.B => SyntheticCarrier.B,
            _ => throw new ArgumentOutOfRangeException(nameof(selected))
        };

        public bool CanSwitchProfile()
        {
            if (IsBusy) return false;
            ActivityDeliveryPhase phase = delivery.View().Phase;
            return phase == ActivityDeliveryPhase.Empty || phase == ActivityDeliveryPhase.Acknowledged;
        }

        public void SelectProfile(SyntheticProfileSlot selected)
        {
            _ = CarrierFor(selected);
            if (!CanSwitchProfile()) throw new InvalidOperationException(
                "The current synthetic walk must be resolved before switching carriers.");
            slot = selected;
            localBlocker = string.Empty;
        }

        public CounterAvailability ProbeCapability()
        {
            capability = recorder.Capability();
            return capability;
        }

        /// <summary>Call only after an explicit explanation and permission button press.</summary>
        public CounterAvailability RequestPermission()
        {
            if (IsBusy || delivery.View().Phase != ActivityDeliveryPhase.Empty)
                throw new InvalidOperationException("Permission belongs before the single walk start.");
            capability = recorder.RequestPermission();
            return capability;
        }

        public WalkConsumerState Snapshot()
        {
            ActivityDeliveryView view = delivery.View();
            bool activeBusy = IsBusy;
            bool connected = online();
            Guid expected = ActivityDeliveryFixtures.ProfileFor(CarrierFor(slot));
            bool foreign = view.ProfileId != Guid.Empty && view.ProfileId != expected;
            ActivityReceiptView? receipt = foreign ? null : view.Receipt;
            bool canStart = !activeBusy && !foreign && connected &&
                capability == CounterAvailability.Ready && view.Phase == ActivityDeliveryPhase.Empty;
            bool canFinish = !activeBusy && !foreign && view.Phase == ActivityDeliveryPhase.Capturing;
            bool canSync = !activeBusy && !foreign && connected &&
                view.Phase == ActivityDeliveryPhase.PendingSend;
            return new WalkConsumerState(slot, view.Phase, capability, lastCapture, receipt,
                Text(view, foreign, connected, activeBusy, receipt), activeBusy, canStart,
                canFinish, canSync, !activeBusy &&
                    (view.Phase == ActivityDeliveryPhase.Empty ||
                     view.Phase == ActivityDeliveryPhase.Acknowledged), view.EventId);
        }

        public async Task<WalkConsumerState> BeginAsync()
        {
            Enter();
            try
            {
                ActivityDeliveryView view = delivery.View();
                if (view.Phase != ActivityDeliveryPhase.Empty)
                    throw new InvalidOperationException("Only one INTERNAL walk cycle is supported.");
                if (!online())
                    localBlocker = "Для новой прогулки нужна связь";
                else
                {
                    capability = recorder.Capability();
                    if (capability != CounterAvailability.Ready)
                        localBlocker = "Датчик или разрешение пока недоступны";
                    else
                    {
                        localBlocker = string.Empty;
                        await delivery.BeginAsync(CarrierFor(slot), syntheticRevision, online: true);
                    }
                }
            }
            finally { Leave(); }
            return Snapshot();
        }

        public CaptureResult ReadSensor()
        {
            Enter();
            try
            {
                lastCapture = delivery.ReadSensor();
                capability = lastCapture.Availability;
                return lastCapture;
            }
            finally { Leave(); }
        }

        public WalkConsumerState FinishToPending()
        {
            Enter();
            try
            {
                delivery.FinishToPending(); // Durable request before any later network attempt.
            }
            finally { Leave(); }
            return Snapshot();
        }

        public async Task<WalkConsumerState> SyncAsync()
        {
            Enter();
            try
            {
                await delivery.SyncAsync(online());
            }
            finally { Leave(); }
            return Snapshot();
        }

        private void Enter()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
                throw new InvalidOperationException("The synthetic walk operation is busy.");
        }

        private void Leave() => Volatile.Write(ref busy, 0);

        private string Text(ActivityDeliveryView view, bool foreign, bool connected,
            bool activeBusy, ActivityReceiptView? receipt)
        {
            if (foreign) return "Итог принадлежит другому тестовому профилю; новый цикл недоступен";
            if (view.Phase == ActivityDeliveryPhase.StartUnknown ||
                view.Phase == ActivityDeliveryPhase.StartPending)
                return activeBusy ? "Подтверждаем тестовый старт…" :
                    "Старт не подтверждён. Новая прогулка заблокирована";
            if (view.Phase == ActivityDeliveryPhase.PendingSend)
                return connected ? "Сохранено, можно повторить отправку того же итога" :
                    "Сохранено, ждём связь";
            if (view.Phase == ActivityDeliveryPhase.Acknowledged)
                return receipt?.Status == "pending_review" ?
                    "Квитанция на проверке · +0 XP · +0 Искр" :
                    "Квитанция получена; новый цикл пока недоступен";
            if (view.Phase == ActivityDeliveryPhase.Capturing)
                return "СИНТЕТИЧЕСКИЙ ТЕСТ · измерение " +
                    (lastCapture?.Segment?.measured_steps ?? 0) + " шагов";
            if (view.Phase == ActivityDeliveryPhase.CaptureBlocked ||
                view.Phase == ActivityDeliveryPhase.MappingHeld ||
                view.Phase == ActivityDeliveryPhase.TerminalError)
                return "Итог требует проверки · без местного начисления";
            if (view.Phase == ActivityDeliveryPhase.LeaseReady)
                return "Lease подтверждён; проверяем датчик";
            if (activeBusy) return "Проверяем начало прогулки…";
            if (localBlocker.Length != 0) return localBlocker;
            if (!connected) return "Для новой прогулки нужна связь";
            if (capability == CounterAvailability.PermissionRequired)
                return "Нужно отдельное разрешение на активность";
            if (capability != CounterAvailability.Ready)
                return "Датчик недоступен: " + capability;
            return "ТЕСТОВЫЙ ПРОФИЛЬ " + slot + " · можно начать";
        }
    }
}
