# sync-client Specification

## Purpose
Experimental, opt-in upload of item changes from the browser to the Cloudflare sync API. It is off by default; when off, no data leaves the device. Implemented in `Client/Services/SyncEventService.cs`, `Client/Services/AppSettingsService.cs`, `Client/Services/PeriodicSyncService.cs`, `Shared/SyncEvent.cs`, `Client/wwwroot/js/periodic-sync.js`, `sync-queue.js`, `sync-push.js` and both service workers. The client only uploads; nothing is downloaded or merged back.

## Requirements

### Requirement: Opt-in setting
The Settings page SHALL offer an "Enable Cloudflare/API posting" switch, off by default, stored as `experimentalCloudflareApiPostingEnabled` in localStorage key `app-settings:v1`. The setting SHALL be mirrored into IndexedDB database `BlazorTracker` (version 2), store `auth`, key `app-settings:v1`, so service workers can read it. Turning it on SHALL set up periodic sync; turning it off SHALL unregister periodic sync.

#### Scenario: Default state
- **WHEN** a new user opens Settings
- **THEN** the posting switch is off

### Requirement: Nothing is sent while disabled
While the setting is off, the system MUST NOT queue or send sync events, and service workers MUST skip all sync work.

#### Scenario: Tracking with sync disabled
- **WHEN** the user tracks a dose with the setting off
- **THEN** no event is added to the sync queue and no request is made to `/api/sync/event`

### Requirement: Sync events
Every change to an item SHALL produce a sync event with a new `EventId` (GUID), `EventType` (`Created`, `Updated` or `Deleted`, serialised as strings), `ItemId`, UTC `Timestamp` and `Payload` holding a JSON snapshot of the whole item, or null for `Deleted`. Events SHALL be raised when an item is saved (`Created` when new), tracked, favourited or unfavourited, imported (`Created`) and deleted (`Deleted`).

#### Scenario: Delete event
- **WHEN** an item is deleted with the setting on
- **THEN** a `Deleted` event with a null payload is queued

### Requirement: Durable queue and immediate push
When the setting is on, each event SHALL first be stored in IndexedDB store `syncQueue` (keyed by event id) with status `pending`. The system SHALL then create a fresh token and POST every pending event to `/api/sync/event` with `Authorization: Bearer {token}`, mark each accepted event as `sent` and delete sent events. If there is no token, or any event fails, it SHALL register a Background Sync with tag `sync-event` to retry.

#### Scenario: Offline when tracking
- **WHEN** the user tracks a dose while offline
- **THEN** the event stays `pending` in the queue and a `sync-event` background sync is registered

### Requirement: Background retry
When a service worker receives the `sync-event` Background Sync, and the setting is on and a stored token exists, it SHALL POST all pending events and remove those accepted.

#### Scenario: Connectivity restored
- **WHEN** the browser fires `sync-event` after coming back online
- **THEN** the pending events are sent and removed from the queue

### Requirement: Identity tokens
The client SHALL create ES256 JWTs from the browser identity: header `alg` "ES256", `typ` "JWT", `kid` set to the RFC 7638 thumbprint of the public key and `jwk` set to the public JWK; payload `sub` set to the same thumbprint, `iat` now and `exp` 30 days later; signed with the identity's private key. The latest token SHALL be stored in IndexedDB store `auth` under key `jwt` for service workers. No token SHALL be created when the identity keys are not JWKs.

#### Scenario: Token for placeholder identity
- **WHEN** the identity uses placeholder keys
- **THEN** no token is created and events stay queued

### Requirement: Periodic background sync registration
When the app layout first renders and the setting is on, the client SHALL register Periodic Background Sync with tag `sync` and a minimum interval of 12 hours, provided the browser supports it and permission is not denied. Before registering it SHALL ask the user once with a confirm dialog and remember the answer in localStorage key `periodic-background-sync:consent:v1` (`allowed`, `declined`, `denied` or `unsupported`).

#### Scenario: User declines background sync
- **WHEN** the user cancels the "Allow background sync?" dialog
- **THEN** `declined` is stored and the user is not asked again

### Requirement: Periodic background sync handling
On a `sync` periodic event, a service worker with the setting on and a stored token SHALL POST `{}` to `/api/sync` and then send any pending events.

#### Scenario: Periodic catch-up
- **WHEN** the browser fires the `sync` periodic event while events are pending
- **THEN** the service worker checks the token with `/api/sync` and sends the pending events
