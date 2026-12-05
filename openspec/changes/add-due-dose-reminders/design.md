# Design

## Context

- Items live in localStorage (`TrackedItem{id}`). Service workers can't read localStorage, so they rely on IndexedDB `BlazorTracker` (version 2: stores `auth`, `syncQueue`), which the page fills. App settings (`app-settings:v1`) are already copied to `auth/app-settings:v1` for the service workers.
- The card shows "Next due" from `GetFutureOccurrences(utcNow, 1)` and, in brackets, the spaced suggestion from `GetFutureSpacedOccurrences(utcNow, 1)`.
- The Worker serves the client from the same origin and already authenticates the identity's ES256 JWT (stored in IndexedDB `auth/jwt`, valid 30 days). It routes each identity to `SyncDurableObject` by `idFromName(thumbprint)`. The DO's `fetch` currently treats every POST as an event insert. Its single alarm runs the weekly inactivity check.
- The JWT is only created today when posting **and** periodic-sync consent are both on (`periodic-sync.js` `ensureJwtStored`, called from `initialize`), and it is refreshed only when the app starts.
- `.cloudflare/build.sh` runs `Shared.Tests`, then publishes the client into the Worker's `public/` folder, so the client and Worker are deployed together as one unit.
- Browser options for firing at a set time were assessed and rejected, because none fire reliably once a mobile app is in the background: page timers, service worker timers, Notification Triggers (never released) and Periodic Background Sync (about 12 hours at best). Web Push is the only thing that wakes a closed installed app.

## Goals / Non-Goals

**Goals:**
- A reminder arrives within seconds of its time even when the app is closed.
- The server learns as little as possible: an opaque push endpoint and, for each item, its id and reminder time.
- Reminders don't depend on the experimental event sync.
- The timing rules are tested in `Shared.Tests`. The server alarm logic is tested in the Worker and blocks deploys.

**Non-Goals:**
- Changing how next-due or spaced suggestions are calculated.
- A fallback that works without push. Without push, reminders can't be made reliable.
- Repeats, snoozing, quiet hours, or reminders that follow the user across devices.

## Decisions

**1. `RemindWhenDue` on `TrackedItem` (bool, default false).**
It travels with export and import. A missing property reads as `false`.

**2. Reminder time is the spaced suggestion.**
`ReminderPlanner.Plan(items, utcNow)` in `Shared` returns `[{ itemId, dueAtUtc }]`, using `GetFutureSpacedOccurrences(utcNow, 1)` for items that have the flag on, eligible limits and a result strictly later than `utcNow`. With a single limit of Qty 1 this equals the earliest allowed time. For paracetamol (1/4 h and 4/24 h) taken at 08:00, it is 14:00 rather than 12:00. Covered with fixed times in `Shared.Tests`. The planner has no state, because removing duplicates is the server's job (decision 7).

**3. Separate reminder consent stored in `AppSettings`.**
New `AppSettings` properties `remindersConsent` (bool) and `hideNamesInNotifications` (bool), both missing → false. They are copied to IndexedDB by the existing `app-settings:v1` mirror, so the service worker can read them. The first time a reminder switch is turned on without consent, the editor shows a Fluent dialog that explains what is shared. Accepting sets `remindersConsent`. Withdrawing in Settings sets it false, then `DELETE /api/reminders`, unsubscribes and clears the `reminders` store. Item flags are left alone, and the editor and cards show them as "paused". `openspec/config.yaml` is updated so that a feature's own explicit, off-by-default consent satisfies the off-device rule. *Alternative:* requiring the posting switch. Rejected because it would force people to upload their full dose history just to get reminders.

**4. JWT creation that doesn't depend on posting.**
Expose JWT creation from `periodic-sync.js` (`periodicSyncSetup.getJwt()`), independent of the posting setting. Every reminder upload gets its token through it while consent is on, so the 30-day token is refreshed whenever the app is used. The periodic-sync path keeps its own gating.

**5. Payload-less push. The service worker reads a local copy of the schedule.**
The page writes `reminders` entries `{ itemId, name, dueAtUtc }` to IndexedDB (version bump to 3; every `indexedDB.open` and `onupgradeneeded` in `periodic-sync.js`, `sync-queue.js` and both service workers must create the store). The server sends a push with no body, so there is no payload encryption and the server needs neither `p256dh`/`auth` keys nor names. On `push`, for each entry with `dueAtUtc <= now + 60 s`, the service worker shows a notification with `tag: 'due-' + itemId`. The title is "{Name} is due", or "{Name} has been due since {local time}" when `now - dueAtUtc > 5 min`. When `hideNamesInNotifications` is on, "{Name}" becomes "A dose" (the `itemId` stays in the notification data so tapping still works).

**6. Always show something on `push`.**
Safari cancels subscriptions that receive pushes without showing a notification. If no local entry is due (for example, a dose was tracked offline and the new schedule hadn't reached the server), the service worker shows "{Name}: next dose from {time}". With no entry at all, it shows "A dose may be due".

**7. Schedule upload: replace the whole set.**
`PUT /api/reminders` with a Bearer JWT and body `{ endpoint, reminders: [{ itemId, dueAt }] }`. `DELETE /api/reminders` removes both. The client uploads after every save, track, delete or import that changes the plan, and when the app starts. A failed upload sets `reminders-pending` in IndexedDB. The service worker retries it on `sync` tag `reminders`, and the page retries on its next start. The DO keeps `sent_at` when an item's `due_at` is unchanged, which prevents duplicate pushes.

**8. Durable Object: `reminders` table plus a combined alarm.**
New Drizzle migration: `reminders(item_id PK, due_at, sent_at NULL)`, plus storage keys `pushEndpoint`, `lastScheduleAt` and `nextInactivityCheckAt`. On PUT: drop rows left out of the body, upsert the rest (clearing `sent_at` when `due_at` changes), ignore `due_at <= now`, reject more than 100 entries, then set the alarm. The alarm fires at `min(earliest unsent due_at, nextInactivityCheckAt)`. In `alarm()`: run the inactivity check if it is due; send one push for all unsent reminders with `due_at <= now`, and stamp `sent_at`; set the alarm again. *Alternative:* a Cron Trigger. Rejected because it can't enumerate DOs and is only accurate to the minute.

**9. Inactivity rule counts schedule uploads.**
The DO is deleted only when the later of the last event received and `lastScheduleAt` is more than 30 days ago.

**10. VAPID in the Worker with WebCrypto.**
Secret `VAPID_PRIVATE_KEY` (P-256 JWK); the public key (raw uncompressed, base64url) is derived from its `x`/`y`. Each push: `POST` with `TTL: 3600`, `Urgency: high`, `Content-Length: 0`, `Authorization: vapid t=<ES256 JWT {aud: endpoint origin, exp: now+12h, sub: "https://<app origin>"}>, k=<public key>`. `GET /api/push/vapid-public-key` serves the public key. 404/410 → delete the endpoint and reminders. 429/5xx → retry after 60 s, up to 3 times.

**11. Push endpoint allowlist.**
Only `https:` endpoints on `fcm.googleapis.com`, `*.push.services.mozilla.com`, `*.push.apple.com` and `*.notify.windows.com`.

**12. Client subscription flow.**
Switch on → if there is no consent, show the dialog (decline reverts the switch) → `Notification.requestPermission()` → fetch the VAPID key → `pushManager.subscribe({ userVisibleOnly: true, applicationServerKey })` → save on **Save** → upload. Any failure reverts the switch with a reason. When the last active item is turned off: DELETE, unsubscribe and clear the store, but keep consent.

**13. Identity change on import.**
Importing identity keys changes the JWT `sub`, so the user moves to a different DO. Before `Import.razor` writes the new keys, it calls `DueReminderService.ClearServerAsync()` with the **old** token (DELETE, unsubscribe). After import, it re-plans and uploads under the new identity. If the DELETE fails (offline), the old DO stops pushing anyway once its 404/410 handling fires on the dropped subscription, or after 30 days of inactivity.

**14. `notificationclick`.**
Focus an existing window and post `{ type: 'OPEN_ITEM', itemId }`, or `openWindow('./?item=' + itemId)`. Home scrolls to and highlights the card, then removes the query. It never writes an occurrence.

**15. Beta label and per-device note.**
A `FluentBadge` "Beta" next to the editor switch and the Settings heading. Settings states that reminders apply only to this device.

**16. Worker tests in the build gate.**
`build.sh` runs `npm ci && npm test && npm run typecheck` in `weathered-base-bad8` before `dotnet publish`. Any failure stops the deploy.

**17. Reading the schedule back for troubleshooting.**
`GET /api/reminders` returns what the identity's Durable Object holds: `hasEndpoint`, the endpoint's host (not the full URL, which is a capability), `retryAt`, and `{ itemId, dueAt, sentAt }` per reminder. Settings joins it with the device's local copy (which has the names) and shows each reminder as scheduled, sent or "Not on server". `reminders.js` records the outcome of the last upload (`reminders-last-result`: time, ok, HTTP status or "network") in the `auth` store, so Settings can say whether the device's latest plan reached the server. Nothing new leaves the device.

## Risks / Trade-offs

- [Push service delay under Android Doze or iOS power saving] → `Urgency: high`. TTL is 1 hour, and late notifications say when the dose fell due, so a late reminder can't be mistaken for one on time.
- [A spaced reminder fires later than the earliest allowed time] → Chosen on purpose to spread doses out. The card still shows the earliest allowed "Next due".
- [The schedule on the server is out of date after an offline track] → Decision 6 shows the corrected time, and background sync retries the upload.
- [iOS only allows push for an installed home-screen app] → Settings and the editor show "Install the app to your home screen to get reminders" when `PushManager` is missing.
- [Item ids and due times leave the device without the posting switch] → Separate, explicit, off-by-default consent with a dialog that lists exactly what is sent. No names or history. Data is deleted when consent is withdrawn, the last reminder is turned off, or after 30 days of inactivity. The project config is amended to match.
- [The same item on two devices reminds twice] → Accepted and documented. It goes away if sync ever merges items between devices.
- [Abuse: many identities scheduling pushes] → 100 reminders per identity, endpoint allowlist, one push per alarm run.
- [Losing the VAPID private key cancels every subscription] → Keep it as a Worker secret, documented in the README. On a key mismatch, the client unsubscribes and subscribes again.
- [Bumping IndexedDB to version 3 when some script still opens version 2] → All of them change together, verified by searching for `DB_VERSION`/`authDbVersion`. An old cached service worker at version 2 fails to open and skips that sync attempt until the new worker takes over.
- [Worker tests make the build slower and add npm to it] → Acceptable. `npm ci` is cached by Cloudflare's build image.

## Migration Plan

1. Generate a VAPID key and set the `VAPID_PRIVATE_KEY` Worker secret in Cloudflare before the first deploy that contains this change.
2. Deploy as usual. The client and Worker ship together from `build.sh`. The new routes and table are additive. Existing DO data and alarms stay valid (`nextInactivityCheckAt` defaults to now + 1 week if missing). Older items and settings read with reminders off.
3. Rollback: redeploy the previous build. The previous Worker ignores the `reminders` table, and its alarm handler only runs the weekly check, so no further pushes are sent. The previous client ignores the new flags.

## Open Questions

- Should reminders that were dropped after the 1-hour TTL be shown when the app is next opened?
