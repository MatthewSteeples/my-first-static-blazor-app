using BlazorApp.Shared;

namespace Shared.Tests.Legacy;

/// <summary>
/// Frozen copy of the dose logic from TrackedItem/Target before the IndexedDB change.
/// Test oracle only: do not "fix" it. It works on doses in stored (insertion) order.
/// </summary>
public sealed class LegacyDoseLogic
{
    public LegacyDoseLogic(IEnumerable<Target> targets)
    {
        Targets = targets.ToList();
    }

    public List<Target> Targets { get; }
    public List<Occurrence> PastOccurrences { get; } = [];

    private List<Target> Eligible => Targets.Where(t => t.Qty > 0 && t.Frequency > TimeSpan.Zero).ToList();

    public StatusEnum GetStatus(DateTime now)
    {
        var eligible = Eligible;
        if (eligible.Count == 0)
            return StatusEnum.Ok;

        return eligible.Select(t => Status(t, now, PastOccurrences.Select(o => o.SafetyTimestamp))).Max();
    }

    public IEnumerable<DateTime> GetFutureOccurrences(DateTime now, int count)
    {
        var eligible = Eligible;
        if (eligible.Count == 0)
            yield break;

        var past = PastOccurrences.Select(o => o.SafetyTimestamp).ToList();
        for (var i = 0; i < count; i++)
        {
            var next = eligible.Select(t => Earliest(t, now, past)).Max();
            if (next == now && eligible.All(a => a.Qty > 1))
                next = eligible.Select(t => Spaced(t, now, past)).Max();

            yield return next;
            past.Add(next);
        }
    }

    public IEnumerable<DateTime> GetFutureSpacedOccurrences(DateTime now, int count)
    {
        var eligible = Eligible;
        if (eligible.Count == 0)
            yield break;

        var past = PastOccurrences.Select(o => o.SafetyTimestamp).ToList();
        var next = now;
        for (var i = 0; i < count; i++)
        {
            next = eligible.Select(t => Spaced(t, next, past)).Max();
            yield return next;
            past.Add(next);
        }
    }

    public void AddOccurrence(DateTime timestamp, decimal? stockUsed = null)
    {
        var eligible = Eligible;
        if (eligible.Count == 0)
        {
            PastOccurrences.Add(new Occurrence { ActualTimestamp = timestamp, SafetyTimestamp = timestamp, StockUsed = stockUsed });
            return;
        }

        var next = eligible.Select(t => Earliest(t, timestamp, PastOccurrences.Where(a => a.ActualTimestamp < timestamp).Select(o => o.SafetyTimestamp))).Max();
        var future = PastOccurrences.Where(o => o.ActualTimestamp > timestamp).ToList();
        PastOccurrences.Add(new Occurrence { ActualTimestamp = timestamp, SafetyTimestamp = next, StockUsed = stockUsed });

        foreach (var item in future)
        {
            item.SafetyTimestamp = eligible.Select(t => Earliest(t, item.ActualTimestamp, PastOccurrences.Where(a => a.ActualTimestamp < item.ActualTimestamp).Select(o => o.SafetyTimestamp))).Max();
        }
    }

    private static StatusEnum Status(Target t, DateTime now, IEnumerable<DateTime> past)
    {
        var count = past.Count(o => o > now - t.Frequency);
        return count < t.Qty ? StatusEnum.Ok : count == t.Qty ? StatusEnum.AtLimit : StatusEnum.OverLimit;
    }

    private static DateTime Earliest(Target t, DateTime now, IEnumerable<DateTime> past)
    {
        var relevant = past.Where(o => o >= now - t.Frequency).ToList();
        if (relevant.Count < t.Qty)
            return now;
        if (relevant.Count == t.Qty)
            return relevant.Min().Add(t.Frequency);
        return relevant[relevant.Count - t.Qty].Add(t.Frequency);
    }

    private static DateTime Spaced(Target t, DateTime now, IEnumerable<DateTime> past)
    {
        var relevant = past.Where(o => o > now - t.Frequency).ToList();
        if (relevant.Count == 0)
            return now;
        if (relevant.Count < t.Qty)
        {
            var mostRecent = relevant.Where(a => a <= now).DefaultIfEmpty().Min();
            var diff = t.Qty - (t.Qty - relevant.Count);
            var proRata = TimeSpan.FromMilliseconds((t.Frequency.TotalMilliseconds / t.Qty) * diff);
            mostRecent = mostRecent.Add(proRata);
            return mostRecent > now ? mostRecent : now;
        }
        if (relevant.Count == t.Qty)
            return relevant.Min().Add(t.Frequency);
        return relevant[relevant.Count - t.Qty].Add(t.Frequency);
    }
}
