using System;
using System.Collections.Generic;

namespace BlazorApp.Shared
{
    /// <summary>What ordering and reminder planning need from an item, whether full (<see cref="TrackedItem"/>) or summarised (<see cref="ItemSummary"/>).</summary>
    public interface IDoseView
    {
        Guid Id { get; }
        bool Favourite { get; }
        bool RemindWhenDue { get; }

        /// <summary>The latest actual dose time, or null when never tracked.</summary>
        DateTime? LastActualTimestamp { get; }

        IEnumerable<DateTime> GetFutureOccurrences(DateTime now, int count);
        IEnumerable<DateTime> GetFutureSpacedOccurrences(DateTime now, int count);
    }
}
