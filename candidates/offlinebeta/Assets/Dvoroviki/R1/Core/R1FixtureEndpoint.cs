#nullable enable
using System;
namespace Dvoroviki.R1.Client
{
    public static class R1FixtureEndpoint
    {
        public static Uri Current
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return new Uri("http://127.0.0.1:18314"); // Conditional phone fixture, never the new PC database.
#else
                return new Uri("http://127.0.0.1:18314"); // C04 PC fixture only; old profile audience remains unchanged.
#endif
            }
        }
    }
}
