using BlazorApp.Shared;
using Blazored.LocalStorage;
using Microsoft.JSInterop;

namespace BlazorApp.Client.Services;

public interface IAppSettingsService
{
    Task<AppSettings> GetAsync();
    Task<bool> GetExperimentalCloudflareApiPostingEnabledAsync();
    Task SetExperimentalCloudflareApiPostingEnabledAsync(bool enabled);
    Task SetRemindersConsentAsync(bool consent);
    Task SetHideNamesInNotificationsAsync(bool hide);

    /// <summary>Changes settings that service workers don't read (backup and storage dates) and saves them.</summary>
    Task UpdateLocalAsync(Action<AppSettings> change);
}

public sealed class AppSettingsService : IAppSettingsService
{
    public const string StorageKey = "app-settings:v1";

    private readonly ILocalStorageService _localStorage;
    private readonly IJSRuntime _jsRuntime;
    private AppSettings? _cachedSettings;

    public AppSettingsService(ILocalStorageService localStorage, IJSRuntime jsRuntime)
    {
        _localStorage = localStorage;
        _jsRuntime = jsRuntime;
    }

    public async Task<AppSettings> GetAsync()
    {
        if (_cachedSettings != null)
            return _cachedSettings;

        _cachedSettings = await _localStorage.GetItemAsync<AppSettings>(StorageKey) ?? new AppSettings();
        return _cachedSettings;
    }

    public async Task<bool> GetExperimentalCloudflareApiPostingEnabledAsync()
    {
        var settings = await GetAsync();
        return settings.ExperimentalCloudflareApiPostingEnabled;
    }

    public async Task SetExperimentalCloudflareApiPostingEnabledAsync(bool enabled)
    {
        var settings = await GetAsync();
        if (settings.ExperimentalCloudflareApiPostingEnabled == enabled)
            return;

        settings.ExperimentalCloudflareApiPostingEnabled = enabled;
        await _localStorage.SetItemAsync(StorageKey, settings);
        await _jsRuntime.InvokeVoidAsync("syncPostingSettings.setEnabled", enabled);
    }

    public async Task SetRemindersConsentAsync(bool consent)
    {
        var settings = await GetAsync();
        settings.RemindersConsent = consent;
        await SaveAndMirrorAsync(settings);
    }

    public async Task SetHideNamesInNotificationsAsync(bool hide)
    {
        var settings = await GetAsync();
        settings.HideNamesInNotifications = hide;
        await SaveAndMirrorAsync(settings);
    }

    public async Task UpdateLocalAsync(Action<AppSettings> change)
    {
        var settings = await GetAsync();
        change(settings);
        await _localStorage.SetItemAsync(StorageKey, settings);
    }

    // The service worker reads reminder settings from the IndexedDB copy of app-settings:v1.
    private async Task SaveAndMirrorAsync(AppSettings settings)
    {
        await _localStorage.SetItemAsync(StorageKey, settings);
        await _jsRuntime.InvokeVoidAsync("syncPostingSettings.mirrorToIndexedDb");
    }
}
