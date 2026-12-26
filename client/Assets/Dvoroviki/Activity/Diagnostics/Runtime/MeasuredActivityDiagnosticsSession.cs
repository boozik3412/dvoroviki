#nullable enable
using System;
using Dvoroviki.Activity.Client;

namespace Dvoroviki.Activity.Diagnostics
{
    /// <summary>Adult-only local diagnostics. No reward, online lease or synthetic step source.</summary>
    public sealed class MeasuredActivityDiagnosticsSession
    {
        private readonly MeasuredActivityRecorder recorder;
        private SyntheticCarrier selectedCarrier = SyntheticCarrier.A;

        public MeasuredActivityDiagnosticsSession(MeasuredActivityRecorder recorder)
        {
            this.recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
            Capability = recorder.Capability();
        }

        public SyntheticCarrier SelectedCarrier => selectedCarrier;
        public CounterAvailability Capability { get; private set; }
        public CaptureResult? LastCapture { get; private set; }
        public bool HasUnclosedPriorSegment => recorder.HasUnclosedPriorSegment;
        public LocalActivityJournal Journal => recorder.ReadJournal();
        public bool HasActiveSegment => Journal.active_segment_id.Length != 0;

        public bool SelectCarrier(SyntheticCarrier carrier)
        {
            if (!Enum.IsDefined(typeof(SyntheticCarrier), carrier))
                throw new ArgumentOutOfRangeException(nameof(carrier));
            if (HasActiveSegment) return false;
            selectedCarrier = carrier;
            return true;
        }

        public CounterAvailability RefreshCapability()
        {
            Capability = recorder.Capability();
            return Capability;
        }

        public CounterAvailability RequestPermission()
        {
            Capability = recorder.RequestPermission();
            return Capability;
        }

        public CaptureResult Start()
        {
            if (HasUnclosedPriorSegment || HasActiveSegment)
            {
                CaptureResult busy = new CaptureResult(CaptureCode.CarrierBusy, Capability,
                    HasUnclosedPriorSegment ? SegmentGapReason.ProcessRestartUnproven :
                    SegmentGapReason.None, null);
                LastCapture = busy;
                return busy;
            }
            CaptureResult result = recorder.Start(selectedCarrier);
            LastCapture = result;
            Capability = result.Availability;
            return result;
        }

        public CaptureResult Read()
        {
            CaptureResult result = recorder.Read();
            LastCapture = result;
            Capability = result.Availability;
            return result;
        }

        public CaptureResult Finish()
        {
            CaptureResult result = recorder.Finish();
            LastCapture = result;
            Capability = result.Availability;
            return result;
        }

        public CaptureResult CloseUnprovenAfterRestart()
        {
            CaptureResult result = recorder.CloseUnprovenAfterRestart();
            LastCapture = result;
            Capability = result.Availability;
            return result;
        }
    }
}
