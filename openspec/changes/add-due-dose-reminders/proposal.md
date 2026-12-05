# Proposal

## Why

P4nda Tracker already works out when each item is next due, but the user only sees it if they open the app and look. The dose limits stop doses being taken too early. Nothing helps people take a regular dose on time.

The app is mostly installed on phones. There, a page timer stops once the app goes to the background, and browsers offer no way to schedule a notification for later. So a reminder that arrives on time when the app is closed needs a server to send a Web Push at the due time. The existing per-identity Durable Object, with its alarm, can do that.

## What Changes

- New per-item **Remind me when due** setting, off by default, saved with the item. Shipped with a **Beta** label.
- Reminders have **their own consent**, separate from the experimental event sync (**Enable Cloudflare/API posting**). The first time any item's reminder is turned on, a dialog explains exactly what is sent (push endpoint, item ids, due times; no names or history) before the browser asks for notification permission. Consent can be withdrawn in Settings. Withdrawing deletes the server data and unsubscribes, but **keeps** the item flags, shown as paused, so giving consent again resumes them.
- Turning a reminder on subscribes the browser to Web Push. If permission, push support or the server fails, the switch is turned off again and the editor explains why.
- The client sends the server a minimal reminder schedule: the push endpoint, plus each opted-in item's id and reminder time. The reminder time is the item's **spaced suggestion**, the time that spreads doses through the day (for limits with Qty 1 this equals the earliest allowed time). The schedule is re-sent whenever items change.
- The identity's Durable Object sets its alarm for the earliest reminder and sends a **payload-less** Web Push (signed with VAPID, delivered up to 1 hour late). The service worker looks the item up in a local copy of the schedule and shows "{Name} is due", or "{Name} has been due since {time}" when the push arrives late. A Settings switch **Hide item names in notifications** replaces the name with generic text.
- Each due time is pushed at most once, with no repeats if the dose isn't taken. A due time that has already passed when the schedule is sent is not pushed. There are no quiet hours; the phone's Do Not Disturb applies.
- Tapping the notification opens the app on Home and highlights that item's card. It **never** records a dose.
- Reminders are per device. Settings says so.
- Settings gains a Reminders section: consent, permission and subscription status, the hide-names switch, what is shared, and the per-device note.
- On the server, the Durable Object's single alarm now covers both reminders and the weekly inactivity check. New routes let a client set and clear its schedule, and serve the VAPID public key.
- The Cloudflare build also runs the Worker's tests and typecheck before publishing.

Out of scope: snoozing, repeat reminders, quiet hours, a "Track" button on the notification, and syncing reminders between devices.

## Capabilities

### New Capabilities
- `dose-reminders`: client behaviour for reminders. Covers opting in and reminder consent, permission and subscription, which time is used, what is sent to the server and what stays on the device, how notifications are shown (including late delivery and hidden names), what tapping does, pausing and cleanup, identity changes, and the Settings status.

### Modified Capabilities
- `tracked-items`: the tracked item data gains a **Remind me when due** flag that reads safely from older data, and the editor gains a switch for it.
- `sync-client`: the settings copy in IndexedDB moves to database version 3, which adds a `reminders` store.
- `sync-api`: new VAPID key, reminder schedule and push delivery behaviour. The per-identity store gains a reminder table and routes beyond event upload. Inactive data deletion counts schedule uploads as activity and shares the alarm with reminders.

## Impact

- `openspec/config.yaml`: the project context's off-device rule is widened to allow a feature's own explicit, off-by-default opt-in as well as the posting setting.
- `Shared/TrackedItem.cs`: new `RemindWhenDue` bool. Older stored items and export files that lack it read as `false`. No change to the limit, safety-timestamp or next-due logic. New pure `ReminderPlanner` in `Shared`, built on `GetFutureSpacedOccurrences`.
- `Shared/AppSettings.cs`: new reminder consent and hide-names settings. Older settings JSON reads them as off.
- Client: `Edit.razor` (switch, consent dialog, subscribe flow), new `DueReminderService`, new `reminders.js` interop, `Home.razor` / `TrackedItemComponent.razor` (highlight from `?item=`), `Settings.razor` (Reminders section), `Import.razor` (moving reminders when the identity changes), and both service workers (`push`, `notificationclick`, and a retry for schedule uploads). The JWT is created for reminders whether or not posting is on (today `periodic-sync.js` only creates it when posting is on). IndexedDB `BlazorTracker` gains a `reminders` store, which needs a database version bump to 3 in every place that opens it.
- Worker (`weathered-base-bad8/`): new endpoints `GET /api/push/vapid-public-key`, `PUT /api/reminders` and `DELETE /api/reminders`. `SyncDurableObject` gains routing by path, a `reminders` table (Drizzle migration), a combined alarm and VAPID push sending (WebCrypto ES256, no Node dependency). New Worker secret `VAPID_PRIVATE_KEY` (the public key is derived from it). A new `vitest` dev dependency.
- `.cloudflare/build.sh`: runs `npm ci`, `npm test` and `npm run typecheck` for the Worker. The client and Worker are deployed together.
- Third parties: the browser's push service (Google FCM, Mozilla, Apple, Microsoft) learns that a push was sent to a subscription, but sees no content.
