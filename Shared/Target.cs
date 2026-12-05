using System;
using System.Collections.Generic;

namespace BlazorApp.Shared
{
    public partial class Target
    {
        public int Qty { get; set; }
        public TimeSpan Frequency { get; set; }

        // These accept doses in any order; DoseCalculator works on them sorted by safety timestamp.

        public StatusEnum GetStatus(DateTime now, IEnumerable<DateTime> pastOccurrences) =>
            DoseCalculator.GetStatus(this, now, DoseCalculator.Sorted(pastOccurrences));

        public DateTime GetEarliestOccurrence(DateTime now, IEnumerable<DateTime> pastOccurrences) =>
            DoseCalculator.GetEarliestOccurrence(this, now, DoseCalculator.Sorted(pastOccurrences));

        public DateTime GetSpacedOccurrence(DateTime now, IEnumerable<DateTime> pastOccurrences) =>
            DoseCalculator.GetSpacedOccurrence(this, now, DoseCalculator.Sorted(pastOccurrences));
    }
}
