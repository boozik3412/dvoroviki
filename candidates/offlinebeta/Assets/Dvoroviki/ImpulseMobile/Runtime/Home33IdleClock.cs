#nullable enable
using System;

namespace Dvoroviki.ImpulseMobile
{
    // Four-second authored B loop. Paused/hidden time is deliberately not accumulated.
    public sealed class Home33IdleClock
    {
        private double phase;
        private int ordinal = -1;
        public int Ordinal => ordinal;
        public bool Advance(double deltaSeconds, bool visible, bool paused, bool reducedEffects,
            out int next)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0d)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            next = ordinal;
            if (!visible || paused) return false;
            if (reducedEffects) phase = 0d;
            else if (ordinal >= 0) phase = (phase + deltaSeconds % 4d) % 4d;
            next = reducedEffects ? 0 : Math.Min(119, (int)(phase * 30d));
            if (next == ordinal) return false;
            ordinal = next;
            return true;
        }
        public void Reset() { phase = 0d; ordinal = -1; }
    }
}
