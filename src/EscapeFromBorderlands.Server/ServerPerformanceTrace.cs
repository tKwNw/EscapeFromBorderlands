using System;

namespace EscapeFromBorderlands.Server;

// Inert interfaces retained by release gameplay paths. No recording state,
// counters, timing buffers, logging sinks or file exports are present.
internal static class ServerPerformanceTrace
{
    internal static void Bind(Action<string> logger)
    {
    }
    internal static Timing Measure(string stage) => default;

    internal readonly struct Timing : IDisposable
    {
        public Timing(string stage, long start)
        {
        }
        public void Dispose()
        {
        }
        internal void Complete(int items, int changed)
        {
        }
    }
}
