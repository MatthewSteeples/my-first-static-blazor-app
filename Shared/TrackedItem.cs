using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace BlazorApp.Shared
{
    public class TrackedItem : IDoseView
    {
        public TrackedItem() { }
        public TrackedItem(string name)
        {
            Name = name;
        }

        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public bool Favourite { get; set; }
        public bool RemindWhenDue { get; set; }
        public List<Occurrence> PastOccurrences { get; set; } = [];
        public List<Target> Targets { get; set; } = [];
        public decimal? DefaultStockUsage { get; set; }
        public List<StockAcquisition> StockAcquisitions { get; set; } = [];
        public List<TimeOnly> Schedule { get; set; } = [];

        [JsonIgnore]
        public DateTime? LastActualTimestamp =>
            PastOccurrences.Count == 0 ? null : PastOccurrences.Max(o => o.ActualTimestamp);

        private List<Target> EligibleTargets => DoseCalculator.Eligible(Targets);

        private List<DateTime> SortedSafetyTimestamps() =>
            DoseCalculator.Sorted(PastOccurrences.Select(o => o.SafetyTimestamp));

        public StatusEnum GetStatus(DateTime now) =>
            DoseCalculator.GetStatus(EligibleTargets, now, SortedSafetyTimestamps());

        public IEnumerable<DateTime> GetFutureOccurrences(DateTime now, int count) =>
            DoseCalculator.GetFutureOccurrences(EligibleTargets, now, count, SortedSafetyTimestamps());

        public IEnumerable<DateTime> GetFutureSpacedOccurrences(DateTime now, int count) =>
            DoseCalculator.GetFutureSpacedOccurrences(EligibleTargets, now, count, SortedSafetyTimestamps());

        public void AddOccurrence(DateTime timestamp) => AddOccurrence(timestamp, DefaultStockUsage);

        /// <summary>
        /// Adds a dose and recalculates the safety timestamps of any doses with a later actual time.
        /// <see cref="PastOccurrences"/> keeps recorded order; calculations use doses ordered by time.
        /// </summary>
        public void AddOccurrence(DateTime timestamp, decimal? stockUsed)
        {
            var eligible = EligibleTargets;

            var earlier = DoseCalculator.Sorted(PastOccurrences
                .Where(o => o.ActualTimestamp < timestamp)
                .Select(o => o.SafetyTimestamp));

            var occurrence = new Occurrence
            {
                ActualTimestamp = timestamp,
                SafetyTimestamp = DoseCalculator.ComputeSafety(eligible, timestamp, earlier),
                StockUsed = stockUsed
            };
            PastOccurrences.Add(occurrence);

            if (PastOccurrences.Any(o => o.ActualTimestamp > timestamp))
            {
                // Same objects as PastOccurrences, ordered by time (stable for equal times).
                var byActual = SortedByActual();
                DoseCalculator.RecomputeSafety(eligible, byActual, byActual.IndexOf(occurrence) + 1);
            }
        }

        /// <summary>Recalculates every safety timestamp under the current limits, in actual-time order.</summary>
        public void RecalculateAllSafetyTimestamps() =>
            DoseCalculator.RecomputeSafety(EligibleTargets, SortedByActual());

        /// <summary>The doses ordered by actual timestamp (stable for doses at the same instant).</summary>
        public List<Occurrence> SortedByActual() => PastOccurrences.OrderBy(o => o.ActualTimestamp).ToList();

        public decimal CalculateCurrentStockLevel() // Paabd
        {
            var totalAcquired = StockAcquisitions.Sum(sa => sa.Quantity);
            var totalUsed = PastOccurrences.Sum(po => po.StockUsed ?? 0);
            return totalAcquired - totalUsed;
        }
    }
}
