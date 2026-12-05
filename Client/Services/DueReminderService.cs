using System.Text.Json;
using System.Text.Json.Serialization;
using BlazorApp.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace BlazorApp.Client.Services;

public enum ReminderEnableResult
{
    Enabled,
    Unsupported,
    PermissionDenied,
    ServerUnavailable,
}

public enum ReminderPermission
{
    Unsupported,
    NotAsked,
    Allowed,
    Blocked,
}

public interface IDueReminderService
{
    Task StartAsync();

    /// <summary>Debounced: re-plans and uploads after items are saved, tracked, deleted or imported.</summary>
    void NotifyItemsChanged();

    Task RefreshAsync();

    /// <summary>Permission + push subscription for turning a reminder on. Consent must already be given.</summary>
    Task<ReminderEnableResult> EnableAsync();

    Task GiveConsentAsync();

    /// <summary>Deletes server data and unsubscribes. Item flags are kept (paused).</summary>
    Task WithdrawConsentAsync();

    /// <summary>Deletes server data under the current identity and unsubscribes (used before identity keys change).</summary>
    Task ClearServerAsync();

    Task<ReminderPermission> GetPermissionAsync();

    Task<bool> IsSubscribedAsync();

    /// <summary>True when any item has "Remind me when due" on (active or paused).</summary>
    Task<bool> HasRemindersOnAsync();

    /// <summary>Troubleshooting: this device's planned reminders joined with what the server holds.</summary>
    Task<ReminderStatusReport> GetStatusAsync();
}

public enum UpcomingReminderState
{
    /// <summary>The server holds the same due time and hasn't sent it yet.</summary>
    Scheduled,
    /// <summary>The server has sent the push for this due time.</summary>
    Sent,
    /// <summary>The device planned it but the server doesn't hold this due time.</summary>
    NotOnServer,
    /// <summary>The server holds it but the device no longer plans it.</summary>
    ServerOnly,
    /// <summary>The server couldn't be reached, so only the device's plan is known.</summary>
    Unknown,
}

public sealed record UpcomingReminder(
    string ItemId,
    string Name,
    DateTime DueAtUtc,
    UpcomingReminderState State,
    DateTime? ServerDueAtUtc,
    DateTime? SentAtUtc);

public sealed record LastUploadResult(DateTime AtUtc, string Method, bool Ok, string Status, string Source);

public sealed record ReminderStatusReport(
    /// <summary>Null when the server was reached; otherwise "network", "no-token" or an HTTP status.</summary>
    string? ServerError,
    bool HasEndpoint,
    string? EndpointHost,
    DateTime? ServerLastScheduleAtUtc,
    DateTime? RetryAtUtc,
    bool UploadPending,
    LastUploadResult? LastUpload,
    IReadOnlyList<UpcomingReminder> Reminders);

/// <summary>
/// Keeps the server's reminder schedule (push endpoint, item ids, due times) and the service worker's
/// local copy (with names) in step with the tracked items. Never sends names or history.
/// </summary>
public sealed class DueReminderService : IDueReminderService, IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(400);

    private readonly IJSRuntime _js;
    private readonly IItemStore _itemStore;
    private readonly IAppSettingsService _settings;
    private readonly NavigationManager _navigation;
    private DotNetObjectReference<DueReminderService>? _selfRef;
    private CancellationTokenSource? _debounce;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _started;

    public DueReminderService(IJSRuntime js, IItemStore itemStore, IAppSettingsService settings, NavigationManager navigation)
    {
        _js = js;
        _itemStore = itemStore;
        _settings = settings;
        _navigation = navigation;
    }

    public async Task StartAsync()
    {
        if (_started)
            return;
        _started = true;

        _selfRef = DotNetObjectReference.Create(this);
        await _js.InvokeVoidAsync("dueReminders.listenForOpenItem", _selfRef);
        await _js.InvokeVoidAsync("dueReminders.listenForVisibility", _selfRef);
        await RefreshAsync();
    }

    public void NotifyItemsChanged()
    {
        _debounce?.Cancel();
        var cts = _debounce = new CancellationTokenSource();
        _ = Task.Delay(Debounce, cts.Token).ContinueWith(
            async t => { if (!t.IsCanceled) await RefreshAsync(); },
            TaskScheduler.Default).Unwrap();
    }

    [JSInvokable]
    public Task OnVisible() => RefreshAsync();

    [JSInvokable]
    public void OpenItem(string? itemId)
    {
        // Only navigates: tapping a reminder never records a dose.
        _navigation.NavigateTo(string.IsNullOrEmpty(itemId) ? "/" : $"/?item={Uri.EscapeDataString(itemId)}");
    }

    public async Task RefreshAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            var settings = await _settings.GetAsync();
            if (!settings.RemindersConsent)
            {
                // A DELETE may still be owed from withdrawing consent while offline.
                if (await _js.InvokeAsync<bool>("dueReminders.isUploadPending"))
                    await _js.InvokeAsync<bool>("dueReminders.upload", "DELETE", null);
                return;
            }

            var items = await LoadItemsAsync();
            if (!ReminderPlanner.AnyActive(items))
            {
                if (await IsSubscribedAsync())
                    await ClearServerCoreAsync();
                return;
            }

            var endpoint = await _js.InvokeAsync<string?>("dueReminders.getSubscriptionEndpoint");
            if (endpoint is null)
            {
                // Subscription lost (permission revoked, browser data cleared, key rotation): try once to restore it.
                var subscribed = await _js.InvokeAsync<SubscribeResult>("dueReminders.subscribe");
                endpoint = subscribed.Endpoint;
                if (endpoint is null)
                    return;
            }

            var plan = ReminderPlanner.Plan(items, DateTime.UtcNow);
            var names = items.ToDictionary(i => i.Id, i => i.Name ?? string.Empty);

            var local = plan.Select(p => new LocalReminder(
                p.ItemId.ToString(),
                names.GetValueOrDefault(p.ItemId, string.Empty),
                ToIso(p.DueAtUtc))).ToArray();
            await _js.InvokeVoidAsync("dueReminders.writeLocalSchedule",
                JsonSerializer.Serialize(local, ReminderInteropContext.Default.LocalReminderArray));

            // Only the endpoint, item ids and due times go to the server.
            var body = new ScheduleBody(endpoint, plan.Select(p => new ScheduleEntry(p.ItemId.ToString(), ToIso(p.DueAtUtc))).ToArray());
            await _js.InvokeAsync<bool>("dueReminders.upload", "PUT",
                JsonSerializer.Serialize(body, ReminderInteropContext.Default.ScheduleBody));
        }
        catch (JSException)
        {
            // Reminders are best-effort; a failed refresh is retried on the next change or app start.
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public async Task<ReminderEnableResult> EnableAsync()
    {
        var permission = await _js.InvokeAsync<string>("dueReminders.requestPermission");
        switch (permission)
        {
            case "unsupported":
                return ReminderEnableResult.Unsupported;
            case "granted":
                break;
            default:
                return ReminderEnableResult.PermissionDenied;
        }

        var result = await _js.InvokeAsync<SubscribeResult>("dueReminders.subscribe");
        return result.Error switch
        {
            null => ReminderEnableResult.Enabled,
            "unsupported" => ReminderEnableResult.Unsupported,
            "denied" => ReminderEnableResult.PermissionDenied,
            _ => ReminderEnableResult.ServerUnavailable,
        };
    }

    public async Task GiveConsentAsync()
    {
        await _settings.SetRemindersConsentAsync(true);
        await RefreshAsync();
    }

    public async Task WithdrawConsentAsync()
    {
        await _settings.SetRemindersConsentAsync(false);
        await ClearServerAsync();
    }

    public async Task ClearServerAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            await ClearServerCoreAsync();
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task ClearServerCoreAsync()
    {
        await _js.InvokeAsync<bool>("dueReminders.upload", "DELETE", null);
        await _js.InvokeVoidAsync("dueReminders.unsubscribe");
        await _js.InvokeVoidAsync("dueReminders.clearLocalSchedule");
    }

    public async Task<ReminderPermission> GetPermissionAsync()
    {
        return await _js.InvokeAsync<string>("dueReminders.getPermission") switch
        {
            "granted" => ReminderPermission.Allowed,
            "denied" => ReminderPermission.Blocked,
            "default" => ReminderPermission.NotAsked,
            _ => ReminderPermission.Unsupported,
        };
    }

    public async Task<ReminderStatusReport> GetStatusAsync()
    {
        var localJson = await _js.InvokeAsync<string>("dueReminders.getLocalStatus");
        var local = JsonSerializer.Deserialize(localJson, ReminderInteropContext.Default.LocalStatus)
            ?? new LocalStatus([], null, false);

        var serverJson = await _js.InvokeAsync<string>("dueReminders.getServerSchedule");
        var server = JsonSerializer.Deserialize(serverJson, ReminderInteropContext.Default.ServerSchedule)
            ?? new ServerSchedule(null, false, null, null, null, null);

        var serverRows = (server.Reminders ?? [])
            .GroupBy(r => r.ItemId.ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.First());

        var rows = new List<UpcomingReminder>();
        var seen = new HashSet<string>();
        foreach (var entry in local.Entries)
        {
            var key = entry.ItemId.ToLowerInvariant();
            seen.Add(key);
            var due = ParseUtc(entry.DueAtUtc) ?? DateTime.MinValue;
            serverRows.TryGetValue(key, out var onServer);
            var serverDue = onServer is null ? null : ParseUtc(onServer.DueAt);
            var sentAt = onServer is null ? null : ParseUtc(onServer.SentAt);

            var state = server.Error is not null ? UpcomingReminderState.Unknown
                : serverDue != due ? UpcomingReminderState.NotOnServer
                : sentAt is null ? UpcomingReminderState.Scheduled
                : UpcomingReminderState.Sent;
            rows.Add(new UpcomingReminder(entry.ItemId, entry.Name, due, state, serverDue, sentAt));
        }

        if (server.Error is null)
        {
            var names = (await LoadItemsAsync()).ToDictionary(i => i.Id.ToString(), i => i.Name ?? string.Empty);
            foreach (var (key, onServer) in serverRows.Where(kv => !seen.Contains(kv.Key)))
            {
                var due = ParseUtc(onServer.DueAt) ?? DateTime.MinValue;
                rows.Add(new UpcomingReminder(key, names.GetValueOrDefault(key, string.Empty), due,
                    UpcomingReminderState.ServerOnly, due, ParseUtc(onServer.SentAt)));
            }
        }

        var last = local.LastResult is { } r && ParseUtc(r.At) is { } at
            ? new LastUploadResult(at, r.Method ?? string.Empty, r.Ok, r.Status ?? string.Empty, r.Source ?? "page")
            : null;

        return new ReminderStatusReport(
            server.Error,
            server.HasEndpoint,
            server.EndpointHost,
            ParseUtc(server.LastScheduleAt),
            ParseUtc(server.RetryAt),
            local.Pending,
            last,
            rows.OrderBy(x => x.DueAtUtc).ToList());
    }

    private static DateTime? ParseUtc(string? iso) =>
        DateTime.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var value)
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : null;

    public async Task<bool> HasRemindersOnAsync() => ReminderPlanner.AnyActive(await LoadItemsAsync());

    public async Task<bool> IsSubscribedAsync() =>
        await _js.InvokeAsync<string?>("dueReminders.getSubscriptionEndpoint") is not null;

    // Summaries are enough: planning needs only recent doses, names and flags.
    private Task<List<ItemSummary>> LoadItemsAsync() => _itemStore.LoadSummariesAsync();

    private static string ToIso(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);

    public void Dispose()
    {
        _debounce?.Cancel();
        _selfRef?.Dispose();
    }

}

// JS interop shapes, source-generated so trimming in published builds can't strip them.
public sealed record SubscribeResult(string? Endpoint, string? Error);
public sealed record LocalReminder(string ItemId, string Name, string DueAtUtc);
public sealed record ScheduleEntry(string ItemId, string DueAt);
public sealed record ScheduleBody(string Endpoint, ScheduleEntry[] Reminders);
public sealed record LastResultEntry(string? At, string? Method, bool Ok, string? Status, string? Source);
public sealed record LocalStatus(LocalReminder[] Entries, LastResultEntry? LastResult, bool Pending);
public sealed record ServerReminder(string ItemId, string DueAt, string? SentAt);
public sealed record ServerSchedule(
    string? Error, bool HasEndpoint, string? EndpointHost, string? LastScheduleAt, string? RetryAt, ServerReminder[]? Reminders);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LocalReminder[]))]
[JsonSerializable(typeof(ScheduleBody))]
[JsonSerializable(typeof(LocalStatus))]
[JsonSerializable(typeof(ServerSchedule))]
public partial class ReminderInteropContext : JsonSerializerContext
{
}
