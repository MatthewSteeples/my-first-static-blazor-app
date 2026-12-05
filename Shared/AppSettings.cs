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
}
