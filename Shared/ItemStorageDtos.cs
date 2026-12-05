using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace BlazorApp.Shared
{
    // Shapes exchanged with Client/wwwroot/js/item-store.js.

    public sealed class StoredItemsLoad
    {
        [JsonPropertyName("migrated")]
        public bool Migrated { get; set; }

        /// <summary>When items were copied from localStorage (null before migration).</summary>
        [JsonPropertyName("migratedAt")]
        public DateTime? MigratedAt { get; set; }

        /// <summary>True once the old localStorage copies have been deleted.</summary>
        [JsonPropertyName("legacyRemoved")]
        public bool LegacyRemoved { get; set; }

        [JsonPropertyName("items")]
        public List<ItemSummary> Items { get; set; } = [];
    }

    /// <summary>One item for import or migration: its summary JSON and every dose.</summary>
    public sealed class StoredItemWrite
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("json")]
        public string Json { get; set; } = "";

        [JsonPropertyName("occurrences")]
        public List<StoredOccurrence> Occurrences { get; set; } = [];
    }

    /// <summary>One item as read for export: its summary JSON and every dose, oldest first.</summary>
    public sealed class StoredItemRead
    {
        [JsonPropertyName("json")]
        public string Json { get; set; } = "";

        [JsonPropertyName("occurrences")]
        public List<StoredOccurrence> Occurrences { get; set; } = [];
    }

    public sealed class StorageEstimate
    {
        [JsonPropertyName("usage")]
        public long Usage { get; set; }

        [JsonPropertyName("quota")]
        public long Quota { get; set; }
    }
}
