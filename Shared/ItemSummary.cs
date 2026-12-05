using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace BlazorApp.Shared
{
    /// <summary>A dose in compact form for storage and JS interop.</summary>
    public sealed class StoredOccurrence
    {
        [JsonPropertyName("a")]
        public DateTime Actual { get; set; }

        [JsonPropertyName("s")]
        public DateTime Safety { get; set; }

        [JsonPropertyName("u")]
        public decimal? StockUsed { get; set; }

        /// <summary>Actual time in milliseconds since 1970 (UTC), used only to index and range-query doses in storage.</summary>
        [JsonPropertyName("t")]
        public long SortKey => ToUnixMilliseconds(Actual);

        /// <summary>Milliseconds since 1970 for a stored UTC time (an unspecified kind is treated as UTC).</summary>
        public static long ToUnixMilliseconds(DateTime utc) =>
            new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

        public static StoredOccurrence From(Occurrence o) =>
            new() { Actual = o.ActualTimestamp, Safety = o.SafetyTimestamp, StockUsed = o.StockUsed };

        public Occurrence ToOccurrence() =>
            new() { ActualTimestamp = Actual, SafetyTimestamp = Safety, StockUsed = StockUsed };
    }

    /// <summary>
    /// An item's settings plus what the Home page needs without reading its full history: the latest
    /// dose, totals, and every recent dose that status and next due can depend on.
    /// </summary>
    /// <remarks>
    /// <see cref="Recent"/> holds every dose with a safety timestamp at or after <see cref="WindowStart"/>,
    /// plus at least the newest <see cref="MinRecent"/>. WindowStart is set when the summary is written to
    /// min(write time, latest dose) minus the longest limit window, so any evaluation at a later time only
    /// needs doses that are in <see cref="Recent"/>. <see cref="CoversEvaluationAt"/> detects the clock
    /// having gone backwards.
    /// </remarks>
    public sealed class ItemSummary : IDoseView
    {
        public const int MinRecent = 5;

        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string Category { get; set; }
        public bool Favourite { get; set; }
        public bool RemindWhenDue { get; set; }
        public List<Target> Targets { get; set; } = [];
        public decimal? DefaultStockUsage { get; set; }
        public List<StockAcquisition> StockAcquisitions { get; set; } = [];
        public List<TimeOnly> Schedule { get; set; } = [];

        public DateTime? LastActual { get; set; }
        public int Count { get; set; }
        public decimal TotalStockUsed { get; set; }
        public DateTime WindowStart { get; set; }

        /// <summary>Recent doses ordered by actual timestamp (oldest first).</summary>
        public List<StoredOccurrence> Recent { get; set; } = [];

        [JsonIgnore]
        public DateTime? LastActualTimestamp => LastActual;

        [JsonIgnore]
        public bool HasOccurrences => Count > 0;

        public static ItemSummary FromTrackedItem(TrackedItem item, DateTime utcNow)
        {
            var summary = new ItemSummary();
            summary.CopySettingsFrom(item);

            var occurrences = item.SortedByActual();
            summary.Count = occurrences.Count;
            summary.TotalStockUsed = occurrences.Sum(o => o.StockUsed ?? 0);
            summary.LastActual = occurrences.Count == 0 ? null : occurrences[^1].ActualTimestamp;
            summary.Recent = occurrences.Select(StoredOccurrence.From).ToList();
            summary.Trim(utcNow);
            return summary;
        }

        /// <summary>Copies the user-editable settings (not the history) from a full item.</summary>
        public void CopySettingsFrom(TrackedItem item)
        {
            Id = item.Id;
            Name = item.Name ?? "";
            Category = item.Category;
            Favourite = item.Favourite;
            RemindWhenDue = item.RemindWhenDue;
            Targets = item.Targets ?? [];
            DefaultStockUsage = item.DefaultStockUsage;
            StockAcquisitions = item.StockAcquisitions ?? [];
            Schedule = item.Schedule ?? [];
        }

        /// <summary>Builds the full item from these settings and the complete history.</summary>
        public TrackedItem ToTrackedItem(IEnumerable<StoredOccurrence> allOccurrences) => new()
        {
            Id = Id,
            Name = Name,
            Category = Category,
            Favourite = Favourite,
            RemindWhenDue = RemindWhenDue,
            Targets = Targets,
            DefaultStockUsage = DefaultStockUsage,
            StockAcquisitions = StockAcquisitions,
            Schedule = Schedule,
            PastOccurrences = allOccurrences.Select(o => o.ToOccurrence()).ToList(),
        };

        /// <summary>True when a dose at <paramref name="actual"/> can be added from <see cref="Recent"/> alone (it is not back-dated).</summary>
        public bool CanAppend(DateTime actual) => LastActual is null || actual >= LastActual.Value;

        /// <summary>
        /// Records a dose that is not back-dated (see <see cref="CanAppend"/>), computing its safety timestamp
        /// from <see cref="Recent"/>, and returns it.
        /// </summary>
        public StoredOccurrence AppendOccurrence(DateTime actual, decimal? stockUsed, DateTime utcNow)
        {
            if (!CanAppend(actual))
                throw new InvalidOperationException("Back-dated doses need the full history around them.");

            var earlier = DoseCalculator.Sorted(Recent.Where(o => o.Actual < actual).Select(o => o.Safety));
            var occurrence = new StoredOccurrence
            {
                Actual = actual,
                Safety = DoseCalculator.ComputeSafety(DoseCalculator.Eligible(Targets), actual, earlier),
                StockUsed = stockUsed,
            };

            Recent.Add(occurrence);
            Count++;
            TotalStockUsed += stockUsed ?? 0;
            LastActual = actual;
            Trim(utcNow);
            return occurrence;
        }

        /// <summary>
        /// False when the device clock is earlier than this summary allows for, in which case the doses from
        /// <see cref="RequiredHistoryStart"/> must be read from storage before calculating.
        /// </summary>
        public bool CoversEvaluationAt(DateTime utcNow) => RequiredHistoryStart(utcNow) >= WindowStart;

        /// <summary>The earliest safety timestamp that can affect a calculation at <paramref name="utcNow"/>.</summary>
        public DateTime RequiredHistoryStart(DateTime utcNow)
        {
            var longest = DoseCalculator.LongestWindow(Targets);
            return longest == TimeSpan.Zero ? DateTime.MaxValue : utcNow - longest;
        }

        public StatusEnum GetStatus(DateTime now) =>
            DoseCalculator.GetStatus(DoseCalculator.Eligible(Targets), now, SortedRecentSafety());

        public DateTime? GetNextDue(DateTime now) =>
            DoseCalculator.GetNextDue(DoseCalculator.Eligible(Targets), now, SortedRecentSafety());

        public IEnumerable<DateTime> GetFutureOccurrences(DateTime now, int count) =>
            DoseCalculator.GetFutureOccurrences(DoseCalculator.Eligible(Targets), now, count, SortedRecentSafety());

        public IEnumerable<DateTime> GetFutureSpacedOccurrences(DateTime now, int count) =>
            DoseCalculator.GetFutureSpacedOccurrences(DoseCalculator.Eligible(Targets), now, count, SortedRecentSafety());

        public decimal CalculateCurrentStockLevel() =>
            (StockAcquisitions ?? []).Sum(sa => sa.Quantity) - TotalStockUsed;

        /// <summary>The newest doses first, for the card's history list.</summary>
        public IEnumerable<StoredOccurrence> NewestFirst() => Enumerable.Reverse(Recent);

        private List<DateTime> SortedRecentSafety() => DoseCalculator.Sorted(Recent.Select(o => o.Safety));

        private void Trim(DateTime utcNow)
        {
            Recent = Recent.OrderBy(o => o.Actual).ToList();
            var longest = DoseCalculator.LongestWindow(Targets);

            if (longest == TimeSpan.Zero)
            {
                // No limits: nothing to calculate, keep enough for the card's history list.
                WindowStart = DateTime.MaxValue;
                Recent = Recent.Skip(Math.Max(0, Recent.Count - MinRecent)).ToList();
                return;
            }

            var reference = LastActual is { } last && last < utcNow ? last : utcNow;
            WindowStart = reference - longest;

            var keepFrom = Math.Max(0, Recent.Count - MinRecent);
            Recent = Recent.Where((o, i) => i >= keepFrom || o.Safety >= WindowStart).ToList();
        }
    }
}
