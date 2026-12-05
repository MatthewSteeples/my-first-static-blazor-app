using System.Diagnostics;
using BlazorApp.Shared;
using Shared.Tests.Legacy;

namespace Shared.Tests;

[TestClass]
public class DoseCalculatorTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly DateTime Day = new(2024, 2, 28, 0, 0, 0, DateTimeKind.Utc);

    private static DateTime At(int hour, int dayOffset = 0) => Day.AddDays(dayOffset).AddHours(hour);

    // --- Back-dated doses (dose-limits delta) ---

    [TestMethod]
    public void BackDatedDose_DoesNotBringNextDoseForward()
    {
        var item = new TrackedItem { Targets = [new Target { Qty = 1, Frequency = TimeSpan.FromHours(4) }] };

        item.AddOccurrence(At(12), null);
        item.AddOccurrence(At(11), null);

        var at11 = item.PastOccurrences.Single(o => o.ActualTimestamp == At(11));
        var at12 = item.PastOccurrences.Single(o => o.ActualTimestamp == At(12));
        Assert.AreEqual(At(11), at11.SafetyTimestamp);
        Assert.AreEqual(At(15), at12.SafetyTimestamp);

        Assert.AreEqual(StatusEnum.OverLimit, item.GetStatus(At(13)));
        Assert.AreEqual(At(19), item.GetFutureOccurrences(At(13), 1).Single());
    }

    [TestMethod]
    public void BackDatedDose_LegacyOracleReportsTooEarly()
    {
        // Documents the bug fixed by sorting: the old logic says 15:00.
        var legacy = new LegacyDoseLogic([new Target { Qty = 1, Frequency = TimeSpan.FromHours(4) }]);
        legacy.AddOccurrence(At(12));
        legacy.AddOccurrence(At(11));

        Assert.AreEqual(At(15), legacy.GetFutureOccurrences(At(13), 1).Single());
    }

    [TestMethod]
    public void RecordingOrderIsIrrelevant()
    {
        var target = new Target { Qty = 2, Frequency = TimeSpan.FromHours(24) };
        var inOrder = new[] { At(8), At(10), At(14) };
        var shuffled = new[] { At(14), At(8), At(10) };

        Assert.AreEqual(At(10, 1), target.GetEarliestOccurrence(At(15), inOrder));
        Assert.AreEqual(At(10, 1), target.GetEarliestOccurrence(At(15), shuffled));
        Assert.AreEqual(target.GetSpacedOccurrence(At(15), inOrder), target.GetSpacedOccurrence(At(15), shuffled));
    }

    [TestMethod]
    public void RecordingOrder_LegacyOracleDiffers()
    {
        var legacy = new LegacyDoseLogic([new Target { Qty = 2, Frequency = TimeSpan.FromHours(24) }]);
        foreach (var safety in new[] { At(14), At(8), At(10) })
            legacy.PastOccurrences.Add(new Occurrence { ActualTimestamp = safety, SafetyTimestamp = safety });

        Assert.AreEqual(At(8, 1), legacy.GetFutureOccurrences(At(15), 1).Single());
    }

    // --- Equivalence with the legacy algorithm on in-order histories ---

    [TestMethod]
    public void RecomputeSafety_MatchesLegacy_OnRandomInOrderHistories()
    {
        var random = new Random(20261205);

        for (var run = 0; run < 200; run++)
        {
            var targets = RandomTargets(random);
            var length = run % 20 == 0 ? 2000 : random.Next(1, 300);
            var actuals = RandomInOrderTimes(random, length);

            var legacy = new LegacyDoseLogic(targets);
            var added = new TrackedItem { Targets = targets };
            foreach (var actual in actuals)
            {
                legacy.AddOccurrence(actual);
                added.AddOccurrence(actual, null);
            }

            var rebuilt = new TrackedItem
            {
                Targets = targets,
                PastOccurrences = actuals.Select(a => new Occurrence { ActualTimestamp = a, SafetyTimestamp = DateTime.MinValue }).ToList()
            };
            rebuilt.RecalculateAllSafetyTimestamps();

            for (var i = 0; i < actuals.Count; i++)
            {
                var expected = legacy.PastOccurrences[i].SafetyTimestamp;
                Assert.AreEqual(expected, added.PastOccurrences[i].SafetyTimestamp, $"run {run}, AddOccurrence, dose {i}");
                Assert.AreEqual(expected, rebuilt.PastOccurrences[i].SafetyTimestamp, $"run {run}, rebuild, dose {i}");
            }

            // Status always agrees. Projections agree once every safety timestamp is in the past;
            // before that the old code appended projected times after later doses (the ordering bug).
            var last = actuals[^1];
            var latestSafety = legacy.PastOccurrences.Max(o => o.SafetyTimestamp);
            foreach (var offset in new[] { -3.0, 0, 0.5, 2, 5, 30 })
            {
                var now = last.AddHours(offset);
                Assert.AreEqual(legacy.GetStatus(now), added.GetStatus(now), $"run {run}, status at {offset}h");
                if (now < latestSafety)
                    continue;

                var legacyNext = legacy.GetFutureOccurrences(now, 5).ToList();
                var legacySpaced = legacy.GetFutureSpacedOccurrences(now, 5).ToList();
                var next = added.GetFutureOccurrences(now, 5).ToList();
                var spaced = added.GetFutureSpacedOccurrences(now, 5).ToList();

                // Next due and the first spaced time (used by reminders) always agree.
                Assert.AreEqual(legacyNext[0], next[0], $"run {run}, next due at {offset}h");
                Assert.AreEqual(legacySpaced[0], spaced[0], $"run {run}, spaced at {offset}h");

                // Whole lists agree while the old list stays in time order; once it doesn't, the old
                // code fed projected doses back in recorded order (the bug this change fixes).
                if (IsNonDecreasing(legacyNext))
                    CollectionAssert.AreEqual(legacyNext, next, $"run {run}, projection at {offset}h");
                if (IsNonDecreasing(legacySpaced))
                    CollectionAssert.AreEqual(legacySpaced, spaced, $"run {run}, spaced list at {offset}h");
            }
        }
    }

    [TestMethod]
    public void RecomputeSafety_FiveThousandDoses_IsFast()
    {
        var targets = new List<Target>
        {
            new() { Qty = 1, Frequency = TimeSpan.FromHours(4) },
            new() { Qty = 4, Frequency = TimeSpan.FromHours(24) },
        };
        var actuals = Enumerable.Range(0, 5000).Select(i => Day.AddHours(i * 5.5)).ToList();

        var item = new TrackedItem
        {
            Targets = targets,
            PastOccurrences = actuals.Select(a => new Occurrence { ActualTimestamp = a }).ToList()
        };

        var stopwatch = Stopwatch.StartNew();
        item.RecalculateAllSafetyTimestamps();
        stopwatch.Stop();

        var legacyWatch = Stopwatch.StartNew();
        var legacy = new LegacyDoseLogic(targets);
        foreach (var actual in actuals)
            legacy.AddOccurrence(actual);
        legacyWatch.Stop();

        TestContext.WriteLine($"Recompute 5,000 doses: new {stopwatch.ElapsedMilliseconds} ms, legacy {legacyWatch.ElapsedMilliseconds} ms");

        Assert.IsTrue(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"took {stopwatch.ElapsedMilliseconds} ms");
        CollectionAssert.AreEqual(
            legacy.PastOccurrences.Select(o => o.SafetyTimestamp).ToList(),
            item.PastOccurrences.Select(o => o.SafetyTimestamp).ToList());
    }

    private static bool IsNonDecreasing(IReadOnlyList<DateTime> times) =>
        times.Zip(times.Skip(1)).All(p => p.First <= p.Second);

    internal static List<Target> RandomTargets(Random random)
    {
        var count = random.Next(1, 4);
        return Enumerable.Range(0, count)
            .Select(_ => new Target { Qty = random.Next(1, 5), Frequency = TimeSpan.FromHours(random.Next(1, 49)) })
            .ToList();
    }

    internal static List<DateTime> RandomInOrderTimes(Random random, int length)
    {
        var times = new List<DateTime>(length);
        var t = Day;
        for (var i = 0; i < length; i++)
        {
            // Some doses at the same instant, most a few minutes to a day apart.
            var gapMinutes = random.Next(10) == 0 ? 0 : random.Next(1, 24 * 60);
            t = t.AddMinutes(gapMinutes);
            times.Add(t);
        }
        return times;
    }
}
