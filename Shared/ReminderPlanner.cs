using System;
using System.Collections.Generic;
using System.Linq;

namespace BlazorApp.Shared
{
    public sealed record PlannedReminder(Guid ItemId, DateTime DueAtUtc);

    /// <summary>
    /// Works out when each opted-in item should be reminded. Reads the spaced projection only;
    /// it never changes limit, safety-timestamp or next-due logic.
    /// </summary>
    public static class ReminderPlanner
    {
        public static IReadOnlyList<PlannedReminder> Plan(IEnumerable<TrackedItem> items, DateTime utcNow)
        {
            var result = new List<PlannedReminder>();

            foreach (var item in items)
            {
                if (item is null || item.RemindWhenDue is false)
                    continue;

                // Empty when the item has no eligible limits.
                var spaced = item.GetFutureSpacedOccurrences(utcNow, 1).ToList();
                if (spaced.Count == 0)
                    continue;

                var dueAt = spaced[0];
                if (dueAt <= utcNow)
                    continue;

                result.Add(new PlannedReminder(item.Id, dueAt));
            }

            return result;
        }

        /// <summary>True when any item has reminders turned on, whether or not one is currently scheduled.</summary>
        public static bool AnyActive(IEnumerable<TrackedItem> items) => items.Any(i => i?.RemindWhenDue == true);
    }
}
