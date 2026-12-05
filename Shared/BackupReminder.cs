using System;

namespace BlazorApp.Shared
{
    /// <summary>When to remind the user to export a backup of their on-device data.</summary>
    public static class BackupReminder
    {
        public static readonly TimeSpan Interval = TimeSpan.FromDays(30);

        /// <summary>
        /// True when items exist and 30 days have passed since the last export (or, with no export, since items
        /// were first stored on this device), and the reminder wasn't dismissed in the last 30 days.
        /// </summary>
        public static bool ShouldShow(AppSettings settings, bool hasItems, DateTime utcNow)
        {
            if (!hasItems)
                return false;

            var baseline = settings.LastExportUtc ?? settings.FirstItemsStoredUtc;
            if (baseline is null || utcNow - baseline.Value < Interval)
                return false;

            if (settings.BackupReminderDismissedUtc is { } dismissed && utcNow - dismissed < Interval)
                return false;

            return true;
        }
    }
}
