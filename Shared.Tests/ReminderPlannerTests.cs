using BlazorApp.Shared;

namespace Shared.Tests
{
    [TestClass]
    public class ReminderPlannerTests
    {
        private static DateTime At(int hour, int minute = 0) => new(2024, 2, 28, hour, minute, 0, DateTimeKind.Utc);

        private static Occurrence Dose(DateTime when) => new() { ActualTimestamp = when, SafetyTimestamp = when };

        private static TrackedItem Item(bool remind, IEnumerable<Target> targets, params DateTime[] doses) => new("Paracetamol")
        {
            Id = Guid.NewGuid(),
            RemindWhenDue = remind,
            Targets = targets.ToList(),
            PastOccurrences = doses.Select(Dose).ToList(),
        };

        private static Target Limit(int qty, double hours) => new() { Qty = qty, Frequency = TimeSpan.FromHours(hours) };

        [TestMethod]
        public void OnePerFourHours_LastAt0800_PlannedAt1000_RemindsAt1200()
        {
            var item = Item(true, [Limit(1, 4)], At(8));

            var plan = ReminderPlanner.Plan([item], At(10));

            Assert.AreEqual(1, plan.Count);
            Assert.AreEqual(item.Id, plan[0].ItemId);
            Assert.AreEqual(At(12), plan[0].DueAtUtc);
        }

        [TestMethod]
        public void ParacetamolTwoLimits_LastAt0800_PlannedAt1000_RemindsAtSpaced1400()
        {
            var item = Item(true, [Limit(1, 4), Limit(4, 24)], At(8));

            var plan = ReminderPlanner.Plan([item], At(10));

            Assert.AreEqual(At(14), plan.Single().DueAtUtc);
            // The card's earliest allowed "Next due" is still 12:00.
            Assert.AreEqual(At(12), item.GetFutureOccurrences(At(10), 1).First());
        }

        [TestMethod]
        public void FourADayOnly_OnceAt0800_PlannedAt0805_RemindsAt1400()
        {
            var item = Item(true, [Limit(4, 24)], At(8));

            var plan = ReminderPlanner.Plan([item], At(8, 5));

            Assert.AreEqual(At(14), plan.Single().DueAtUtc);
        }

        [TestMethod]
        public void FlagOff_IsExcluded()
        {
            var item = Item(false, [Limit(1, 4)], At(8));

            Assert.AreEqual(0, ReminderPlanner.Plan([item], At(10)).Count);
        }

        [TestMethod]
        public void NoEligibleLimits_IsExcluded()
        {
            var noLimits = Item(true, [], At(8));
            var zeroQty = Item(true, [Limit(0, 4)], At(8));
            var zeroWindow = Item(true, [Limit(1, 0)], At(8));

            Assert.AreEqual(0, ReminderPlanner.Plan([noLimits, zeroQty, zeroWindow], At(10)).Count);
        }

        [TestMethod]
        public void NeverTracked_IsExcluded()
        {
            var item = Item(true, [Limit(1, 4), Limit(4, 24)]);

            Assert.AreEqual(0, ReminderPlanner.Plan([item], At(10)).Count);
        }

        [TestMethod]
        public void AlreadyDue_IsExcluded()
        {
            var item = Item(true, [Limit(1, 4)], At(4));

            Assert.AreEqual(0, ReminderPlanner.Plan([item], At(10)).Count);
        }

        [TestMethod]
        public void OccurrenceEditedFrom0800To0900_MovesReminderTo1300()
        {
            var item = Item(true, [Limit(1, 4)], At(8));
            Assert.AreEqual(At(12), ReminderPlanner.Plan([item], At(10)).Single().DueAtUtc);

            item.PastOccurrences[0] = Dose(At(9));

            Assert.AreEqual(At(13), ReminderPlanner.Plan([item], At(10)).Single().DueAtUtc);
        }

        [TestMethod]
        public void TrackedAt1210_RemindsAt1610()
        {
            var item = Item(true, [Limit(1, 4)], At(8));
            item.AddOccurrence(At(12, 10));

            Assert.AreEqual(At(16, 10), ReminderPlanner.Plan([item], At(12, 10)).Single().DueAtUtc);
        }

        [TestMethod]
        public void SeveralItems_OnlyOptedInAreReturned()
        {
            var a = Item(true, [Limit(1, 4)], At(8));
            var b = Item(false, [Limit(1, 4)], At(8));
            var c = Item(true, [Limit(1, 2)], At(9));

            var plan = ReminderPlanner.Plan([a, b, c], At(10));

            CollectionAssert.AreEquivalent(new[] { a.Id, c.Id }, plan.Select(p => p.ItemId).ToArray());
            Assert.IsTrue(ReminderPlanner.AnyActive([a, b, c]));
            Assert.IsFalse(ReminderPlanner.AnyActive([b]));
        }
    }
}
