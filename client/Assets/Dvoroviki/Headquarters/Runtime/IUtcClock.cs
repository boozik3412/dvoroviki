#nullable enable
using System;

namespace Dvoroviki.Headquarters.Client
{
    public interface IUtcClock
    {
        DateTimeOffset UtcNow { get; }
    }

    public sealed class SystemUtcClock : IUtcClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }
}
