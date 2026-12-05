using BlazorApp.Shared;

namespace BlazorApp.Client.Services;

public interface ISyncEventService
{
	Task EnqueueAsync(SyncEvent syncEvent);

	/// <summary>
	/// Records an item change. <paramref name="payload"/> (the full item JSON, which needs the whole history)
	/// is only built when posting is on, so tracking stays cheap for everyone else.
	/// </summary>
	Task EnqueueItemChangedAsync(SyncEventType eventType, Guid itemId, Func<Task<string?>>? payload);
}
