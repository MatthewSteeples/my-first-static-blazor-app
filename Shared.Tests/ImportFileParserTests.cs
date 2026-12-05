using BlazorApp.Shared;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BlazorApp.Shared.Tests
{
    [TestClass]
    public class ImportFileParserTests
    {
        private static TrackedItem CreateItem(string name) => new(name)
        {
            Id = Guid.NewGuid(),
            Targets = [new Target { Qty = 1, Frequency = TimeSpan.FromHours(4) }],
            PastOccurrences = [new Occurrence { ActualTimestamp = new DateTime(2024, 2, 28, 12, 0, 0, DateTimeKind.Utc), SafetyTimestamp = new DateTime(2024, 2, 28, 12, 0, 0, DateTimeKind.Utc), StockUsed = 2 }]
        };

        [TestMethod]
        public void Parse_ExportFormat_ReturnsItemsAndIdentity()
        {
            var identity = new BrowserIdentity { PublicKey = "pub", PrivateKey = "priv" };
            var item = CreateItem("Paracetamol");
            var json = JsonSerializer.Serialize(new ExportData { Identity = identity, TrackedItems = [item] }, SerializationContext.Default.ExportData);

            var result = ImportFileParser.Parse(json);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(1, result.TrackedItems.Length);
            Assert.AreEqual(item.Id, result.TrackedItems[0].Id);
            Assert.AreEqual(TimeSpan.FromHours(4), result.TrackedItems[0].Targets[0].Frequency);
            Assert.IsNotNull(result.Identity);
            Assert.AreEqual(identity.Id, result.Identity.Id);
            Assert.AreEqual("pub", result.Identity.PublicKey);
        }

        [TestMethod]
        public void Parse_PlainArray_ReturnsItemsWithoutIdentity()
        {
            var first = CreateItem("Paracetamol");
            var second = CreateItem("Ibuprofen");
            var json = JsonSerializer.Serialize(new[] { first, second }, SerializationContext.Default.TrackedItemArray);

            var result = ImportFileParser.Parse(json);

            Assert.IsTrue(result.IsValid);
            Assert.IsNull(result.Identity);
            CollectionAssert.AreEqual(new[] { first.Id, second.Id }, result.TrackedItems.Select(i => i.Id).ToArray());
            Assert.AreEqual(2m, result.TrackedItems[0].PastOccurrences[0].StockUsed);
        }

        [TestMethod]
        public void Parse_PlainArrayWithLegacyFrequency_ReadsFrequency()
        {
            var id = Guid.NewGuid();
            var json = $$"""[{"Id":"{{id}}","Name":"Old","Targets":[{"Qty":4,"Frequency":"1.00:00:00:"}]}]""";

            var result = ImportFileParser.Parse(json);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(TimeSpan.FromDays(1), result.TrackedItems[0].Targets[0].Frequency);
        }

        [TestMethod]
        public void Parse_NullEntries_AreSkipped()
        {
            var id = Guid.NewGuid();

            var arrayResult = ImportFileParser.Parse($$"""[null,{"Id":"{{id}}","Name":"A"},null]""");
            var exportResult = ImportFileParser.Parse($$"""{"Identity":null,"TrackedItems":[null,{"Id":"{{id}}","Name":"A"}]}""");

            Assert.AreEqual(1, arrayResult.TrackedItems.Length);
            Assert.AreEqual(1, exportResult.TrackedItems.Length);
            Assert.IsNull(exportResult.Identity);
        }

        [TestMethod]
        [DataRow("\"hello\"")]
        [DataRow("42")]
        [DataRow("true")]
        [DataRow("null")]
        public void Parse_UnsupportedTopLevelValue_IsRejected(string json)
        {
            var result = ImportFileParser.Parse(json);

            Assert.IsFalse(result.IsValid);
            Assert.AreEqual(ImportFileParser.UnsupportedFormatMessage, result.ErrorMessage);
            Assert.AreEqual(0, result.TrackedItems.Length);
        }

        [TestMethod]
        public void Parse_MalformedJson_IsRejected()
        {
            var result = ImportFileParser.Parse("{ \"TrackedItems\": [ ");

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(result.ErrorMessage!.StartsWith("Failed to parse file:"));
        }
    }
}
