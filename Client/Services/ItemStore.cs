using System.Text.Json;
using BlazorApp.Shared;
using Blazored.LocalStorage;
using Microsoft.JSInterop;

namespace BlazorApp.Client.Services;

/// <summary>Thrown when the browser can't open the app's IndexedDB storage.</summary>
public sealed class StorageUnavailableException(Exception inner)
    : Exception("This browser isn't letting P4nda Tracker store data (IndexedDB is unavailable). Private browsing or strict privacy settings can cause this. Your data has not been changed.", inner);

public interface IItemStore
{
    /// <summary>Every item's summary, read fresh from storage (no history). Migrates from localStorage on first use.</summary>
    Task<List<ItemSummary>> LoadSummariesAsync();

    Task<ItemSummary?> GetSummaryAsync(Guid id);

    /// <summary>The full item, with every dose (oldest first), or null.</summary>
    Task<TrackedItem?> GetItemAsync(Guid id);

    /// <summary>The newest <paramref name="count"/> doses by actual time, newest first.</summary>
    Task<List<StoredOccurrence>> GetNewestOccurrencesAsync(Guid id, int count);

    /// <summary>Records a dose. Updates <paramref name="summary"/> in place.</summary>
    Task TrackAsync(ItemSummary summary, DateTime utc, decimal? stockUsed);

    /// <summary>Recalculates every safety timestamp and replaces the item and its history. Returns the new summary.</summary>
    Task<ItemSummary> SaveAsync(TrackedItem item);

    Task SetFavouriteAsync(ItemSummary summary, bool favourite);

    Task DeleteAsync(Guid id);

    /// <summary>Stores imported items, replacing any with the same id, all in one transaction.</summary>
    Task ImportAsync(IReadOnlyCollection<TrackedItem> items);

    /// <summary>Every item with its full history, for export.</summary>
    Task<List<TrackedItem>> ExportAsync();

    Task<bool> IsPersistedAsync();

    /// <summary>
    /// Asks the browser for persistent storage unless it is already persistent or the browser has already
    /// answered in this session.
    /// </summary>
    Task EnsurePersistenceRequestedAsync();

    /// <summary>Asks the browser to protect storage from automatic clearing. True when protected.</summary>
    Task<bool> RequestPersistenceAsync();

    Task<StorageEstimate?> EstimateAsync();

    Task<bool> IsSafariBrowserTabAsync();
}

public sealed class ItemStore : IItemStore
{
    private const string LegacyKeyPrefix = LegacyStorageCleanup.KeyPrefix;

    private readonly IJSRuntime _js;
    private readonly ILocalStorageService _localStorage;
    private readonly IAppSettingsService _settings;
    private bool _persistenceAnswered;
    private bool _legacyCleanupStarted;

    public ItemStore(IJSRuntime js, ILocalStorageService localStorage, IAppSettingsService settings)
    {
        _js = js;
        _localStorage = localStorage;
        _settings = settings;
    }

    public async Task<List<ItemSummary>> LoadSummariesAsync()
    {
        var load = Deserialize(await CallAsync<string>("itemStore.loadItems"), SerializationContext.Default.StoredItemsLoad);

        if (!load.Migrated)
        {
            await MigrateFromLocalStorageAsync();
            load = Deserialize(await CallAsync<string>("itemStore.loadItems"), SerializationContext.Default.StoredItemsLoad);
        }

        var now = DateTime.UtcNow;

        if (!_legacyCleanupStarted && LegacyStorageCleanup.IsDue(load.MigratedAt, load.LegacyRemoved, now))
        {
            // Off the start-up path: the items above are already read from IndexedDB.
            _legacyCleanupStarted = true;
            _ = RemoveLegacyItemsAsync();
        }

        for (var i = 0; i < load.Items.Count; i++)
        {
            // Only when the device clock has gone back past what the summary allows for.
            if (!load.Items[i].CoversEvaluationAt(now))
                load.Items[i] = await RebuildInMemoryAsync(load.Items[i], now);
        }

        return load.Items;
    }

    public async Task<ItemSummary?> GetSummaryAsync(Guid id)
    {
        var json = await CallAsync<string?>("itemStore.getItem", id.ToString());
        return json is null ? null : Deserialize(json, SerializationContext.Default.ItemSummary);
    }

    public async Task<TrackedItem?> GetItemAsync(Guid id)
    {
        var summary = await GetSummaryAsync(id);
        if (summary is null)
            return null;

        var occurrences = await ReadOccurrencesAsync(id, limit: null, newestFirst: false);
        return summary.ToTrackedItem(occurrences);
    }

    public Task<List<StoredOccurrence>> GetNewestOccurrencesAsync(Guid id, int count) =>
        ReadOccurrencesAsync(id, count, newestFirst: true);

    public async Task TrackAsync(ItemSummary summary, DateTime utc, decimal? stockUsed)
    {
        if (summary.CanAppend(utc))
        {
            // The usual case: only the new dose and the item record are written.
            var occurrence = summary.AppendOccurrence(utc, stockUsed, DateTime.UtcNow);
            await CallVoidAsync("itemStore.addOccurrence",
                summary.Id.ToString(),
                Serialize(summary, SerializationContext.Default.ItemSummary),
                Serialize(occurrence, SerializationContext.Default.StoredOccurrence));
            return;
        }

        // Back-dated (only when the clock has changed): later doses' safety timestamps can change.
        var item = await GetItemAsync(summary.Id) ?? summary.ToTrackedItem(summary.Recent);
        item.AddOccurrence(utc, stockUsed);
        var saved = await ReplaceAsync(item);
        CopyInto(saved, summary);
    }

    public async Task<ItemSummary> SaveAsync(TrackedItem item)
    {
        item.RecalculateAllSafetyTimestamps();
        return await ReplaceAsync(item);
    }

    public async Task SetFavouriteAsync(ItemSummary summary, bool favourite)
    {
        summary.Favourite = favourite;
        await CallVoidAsync("itemStore.putItem", summary.Id.ToString(), Serialize(summary, SerializationContext.Default.ItemSummary));
    }

    public Task DeleteAsync(Guid id) => CallVoidAsync("itemStore.deleteItem", id.ToString());

    public async Task ImportAsync(IReadOnlyCollection<TrackedItem> items)
    {
        var now = DateTime.UtcNow;
        var payload = items.Where(i => i.Id != Guid.Empty).Select(i => ToWrite(i, now)).ToList();
        await CallVoidAsync("itemStore.bulkReplace", Serialize(payload, SerializationContext.Default.ListStoredItemWrite), false);
    }

    public async Task<List<TrackedItem>> ExportAsync()
    {
        var read = Deserialize(await CallAsync<string>("itemStore.exportAll"), SerializationContext.Default.ListStoredItemRead);
        return read
            .Select(r => Deserialize(r.Json, SerializationContext.Default.ItemSummary).ToTrackedItem(r.Occurrences))
            .ToList();
    }

    public Task<bool> IsPersistedAsync() => CallAsync<bool>("itemStore.persisted");

    public async Task<bool> RequestPersistenceAsync()
    {
        _persistenceAnswered = true;
        return await CallAsync<bool>("itemStore.persist");
    }

    public async Task EnsurePersistenceRequestedAsync()
    {
        if (_persistenceAnswered)
            return;

        if (await IsPersistedAsync())
        {
            _persistenceAnswered = true;
            return;
        }

        await RequestPersistenceAsync();
    }

    public async Task<StorageEstimate?> EstimateAsync()
    {
        var json = await CallAsync<string?>("itemStore.estimate");
        return json is null ? null : JsonSerializer.Deserialize(json, SerializationContext.Default.StorageEstimate);
    }

    public Task<bool> IsSafariBrowserTabAsync() => CallAsync<bool>("itemStore.isSafariBrowserTab");

    private async Task<ItemSummary> ReplaceAsync(TrackedItem item)
    {
        var summary = ItemSummary.FromTrackedItem(item, DateTime.UtcNow);
        var occurrences = item.SortedByActual().Select(StoredOccurrence.From).ToList();

        await CallVoidAsync("itemStore.replaceRange",
            item.Id.ToString(),
            Serialize(summary, SerializationContext.Default.ItemSummary),
            null,
            Serialize(occurrences, SerializationContext.Default.ListStoredOccurrence));

        return summary;
    }

    private async Task<ItemSummary> RebuildInMemoryAsync(ItemSummary summary, DateTime now)
    {
        var occurrences = await ReadOccurrencesAsync(summary.Id, limit: null, newestFirst: false);
        return ItemSummary.FromTrackedItem(summary.ToTrackedItem(occurrences), now);
    }

    private async Task<List<StoredOccurrence>> ReadOccurrencesAsync(Guid id, int? limit, bool newestFirst)
    {
        var json = await CallAsync<string>("itemStore.getOccurrences", id.ToString(), null, null, limit, newestFirst);
        return Deserialize(json, SerializationContext.Default.ListStoredOccurrence);
    }

    /// <summary>
    /// Copies legacy localStorage items into IndexedDB once, in one transaction that also records that
    /// migration is done. The localStorage entries are left untouched as a fallback.
    /// </summary>
    private async Task MigrateFromLocalStorageAsync()
    {
        var now = DateTime.UtcNow;
        var payload = new List<StoredItemWrite>();

        var keys = (await _localStorage.KeysAsync()).Where(k => k.StartsWith(LegacyKeyPrefix, StringComparison.Ordinal));
        foreach (var key in keys)
        {
            TrackedItem? item;
            try
            {
                item = await _localStorage.GetItemAsync<TrackedItem>(key);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Skipping unreadable stored item {key}: {ex.Message}");
                continue;
            }

            if (item is null || item.Id == Guid.Empty)
                continue;

            payload.Add(ToWrite(item, now));
        }

        await CallVoidAsync("itemStore.bulkReplace", Serialize(payload, SerializationContext.Default.ListStoredItemWrite), true);

        if (payload.Count > 0)
            await _settings.UpdateLocalAsync(s => s.FirstItemsStoredUtc ??= now);
    }

    /// <summary>Deletes the localStorage copies kept since migration. A failure is logged and retried on the next start.</summary>
    private async Task RemoveLegacyItemsAsync()
    {
        try
        {
            var removed = await _js.InvokeAsync<int>("itemStore.removeLegacyItems", LegacyKeyPrefix);
            Console.WriteLine($"Removed {removed} pre-IndexedDB item copies from localStorage.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not remove pre-IndexedDB item copies: {ex.Message}");
        }
    }

    private static StoredItemWrite ToWrite(TrackedItem item, DateTime now) => new()
    {
        Id = item.Id.ToString(),
        Json = Serialize(ItemSummary.FromTrackedItem(item, now), SerializationContext.Default.ItemSummary),
        Occurrences = item.SortedByActual().Select(StoredOccurrence.From).ToList(),
    };

    private static void CopyInto(ItemSummary from, ItemSummary to)
    {
        to.LastActual = from.LastActual;
        to.Count = from.Count;
        to.TotalStockUsed = from.TotalStockUsed;
        to.WindowStart = from.WindowStart;
        to.Recent = from.Recent;
    }

    private async Task<T> CallAsync<T>(string identifier, params object?[] args)
    {
        try
        {
            return await _js.InvokeAsync<T>(identifier, args);
        }
        catch (JSException ex) when (IsUnavailable(ex))
        {
            throw new StorageUnavailableException(ex);
        }
    }

    private async Task CallVoidAsync(string identifier, params object?[] args)
    {
        try
        {
            await _js.InvokeVoidAsync(identifier, args);
        }
        catch (JSException ex) when (IsUnavailable(ex))
        {
            throw new StorageUnavailableException(ex);
        }
    }

    private static bool IsUnavailable(JSException ex) =>
        ex.Message.Contains("IndexedDB is not available", StringComparison.Ordinal)
        || ex.Message.Contains("InvalidStateError", StringComparison.Ordinal)
        || ex.Message.Contains("UnknownError", StringComparison.Ordinal);

    private static string Serialize<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) =>
        JsonSerializer.Serialize(value, info);

    private static T Deserialize<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) =>
        JsonSerializer.Deserialize(json, info) ?? throw new InvalidDataException("Stored data could not be read.");
}
