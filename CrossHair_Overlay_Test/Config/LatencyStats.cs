using System;

namespace External_Crosshair_Overlay.Config
{
    // One fixed batch per condition. No allocation, sorting or UI work on Record.
    public sealed class LatencyStats
    {
        public const int Capacity = 100000;
        readonly long[] ticks = new long[Capacity];
        public int Count { get; private set; }

        public void Record(long elapsed)
        {
            if (elapsed >= 0 && Count < Capacity) ticks[Count++] = elapsed;
        }

        public int LastDelayMs { get; private set; }
        public long LastOvershoot { get; private set; }
        public long LastProcessing { get; private set; }

        // AC-046. Only the work on either side of a scheduled wait is processing.
        public void RecordDelayed(InputState.Entry entry, long wake, long end)
        {
            if (Count >= Capacity || entry.Due == 0 || wake < entry.Due || end < wake) return;
            LastDelayMs = entry.Delay;
            LastOvershoot = wake - entry.Due;
            LastProcessing = entry.InputTicks + end - wake;
            Record(LastProcessing);
        }

        public void Reset()
        {
            Count = LastDelayMs = 0;
            LastOvershoot = LastProcessing = 0;
        }

        public Result Measure(long frequency)
        {
            if (frequency <= 0) throw new ArgumentOutOfRangeException(nameof(frequency));
            if (Count == 0) return null;
            var sorted = new long[Count];
            Array.Copy(ticks, sorted, Count);
            Array.Sort(sorted);
            return new Result(sorted, frequency);
        }

        public sealed class Result
        {
            public readonly int Count, OverOne;
            public readonly double Mean, P50, P99, P999, P9999, Max;
            public readonly bool MeetsGoal;

            internal Result(long[] sorted, long frequency)
            {
                Count = sorted.Length;
                double total = 0;
                long limit = frequency / 1000;
                foreach (long t in sorted)
                {
                    total += t;
                    if (t > limit) OverOne++;
                }
                double unit = 1000.0 / frequency;
                Mean = total / Count * unit;
                P50 = sorted[Rank(5000)] * unit;
                P99 = sorted[Rank(9900)] * unit;
                P999 = sorted[Rank(9990)] * unit;
                P9999 = sorted[Rank(9999)] * unit;
                Max = sorted[Count - 1] * unit;
                MeetsGoal = sorted[Rank(9990)] <= limit;
            }

            // Nearest rank, one-based ceil converted to an array index.
            int Rank(int basisPoints) => (basisPoints * Count - 1) / 10000;
        }
    }
}
