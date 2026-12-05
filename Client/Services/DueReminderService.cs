using System.Text.Json;
using System.Text.Json.Serialization;
using BlazorApp.Shared;
using Blazored.LocalStorage;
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
}

/// <summary>
/// Keeps the server's reminder schedule (push endpoint, item ids, due times) and the service worker's
/// local copy (with names) in step with the tracked items. Never sends names or history.
/// </summary>
public sealed class DueReminderService : IDueReminderService, IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(400);

    private readonly IJSRuntime _js;
    private readonly ILocalStorageService _localStorage;
    private readonly IAppSettingsService _settings;
    private readonly NavigationManager _navigation;
    private DotNetObjectReference<DueReminderService>? _selfRef;
    private CancellationTokenSource? _debounce;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _started;

    public DueReminderService(IJSRuntime js, ILocalStorageService localStorage, IAppSettingsService settings, NavigationManager navigation)
    {
        _js = js;
        _localStorage = localStorage;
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

    public async Task<bool> HasRemindersOnAsync() => ReminderPlanner.AnyActive(await LoadItemsAsync());

    public async Task<bool> IsSubscribedAsync() =>
        await _js.InvokeAsync<string?>("dueReminders.getSubscriptionEndpoint") is not null;

    private async Task<List<TrackedItem>> LoadItemsAsync()
    {
        var keys = (await _localStorage.KeysAsync()).Where(k => k.StartsWith(nameof(TrackedItem)));
        var items = new List<TrackedItem>();
        foreach (var key in keys)
        {
            var item = await _localStorage.GetItemAsync<TrackedItem>(key);
            if (item is not null)
                items.Add(item);
        }
        return items;
    }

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

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LocalReminder[]))]
[JsonSerializable(typeof(ScheduleBody))]
public partial class ReminderInteropContext : JsonSerializerContext
{
}
