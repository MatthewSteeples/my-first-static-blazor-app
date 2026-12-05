#nullable enable
using System;
using System.Linq;
using System.Text.Json;

namespace BlazorApp.Shared
{
    public sealed class ImportFileParseResult
    {
        public bool IsValid { get; init; }
        public string? ErrorMessage { get; init; }
        public TrackedItem[] TrackedItems { get; init; } = [];

        /// <summary>
        /// The identity contained in the file, or null when the file has none (for example a plain array of items).
        /// </summary>
        public BrowserIdentity? Identity { get; init; }

        public static ImportFileParseResult Error(string message) => new() { IsValid = false, ErrorMessage = message };
    }

    /// <summary>
    /// Parses import files. Accepts the export format (an object with Identity and TrackedItems)
    /// and the older plain array of tracked items.
    /// </summary>
    public static class ImportFileParser
    {
        public const string UnsupportedFormatMessage = "This file is not a tracker export. Expected an export file or an array of tracked items.";

        public static ImportFileParseResult Parse(string json)
        {
            JsonValueKind rootKind;

            try
            {
                using var document = JsonDocument.Parse(json);
                rootKind = document.RootElement.ValueKind;
            }
            catch (JsonException ex)
            {
                return ImportFileParseResult.Error($"Failed to parse file: {ex.Message}");
            }

            try
            {
                switch (rootKind)
                {
                    case JsonValueKind.Array:
                        var items = JsonSerializer.Deserialize(json, SerializationContext.Default.TrackedItemArray) ?? [];
                        return new ImportFileParseResult
                        {
                            IsValid = true,
                            TrackedItems = items.Where(i => i != null).ToArray(),
                            Identity = null
                        };

                    case JsonValueKind.Object:
                        var exportData = JsonSerializer.Deserialize(json, SerializationContext.Default.ExportData);
                        if (exportData == null)
                            return ImportFileParseResult.Error(UnsupportedFormatMessage);

                        return new ImportFileParseResult
                        {
                            IsValid = true,
                            TrackedItems = (exportData.TrackedItems ?? []).Where(i => i != null).ToArray(),
                            Identity = exportData.Identity
                        };

                    default:
                        return ImportFileParseResult.Error(UnsupportedFormatMessage);
                }
            }
            catch (JsonException ex)
            {
                return ImportFileParseResult.Error($"Failed to parse file: {ex.Message}");
            }
        }
    }
}
