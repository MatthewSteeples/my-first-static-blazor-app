using System;

namespace BlazorApp.Shared
{
    /// <summary>
    /// When to delete the localStorage copies of tracked items left behind by the move to IndexedDB. They are
    /// kept for a while as a fallback (for example if an older build is redeployed), then removed.
    /// </summary>
    public static class LegacyStorageCleanup
    {
        public const int RetentionMonths = 3;

        /// <summary>The localStorage key prefix of the old per-item entries (<c>TrackedItem{Id}</c>).</summary>
        public const string KeyPrefix = nameof(TrackedItem);

        /// <summary>True when migration happened at least three calendar months ago and the copies haven't been removed yet.</summary>
        public static bool IsDue(DateTime? migratedAtUtc, bool alreadyRemoved, DateTime utcNow) =>
            !alreadyRemoved
            && migratedAtUtc is { } migrated
            && utcNow >= migrated.AddMonths(RetentionMonths);
    }
}
