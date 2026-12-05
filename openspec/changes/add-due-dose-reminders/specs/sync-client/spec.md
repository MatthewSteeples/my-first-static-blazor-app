# Spec Delta

## ADDED Requirements

### Requirement: Reminder settings mirrored for service workers
The IndexedDB copy of `app-settings:v1` SHALL include the reminder consent and **Hide item names in notifications** settings, and SHALL be updated whenever either changes, so service workers can read them.

#### Scenario: Hide-names setting reaches the service worker
- **WHEN** the user turns on **Hide item names in notifications**
- **THEN** the IndexedDB copy of `app-settings:v1` has it on

## MODIFIED Requirements

### Requirement: Opt-in setting
The Settings page SHALL offer an "Enable Cloudflare/API posting" switch, off by default, stored as `experimentalCloudflareApiPostingEnabled` in localStorage key `app-settings:v1`. The setting SHALL be mirrored into IndexedDB database `BlazorTracker` (version 3), store `auth`, key `app-settings:v1`, so service workers can read it. Turning it on SHALL set up periodic sync; turning it off SHALL unregister periodic sync.

#### Scenario: Default state
- **WHEN** a new user opens Settings
- **THEN** the posting switch is off

#### Scenario: Upgrading from database version 2
- **GIVEN** a browser with `BlazorTracker` at version 2 holding a stored token and queued events
- **WHEN** the updated app opens the database
- **THEN** it is upgraded to version 3 with a `reminders` store added, and the token and queued events are kept
