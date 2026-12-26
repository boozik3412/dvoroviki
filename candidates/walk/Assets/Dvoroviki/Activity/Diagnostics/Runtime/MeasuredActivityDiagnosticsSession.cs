#nullable enable
using System;
using System.IO;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.Activity.Diagnostics
{
    /// <summary>Adult-only local diagnostics. No reward, online lease or synthetic step source.</summary>
    public sealed class MeasuredActivityDiagnosticsSession
    {
        private readonly MeasuredActivityRecorder recorder;
        private readonly MeasuredActivityTimingProvenance? timing;
        private SyntheticCarrier selectedCarrier = SyntheticCarrier.A;

        public MeasuredActivityDiagnosticsSession(MeasuredActivityRecorder recorder,
            MeasuredActivityTimingProvenance? timing = null)
        {
            this.recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
            this.timing = timing;
            Capability = recorder.Capability();
        }

        public SyntheticCarrier SelectedCarrier => selectedCarrier;
        public CounterAvailability Capability { get; private set; }
        public CaptureResult? LastCapture { get; private set; }
        public bool HasUnclosedPriorSegment => recorder.HasUnclosedPriorSegment;
        public LocalActivityJournal Journal => recorder.ReadJournal();
        public bool HasActiveSegment => Journal.active_segment_id.Length != 0;

        public static MeasuredActivityDiagnosticsSession CreateProduction()
        {
            string root = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "DvorovikiActivity-local-v1"));
            var provenance = new MeasuredActivityTimingProvenance(new MeasuredActivityStore(root));
            return new MeasuredActivityDiagnosticsSession(MeasuredActivityFactory.CreateProduction(provenance.Observe), provenance);
        }

        public DiagnosticTimingSnapshot TimingSnapshot(LocalActivityJournal snapshot) =>
            timing?.Snapshot(snapshot, recorder.DiagnosticObserverFailed) ?? new DiagnosticTimingSnapshot();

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
