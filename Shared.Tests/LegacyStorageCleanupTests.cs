using BlazorApp.Shared;

namespace Shared.Tests;

[TestClass]
public class LegacyStorageCleanupTests
{
    private static readonly DateTime Migrated = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public void NotMigrated_IsNotDue() =>
        Assert.IsFalse(LegacyStorageCleanup.IsDue(null, false, Migrated.AddYears(1)));

    [TestMethod]
    public void JustUnderThreeMonths_IsNotDue() =>
        Assert.IsFalse(LegacyStorageCleanup.IsDue(Migrated, false, new DateTime(2027, 3, 5, 11, 59, 59, DateTimeKind.Utc)));

    [TestMethod]
    public void ExactlyThreeMonths_IsDue() =>
        Assert.IsTrue(LegacyStorageCleanup.IsDue(Migrated, false, new DateTime(2027, 3, 5, 12, 0, 0, DateTimeKind.Utc)));

    [TestMethod]
    public void MonthEnd_UsesCalendarMonths()
    {
        // 30 November + 3 months is 28 February (no 30 February).
        var migrated = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
        Assert.IsFalse(LegacyStorageCleanup.IsDue(migrated, false, new DateTime(2027, 2, 28, 8, 59, 0, DateTimeKind.Utc)));
        Assert.IsTrue(LegacyStorageCleanup.IsDue(migrated, false, new DateTime(2027, 2, 28, 9, 0, 0, DateTimeKind.Utc)));
    }

    [TestMethod]
    public void AlreadyRemoved_IsNotDue() =>
        Assert.IsFalse(LegacyStorageCleanup.IsDue(Migrated, true, Migrated.AddYears(1)));

    [TestMethod]
    public void MigrationMarkerFromScript_Parses()
    {
        var load = System.Text.Json.JsonSerializer.Deserialize(
            """{"migrated":true,"migratedAt":"2026-12-05T12:00:00.000Z","legacyRemoved":false,"items":[]}""",
            SerializationContext.Default.StoredItemsLoad)!;

        Assert.AreEqual(Migrated, load.MigratedAt!.Value.ToUniversalTime());
        Assert.IsFalse(load.LegacyRemoved);
    }

    [TestMethod]
    public void OlderScriptOutput_WithoutDate_IsNotDue()
    {
        var load = System.Text.Json.JsonSerializer.Deserialize(
            """{"migrated":true,"items":[]}""", SerializationContext.Default.StoredItemsLoad)!;

        Assert.IsFalse(LegacyStorageCleanup.IsDue(load.MigratedAt, load.LegacyRemoved, DateTime.UtcNow));
    }
}
