using System;

namespace Dvoroviki.ReceiptPrototype
{
    internal interface IPrototypeClock
    {
        DateTimeOffset UtcNow { get; }
    }

    internal sealed class SystemPrototypeClock : IPrototypeClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    internal sealed class ManualPrototypeClock : IPrototypeClock
    {
        private readonly object gate = new object();
        private DateTimeOffset utcNow;

        internal ManualPrototypeClock(DateTimeOffset initialUtcNow)
        {
            utcNow = initialUtcNow.ToUniversalTime();
        }

        public DateTimeOffset UtcNow
        {
            get { lock (gate) return utcNow; }
        }

        internal void SetUtcNow(DateTimeOffset value)
        {
            lock (gate) utcNow = value.ToUniversalTime();
        }
    }
}
