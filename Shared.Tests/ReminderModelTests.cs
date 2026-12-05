using BlazorApp.Shared;
using System.Text.Json;

namespace Shared.Tests
{
    [TestClass]
    public class ReminderModelTests
    {
        [TestMethod]
        public void TrackedItem_WithoutRemindWhenDue_DeserialisesAsFalse()
        {
            var json = """{"Id":"6f1d1c3e-1111-4a5b-9c9d-0123456789ab","Name":"Paracetamol","Favourite":true,"PastOccurrences":[],"Targets":[],"StockAcquisitions":[]}""";

            var item = JsonSerializer.Deserialize(json, SerializationContext.Default.TrackedItem);

            Assert.IsNotNull(item);
            Assert.IsFalse(item.RemindWhenDue);
        }

        [TestMethod]
        public void AppSettings_WithoutReminderFields_DeserialisesWithBothOff()
        {
            var json = """{"experimentalCloudflareApiPostingEnabled":true}""";

            var settings = JsonSerializer.Deserialize(json, SerializationContext.Default.AppSettings);

            Assert.IsNotNull(settings);
            Assert.IsTrue(settings.ExperimentalCloudflareApiPostingEnabled);
            Assert.IsFalse(settings.RemindersConsent);
            Assert.IsFalse(settings.HideNamesInNotifications);
        }

        [TestMethod]
        public void AppSettings_ReminderFields_UseCamelCaseNames()
        {
            var json = JsonSerializer.Serialize(new AppSettings { RemindersConsent = true, HideNamesInNotifications = true }, SerializationContext.Default.AppSettings);

            StringAssert.Contains(json, "\"remindersConsent\":true");
            StringAssert.Contains(json, "\"hideNamesInNotifications\":true");
        }

        [TestMethod]
        public void NewTrackedItem_HasRemindWhenDueOff()
        {
            Assert.IsFalse(new TrackedItem("Paracetamol").RemindWhenDue);
        }

        [TestMethod]
        public void RemindWhenDue_RoundTripsThroughExportAndImport()
        {
            var item = new TrackedItem("Paracetamol") { Id = Guid.NewGuid(), RemindWhenDue = true };
            var json = JsonSerializer.Serialize(new ExportData { TrackedItems = [item] }, SerializationContext.Default.ExportData);

            var result = ImportFileParser.Parse(json);

            Assert.IsTrue(result.IsValid);
            Assert.IsTrue(result.TrackedItems[0].RemindWhenDue);
        }
    }
}
