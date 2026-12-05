using System.Text.Json;
using BlazorApp.Shared;
using Microsoft.JSInterop;

namespace BlazorApp.Client.Services;

public class SyncEventService : ISyncEventService
{
	private readonly IJSRuntime _jsRuntime;
	private readonly IAppSettingsService _appSettingsService;
	private readonly IDueReminderService _dueReminderService;

	public SyncEventService(IJSRuntime jsRuntime, IAppSettingsService appSettingsService, IDueReminderService dueReminderService)
	{
		_jsRuntime = jsRuntime;
		_appSettingsService = appSettingsService;
		_dueReminderService = dueReminderService;
	}

	public async Task EnqueueAsync(SyncEvent syncEvent)
	{
		// Every item save, track, delete and import comes through here, so it also refreshes reminders.
		// Reminders have their own consent and don't depend on the posting setting below.
		_dueReminderService.NotifyItemsChanged();

		if (!await _appSettingsService.GetExperimentalCloudflareApiPostingEnabledAsync())
			return;

		var json = JsonSerializer.Serialize(syncEvent, SerializationContext.Default.SyncEvent);
		await _jsRuntime.InvokeVoidAsync("syncPush.enqueueAndPushSyncEvent", json);
	}

	public async Task EnqueueItemChangedAsync(SyncEventType eventType, Guid itemId, Func<Task<string?>>? payload)
	{
		_dueReminderService.NotifyItemsChanged();

		if (!await _appSettingsService.GetExperimentalCloudflareApiPostingEnabledAsync())
			return;

		var syncEvent = new SyncEvent
		{
			EventType = eventType,
			ItemId = itemId,
			Payload = payload is null ? null : await payload(),
		};

		var json = JsonSerializer.Serialize(syncEvent, SerializationContext.Default.SyncEvent);
		await _jsRuntime.InvokeVoidAsync("syncPush.enqueueAndPushSyncEvent", json);
	}
}
