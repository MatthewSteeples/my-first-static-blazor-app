using System;
using System.Text.Json.Serialization;

namespace BlazorApp.Shared;

public sealed class AppSettings
{
    [JsonPropertyName("experimentalCloudflareApiPostingEnabled")]
    public bool ExperimentalCloudflareApiPostingEnabled { get; set; }

    /// <summary>
    /// Consent to send the push endpoint, item ids and reminder times to the server for due-dose reminders.
    /// Independent of <see cref="ExperimentalCloudflareApiPostingEnabled"/>.
    /// </summary>
    [JsonPropertyName("remindersConsent")]
    public bool RemindersConsent { get; set; }

    [JsonPropertyName("hideNamesInNotifications")]
    public bool HideNamesInNotifications { get; set; }

    /// <summary>When the user last exported a backup on this device (UTC), or null.</summary>
    [JsonPropertyName("lastExportUtc")]
    public DateTime? LastExportUtc { get; set; }

    /// <summary>When items were first stored on this device (UTC), the baseline for the backup reminder before any export.</summary>
    [JsonPropertyName("firstItemsStoredUtc")]
    public DateTime? FirstItemsStoredUtc { get; set; }

    /// <summary>When the user last dismissed the backup reminder (UTC), or null.</summary>
    [JsonPropertyName("backupReminderDismissedUtc")]
    public DateTime? BackupReminderDismissedUtc { get; set; }
}
