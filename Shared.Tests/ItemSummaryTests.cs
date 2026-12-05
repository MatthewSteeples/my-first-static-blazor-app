using System.Text.Json;
using BlazorApp.Shared;
using BlazorApp.Shared.Comparers;

namespace Shared.Tests;

[TestClass]
public class ItemSummaryTests
{
    private static readonly DateTime Start = new(2023, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    private static List<Target> Paracetamol() =>
    [
        new() { Qty = 1, Frequency = TimeSpan.FromHours(4) },
        new() { Qty = 4, Frequency = TimeSpan.FromHours(24) },
    ];

    /// <summary>Doses every 5–8 hours (within 4 a day), about three and a half years for 5,000.</summary>
    private static TrackedItem LongHistory(int doses = 5000)
    {
        var random = new Random(42);
        var item = new TrackedItem("Paracetamol") { Id = Guid.NewGuid(), Targets = Paracetamol(), DefaultStockUsage = 1 };
        var t = Start;
        for (var i = 0; i < doses; i++)
        {
            t = t.AddMinutes(random.Next(300, 480));
            item.AddOccurrence(t, 1);
        }
        return item;
    }

    [TestMethod]
    public void JsonRoundTrip_KeepsEverything()
    {
        var item = LongHistory(50);
        item.Favourite = true;
        item.RemindWhenDue = true;
        item.StockAcquisitions = [new StockAcquisition { DateAcquired = Start, Quantity = 100, Note = "box" }];
        var summary = ItemSummary.FromTrackedItem(item, item.LastActualTimestamp!.Value);

        var json = JsonSerializer.Serialize(summary, SerializationContext.Default.ItemSummary);
        var back = JsonSerializer.Deserialize(json, SerializationContext.Default.ItemSummary)!;

        Assert.AreEqual(summary.Id, back.Id);
        Assert.AreEqual(summary.Name, back.Name);
        Assert.IsTrue(back.Favourite);
        Assert.IsTrue(back.RemindWhenDue);
        Assert.AreEqual(summary.Count, back.Count);
        Assert.AreEqual(summary.TotalStockUsed, back.TotalStockUsed);
        Assert.AreEqual(summary.LastActual, back.LastActual);
        Assert.AreEqual(summary.WindowStart, back.WindowStart);
        Assert.AreEqual(TimeSpan.FromHours(4), back.Targets[0].Frequency);
        CollectionAssert.AreEqual(summary.Recent.Select(o => o.Safety).ToList(), back.Recent.Select(o => o.Safety).ToList());
        Assert.AreEqual(100 - 50, back.CalculateCurrentStockLevel());
        StringAssert.Contains(json, "\"a\":");
    }

    [TestMethod]
    public void FiveThousandDoses_SummaryMatchesFullHistory()
    {
        var item = LongHistory();
        var writeTime = item.LastActualTimestamp!.Value.AddMinutes(1);
        var summary = ItemSummary.FromTrackedItem(item, writeTime);

        Assert.AreEqual(5000, summary.Count);
        Assert.IsTrue(summary.Recent.Count < 50, $"Recent holds {summary.Recent.Count} doses");

        for (var i = 0; i < 20; i++)
        {
            var now = writeTime.AddMinutes(i * 217);
            Assert.IsTrue(summary.CoversEvaluationAt(now));
            Assert.AreEqual(item.GetStatus(now), summary.GetStatus(now), $"status at sample {i}");
            CollectionAssert.AreEqual(item.GetFutureOccurrences(now, 10).ToList(), summary.GetFutureOccurrences(now, 10).ToList(), $"projection at sample {i}");
            CollectionAssert.AreEqual(item.GetFutureSpacedOccurrences(now, 10).ToList(), summary.GetFutureSpacedOccurrences(now, 10).ToList(), $"spaced at sample {i}");
        }
    }

    [TestMethod]
    public void AppendOccurrence_MatchesFullItem()
    {
        var full = new TrackedItem { Targets = Paracetamol() };
        var summary = ItemSummary.FromTrackedItem(full, Start);
        var random = new Random(7);
        var t = Start;

        for (var i = 0; i < 1000; i++)
        {
            t = t.AddMinutes(random.Next(10) == 0 ? 0 : random.Next(30, 400));
            full.AddOccurrence(t, 1);
            var added = summary.AppendOccurrence(t, 1, t);

            Assert.AreEqual(full.PastOccurrences[^1].SafetyTimestamp, added.Safety, $"dose {i}");
            Assert.AreEqual(full.GetStatus(t), summary.GetStatus(t), $"status after dose {i}");
        }

        Assert.AreEqual(1000, summary.Count);
        Assert.AreEqual(1000m, summary.TotalStockUsed);
        Assert.AreEqual(t, summary.LastActual);
    }

    [TestMethod]
    public void AppendOccurrence_RejectsBackDatedDose()
    {
        var item = new TrackedItem { Targets = Paracetamol() };
        item.AddOccurrence(Start, null);
        var summary = ItemSummary.FromTrackedItem(item, Start);

        Assert.IsFalse(summary.CanAppend(Start.AddHours(-1)));
        Assert.ThrowsExactly<InvalidOperationException>(() => summary.AppendOccurrence(Start.AddHours(-1), null, Start));
    }

    [TestMethod]
    public void WideningALimit_IncludesTheLongerWindowAfterSave()
    {
        var item = new TrackedItem { Targets = [new Target { Qty = 1, Frequency = TimeSpan.FromHours(4) }] };
        for (var day = 0; day < 30; day++)
            item.AddOccurrence(Start.AddDays(day), null);

        var now = Start.AddDays(29).AddHours(1);
        var narrow = ItemSummary.FromTrackedItem(item, now);
        Assert.AreEqual(ItemSummary.MinRecent, narrow.Recent.Count);

        // Save with the wider limit: safety timestamps are rebuilt and the summary rebuilt from full history.
        item.Targets = [new Target { Qty = 1, Frequency = TimeSpan.FromDays(7) }];
        item.RecalculateAllSafetyTimestamps();
        var wide = ItemSummary.FromTrackedItem(item, now);

        var expected = item.PastOccurrences.Count(o => o.SafetyTimestamp >= wide.WindowStart);
        Assert.IsTrue(wide.Recent.Count >= expected);
        Assert.AreEqual(item.GetFutureOccurrences(now, 1).Single(), wide.GetNextDue(now));
        Assert.AreEqual(item.GetStatus(now), wide.GetStatus(now));
    }

    [TestMethod]
    public void NoEligibleLimits_KeepsOnlyTheNewestFive()
    {
        var item = new TrackedItem { Targets = [new Target { Qty = 0, Frequency = TimeSpan.FromHours(4) }] };
        for (var i = 0; i < 12; i++)
            item.AddOccurrence(Start.AddHours(i), null);
        item.AddOccurrence(Start.AddHours(11), null); // same instant as the previous one

        var summary = ItemSummary.FromTrackedItem(item, Start.AddDays(1));

        Assert.AreEqual(ItemSummary.MinRecent, summary.Recent.Count);
        Assert.AreEqual(Start.AddHours(11), summary.NewestFirst().First().Actual);
        Assert.AreEqual(StatusEnum.Ok, summary.GetStatus(Start.AddDays(1)));
        Assert.IsNull(summary.GetNextDue(Start.AddDays(1)));
        Assert.IsTrue(summary.CoversEvaluationAt(Start.AddYears(-1)));
    }

    [TestMethod]
    public void Recent_AlwaysHoldsTheNewestFive()
    {
        var item = new TrackedItem { Targets = [new Target { Qty = 1, Frequency = TimeSpan.FromMinutes(30) }] };
        for (var i = 0; i < 20; i++)
            item.AddOccurrence(Start.AddDays(i), null);

        var summary = ItemSummary.FromTrackedItem(item, Start.AddDays(100));

        CollectionAssert.AreEqual(
            item.PastOccurrences.TakeLast(5).Select(o => o.ActualTimestamp).ToList(),
            summary.Recent.Select(o => o.Actual).ToList());
    }

    [TestMethod]
    public void ClockGoneBackwards_IsDetected()
    {
        var item = LongHistory(100);
        var writeTime = item.LastActualTimestamp!.Value;
        var summary = ItemSummary.FromTrackedItem(item, writeTime);

        Assert.IsTrue(summary.CoversEvaluationAt(writeTime));
        Assert.IsFalse(summary.CoversEvaluationAt(writeTime.AddHours(-2)));
        Assert.AreEqual(writeTime.AddHours(-26), summary.RequiredHistoryStart(writeTime.AddHours(-2)));
    }

    [TestMethod]
    public void ToTrackedItem_RestoresSettingsAndHistory()
    {
        var item = LongHistory(30);
        var summary = ItemSummary.FromTrackedItem(item, item.LastActualTimestamp!.Value);

        var back = summary.ToTrackedItem(item.PastOccurrences.Select(StoredOccurrence.From));

        Assert.AreEqual(item.Id, back.Id);
        Assert.AreEqual(item.Name, back.Name);
        Assert.AreEqual(30, back.PastOccurrences.Count);
        Assert.AreEqual(item.DefaultStockUsage, back.DefaultStockUsage);
    }

    [TestMethod]
    public void Comparer_OrdersSummariesLikeFullItems()
    {
        var now = Start.AddDays(10);
        var random = new Random(3);
        var items = new List<TrackedItem>();
        for (var i = 0; i < 12; i++)
        {
            var item = new TrackedItem($"Item {i}") { Id = Guid.NewGuid(), Targets = Paracetamol(), Favourite = i % 5 == 0 };
            var doses = random.Next(0, 6);
            for (var d = 0; d < doses; d++)
                item.AddOccurrence(now.AddHours(-random.Next(1, 72)), null);
            items.Add(item);
        }

        var summaries = items.Select(i => ItemSummary.FromTrackedItem(i, now)).ToList();

        var itemOrder = items.OrderBy(i => i, new TrackedItemComparerDescending(now)).Select(i => i.Id).ToList();
        var summaryOrder = summaries.OrderBy(s => s, new TrackedItemComparerDescending(now)).Select(s => s.Id).ToList();

        CollectionAssert.AreEqual(itemOrder, summaryOrder);
    }

    [TestMethod]
    public void ReminderPlanner_PlansSummariesLikeFullItems()
    {
        var now = Start.AddDays(3);
        var item = new TrackedItem("Paracetamol") { Id = Guid.NewGuid(), RemindWhenDue = true, Targets = Paracetamol() };
        item.AddOccurrence(now.AddHours(-2), null);
        var summary = ItemSummary.FromTrackedItem(item, now);

        var fromItem = ReminderPlanner.Plan([item], now).Single();
        var fromSummary = ReminderPlanner.Plan([summary], now).Single();

        Assert.AreEqual(fromItem, fromSummary);
        Assert.IsTrue(ReminderPlanner.AnyActive([summary]));
    }
}
