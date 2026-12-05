# Spec Delta

## Purpose

Protects the dose history that lives only on the user's device from being cleared by the browser, and helps the user keep a recent backup for the cases no browser setting can prevent.

## ADDED Requirements

### Requirement: Requesting persistent storage
The system SHALL ask the browser to mark the app's storage as persistent after an item is saved while storage is not yet persistent, and when the user turns reminders on. It SHALL NOT ask again in the same session after the browser has answered. Browsers without the Storage API SHALL be treated as not persistent, without error.

#### Scenario: First item saved
- **GIVEN** the app's storage is not persistent
- **WHEN** the user saves their first item
- **THEN** the app requests persistent storage from the browser

#### Scenario: Already persistent
- **GIVEN** the browser reports the app's storage is persistent
- **WHEN** the user saves an item
- **THEN** no request is made

### Requirement: Storage section in Settings
Settings SHALL have a **Storage** section that shows whether the data is protected from automatic clearing, the space used by the app (when the browser reports it) and a **Protect my data** button while it is not protected. It SHALL explain that clearing browsing data or uninstalling the app still removes the data, and that exports are the backup.

#### Scenario: Unprotected storage
- **GIVEN** the browser reports the app's storage is not persistent
- **WHEN** the user opens Settings
- **THEN** the Storage section says the data is not protected from automatic clearing and shows **Protect my data**

#### Scenario: Protecting from Settings
- **WHEN** the user selects **Protect my data** and the browser grants persistence
- **THEN** the section says the data is protected and hides the button

#### Scenario: Browser declines
- **WHEN** the user selects **Protect my data** and the browser declines
- **THEN** the section still says the data is not protected and suggests installing the app or exporting regularly

### Requirement: Safari Home Screen tip
On Safari (iOS, iPadOS or macOS) when the app is not running as an installed Home Screen or Dock app, the Storage section SHALL tell the user that Safari may delete the app's data after 7 days without use unless the app is added to the Home Screen.

#### Scenario: Safari browser tab
- **WHEN** the user opens Settings in a Safari tab
- **THEN** the Storage section shows the Home Screen tip

#### Scenario: Installed app
- **WHEN** the user opens Settings in the installed app
- **THEN** the tip is not shown

### Requirement: Last export date
The Storage section SHALL show the local date and time of the last successful export on this device, or "Never" when there has been none.

#### Scenario: After exporting
- **WHEN** the user exports and then opens Settings
- **THEN** the Storage section shows the time of that export

### Requirement: Backup reminder
When at least one item exists and 30 days have passed since the last export (or, with no export, since items were first stored on this device), the Home page SHALL show a reminder to export with an **Export now** action and a dismiss button. Dismissing SHALL hide it for 30 days. Exporting SHALL hide it.

#### Scenario: Overdue backup
- **GIVEN** items exist and the last export was 31 days ago
- **WHEN** the user opens Home
- **THEN** the backup reminder is shown

#### Scenario: Recent backup
- **GIVEN** the last export was 2 days ago
- **WHEN** the user opens Home
- **THEN** no backup reminder is shown

#### Scenario: Never exported, new user
- **GIVEN** items were first stored on this device 3 days ago and there has been no export
- **WHEN** the user opens Home
- **THEN** no backup reminder is shown

#### Scenario: Dismissed
- **WHEN** the user dismisses the reminder
- **THEN** it is not shown again for 30 days
