using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace BlazorApp.Shared.Comparers
{
    public class TrackedItemComparerDescending(DateTime referenceTime) : IComparer<IDoseView>
    {
        private readonly TrackedItemComparer _comparer = new(referenceTime);

        public int Compare(IDoseView? x, IDoseView? y)
        {
            return 0 - _comparer.Compare(x, y);
        }
    }

    /// <summary>
    /// Orders items for the Home page and Grid. Works on full items or summaries. Each item's next due
    /// time is computed once per comparer, not on every comparison.
    /// </summary>
    public class TrackedItemComparer(DateTime referenceTime) : IComparer<IDoseView>
    {
        private readonly ConditionalWeakTable<IDoseView, object> _nextDue = new();

        public int Compare(IDoseView? x, IDoseView? y)
        {
            if (x == null && y == null)
                return 0;

            if (x == null)
                return -1;

            if (y == null)
                return 1;

            if (x.Favourite && y.Favourite is false)
            {
                return 1;
            }
            else if (y.Favourite && x.Favourite is false)
            {
                return -1;
            }

            var lastX = x.LastActualTimestamp;
            var lastY = y.LastActualTimestamp;

            if (lastX is not null)
            {
                if (lastY is not null)
                {
                    var diff = lastX.Value - lastY.Value;

                    if (diff > TimeSpan.FromDays(1))
                    {
                        return 1;
                    }
                    else if (diff < TimeSpan.FromDays(-1))
                    {
                        return -1;
                    }
                    else
                    {
                        return 0 - NextDue(x).CompareTo(NextDue(y)); //Intentionally reversed as we want the next occurrence to be top of the list
                    }
                }
                else
                {
                    return 1;
                }
            }
            else if (lastY is not null)
            {
                return -1;
            }

            return 0;
        }

        private DateTime NextDue(IDoseView item) =>
            (DateTime)_nextDue.GetValue(item, i => i.GetFutureOccurrences(referenceTime, 1).DefaultIfEmpty(DateTime.MaxValue).First());
    }
}
