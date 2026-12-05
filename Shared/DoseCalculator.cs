using System;
using System.Collections.Generic;
using System.Linq;

namespace BlazorApp.Shared
{
    /// <summary>
    /// The single implementation of the safety-critical limit logic (status, safety timestamps,
    /// next due and projections). Every list of safety timestamps passed in MUST be sorted
    /// ascending; results never depend on the order doses were recorded in.
    /// </summary>
    public static class DoseCalculator
    {
        public static List<Target> Eligible(IEnumerable<Target> targets) =>
            (targets ?? []).Where(t => t.Qty > 0 && t.Frequency > TimeSpan.Zero).ToList();

        /// <summary>The longest eligible limit window, or zero when there are none.</summary>
        public static TimeSpan LongestWindow(IEnumerable<Target> targets)
        {
            var eligible = Eligible(targets);
            return eligible.Count == 0 ? TimeSpan.Zero : eligible.Max(t => t.Frequency);
        }

        public static List<DateTime> Sorted(IEnumerable<DateTime> timestamps)
        {
            var list = timestamps.ToList();
            list.Sort();
            return list;
        }

        public static StatusEnum GetStatus(Target target, DateTime now, IReadOnlyList<DateTime> sortedSafety)
        {
            // Strictly later than now - Frequency.
            var count = sortedSafety.Count - UpperBound(sortedSafety, now - target.Frequency);

            if (count < target.Qty)
                return StatusEnum.Ok;

            return count == target.Qty ? StatusEnum.AtLimit : StatusEnum.OverLimit;
        }

        public static StatusEnum GetStatus(IReadOnlyList<Target> eligible, DateTime now, IReadOnlyList<DateTime> sortedSafety)
        {
            if (eligible.Count == 0)
                return StatusEnum.Ok;

            return eligible.Select(t => GetStatus(t, now, sortedSafety)).Max();
        }

        public static DateTime GetEarliestOccurrence(Target target, DateTime now, IReadOnlyList<DateTime> sortedSafety)
        {
            // At or after now - Frequency, earliest first.
            var start = LowerBound(sortedSafety, now - target.Frequency);
            var count = sortedSafety.Count - start;

            if (count < target.Qty)
                return now;

            // Exactly Qty: the earliest of them. More than Qty: position count - Qty. Both are this index.
            return sortedSafety[start + count - target.Qty].Add(target.Frequency);
        }

        public static DateTime GetSpacedOccurrence(Target target, DateTime now, IReadOnlyList<DateTime> sortedSafety)
        {
            // Strictly later than now - Frequency, earliest first.
            var start = UpperBound(sortedSafety, now - target.Frequency);
            var count = sortedSafety.Count - start;

            if (count == 0)
                return now;

            if (count < target.Qty)
            {
                // The earliest relevant dose at or before now (DateTime.MinValue when none, as before).
                var earliest = sortedSafety[start] <= now ? sortedSafety[start] : default;
                var proRata = TimeSpan.FromMilliseconds((target.Frequency.TotalMilliseconds / target.Qty) * count);
                var spaced = earliest.Add(proRata);

                return spaced > now ? spaced : now;
            }

            return sortedSafety[start + count - target.Qty].Add(target.Frequency);
        }

        /// <summary>The safety timestamp for a dose taken at <paramref name="actual"/>, given the safety timestamps of doses taken strictly before it.</summary>
        public static DateTime ComputeSafety(IReadOnlyList<Target> eligible, DateTime actual, IReadOnlyList<DateTime> sortedEarlierSafety)
        {
            if (eligible.Count == 0)
                return actual;

            return eligible.Select(t => GetEarliestOccurrence(t, actual, sortedEarlierSafety)).Max();
        }

        /// <summary>The next due time, or null when there are no eligible limits.</summary>
        public static DateTime? GetNextDue(IReadOnlyList<Target> eligible, DateTime now, IEnumerable<DateTime> sortedSafety)
        {
            foreach (var next in GetFutureOccurrences(eligible, now, 1, sortedSafety))
                return next;
            return null;
        }

        public static IEnumerable<DateTime> GetFutureOccurrences(IReadOnlyList<Target> eligible, DateTime now, int count, IEnumerable<DateTime> sortedSafety)
        {
            if (eligible.Count == 0)
                yield break;

            var past = sortedSafety.ToList();

            for (var i = 0; i < count; i++)
            {
                var next = eligible.Select(t => GetEarliestOccurrence(t, now, past)).Max();

                if (next == now && eligible.All(a => a.Qty > 1))
                    next = eligible.Select(t => GetSpacedOccurrence(t, now, past)).Max();

                yield return next;
                InsertSorted(past, next);
            }
        }

        public static IEnumerable<DateTime> GetFutureSpacedOccurrences(IReadOnlyList<Target> eligible, DateTime now, int count, IEnumerable<DateTime> sortedSafety)
        {
            if (eligible.Count == 0)
                yield break;

            var past = sortedSafety.ToList();
            var next = now;

            for (var i = 0; i < count; i++)
            {
                var from = next;
                next = eligible.Select(t => GetSpacedOccurrence(t, from, past)).Max();

                yield return next;
                InsertSorted(past, next);
            }
        }

        /// <summary>
        /// Recalculates every safety timestamp in one pass. <paramref name="sortedByActual"/> must be
        /// ordered by actual timestamp. Each dose only sees doses with a strictly earlier actual time,
        /// so doses recorded at the same instant don't push each other back.
        /// </summary>
        public static void RecomputeSafety(IReadOnlyList<Target> eligible, IReadOnlyList<Occurrence> sortedByActual, int startIndex = 0)
        {
            if (eligible.Count == 0)
            {
                for (var i = startIndex; i < sortedByActual.Count; i++)
                    sortedByActual[i].SafetyTimestamp = sortedByActual[i].ActualTimestamp;
                return;
            }

            var longest = eligible.Max(t => t.Frequency);

            // Safety timestamps of earlier doses that can still matter, sorted ascending.
            var window = new List<DateTime>();
            for (var i = 0; i < startIndex; i++)
                InsertSorted(window, sortedByActual[i].SafetyTimestamp);

            var index = startIndex;
            while (index < sortedByActual.Count)
            {
                var actual = sortedByActual[index].ActualTimestamp;

                // Anything earlier than actual - longest is outside every window now and for every later dose.
                var drop = LowerBound(window, actual - longest);
                if (drop > 0)
                    window.RemoveRange(0, drop);

                // Doses at the same instant all see the same earlier window.
                var groupEnd = index;
                while (groupEnd < sortedByActual.Count && sortedByActual[groupEnd].ActualTimestamp == actual)
                {
                    sortedByActual[groupEnd].SafetyTimestamp = ComputeSafety(eligible, actual, window);
                    groupEnd++;
                }

                for (var i = index; i < groupEnd; i++)
                    InsertSorted(window, sortedByActual[i].SafetyTimestamp);

                index = groupEnd;
            }
        }

        /// <summary>Inserts after any equal values, keeping the list sorted.</summary>
        public static void InsertSorted(List<DateTime> sorted, DateTime value) =>
            sorted.Insert(UpperBound(sorted, value), value);

        /// <summary>Index of the first element &gt;= value.</summary>
        public static int LowerBound(IReadOnlyList<DateTime> sorted, DateTime value)
        {
            int lo = 0, hi = sorted.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) >>> 1;
                if (sorted[mid] < value) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>Index of the first element &gt; value.</summary>
        public static int UpperBound(IReadOnlyList<DateTime> sorted, DateTime value)
        {
            int lo = 0, hi = sorted.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) >>> 1;
                if (sorted[mid] <= value) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
    }
}
