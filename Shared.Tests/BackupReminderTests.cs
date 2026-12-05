using System.Text.Json;
using BlazorApp.Shared;

namespace Shared.Tests;

[TestClass]
public class BackupReminderTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public void OverdueBackup_IsShown() =>
        Assert.IsTrue(BackupReminder.ShouldShow(new AppSettings { LastExportUtc = Now.AddDays(-31) }, true, Now));

    [TestMethod]
    public void RecentBackup_IsHidden() =>
        Assert.IsFalse(BackupReminder.ShouldShow(new AppSettings { LastExportUtc = Now.AddDays(-2) }, true, Now));

    [TestMethod]
    public void NeverExported_NewUser_IsHidden() =>
        Assert.IsFalse(BackupReminder.ShouldShow(new AppSettings { FirstItemsStoredUtc = Now.AddDays(-3) }, true, Now));

    [TestMethod]
    public void NeverExported_ItemsStoredLongAgo_IsShown() =>
        Assert.IsTrue(BackupReminder.ShouldShow(new AppSettings { FirstItemsStoredUtc = Now.AddDays(-40) }, true, Now));

    [TestMethod]
    public void NoItems_IsHidden() =>
        Assert.IsFalse(BackupReminder.ShouldShow(new AppSettings { LastExportUtc = Now.AddDays(-100) }, false, Now));

    [TestMethod]
    public void Dismissed_IsHiddenFor30Days()
    {
        var settings = new AppSettings { LastExportUtc = Now.AddDays(-60), BackupReminderDismissedUtc = Now.AddDays(-10) };
        Assert.IsFalse(BackupReminder.ShouldShow(settings, true, Now));
        Assert.IsTrue(BackupReminder.ShouldShow(settings, true, Now.AddDays(21)));
    }

    [TestMethod]
    public void OlderSettingsJson_ReadsNewDatesAsNull()
    {
        var settings = JsonSerializer.Deserialize("{\"remindersConsent\":true}", SerializationContext.Default.AppSettings)!;

        Assert.IsNull(settings.LastExportUtc);
        Assert.IsNull(settings.FirstItemsStoredUtc);
        Assert.IsNull(settings.BackupReminderDismissedUtc);
        Assert.IsTrue(settings.RemindersConsent);
    }
}
