#nullable enable
using System;

namespace Dvoroviki.R1.Client
{
    public enum InternalChannelPhase { Local, Connecting, Connected, Refused, Expired }

    // UI ownership only. This never grants transport or operator authority.
    public sealed class InternalChannelFlow
    {
        public long Generation { get; private set; }
        public string Slot { get; private set; } = "";
        public InternalChannelPhase Phase { get; private set; } = InternalChannelPhase.Local;
        public long BeginConnection(string slot)
        {
            if (slot != "A" && slot != "B") throw new ArgumentException("Unknown local slot.", nameof(slot));
            if (Phase == InternalChannelPhase.Connecting) throw new InvalidOperationException("Connection already pending.");
            Slot = slot; Generation++; Phase = InternalChannelPhase.Connecting; return Generation;
        }
        public bool IsCurrent(long generation) => generation == Generation;
        public void Confirm(long generation, string slot)
        {
            if (!IsCurrent(generation) || Slot != slot || Phase != InternalChannelPhase.Connecting)
                throw new OperationCanceledException("Superseded channel connection.");
            Phase = InternalChannelPhase.Connected;
        }
        public void Leave(InternalChannelPhase reason = InternalChannelPhase.Local)
        {
            if (reason == InternalChannelPhase.Connecting || reason == InternalChannelPhase.Connected)
                throw new ArgumentException("Leave requires a local state.", nameof(reason));
            Generation++; Phase = reason;
        }
    }
}
