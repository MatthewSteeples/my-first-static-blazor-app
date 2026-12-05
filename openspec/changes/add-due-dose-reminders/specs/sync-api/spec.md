# Spec Delta

## ADDED Requirements

### Requirement: VAPID public key endpoint
`GET /api/push/vapid-public-key` SHALL return the server's VAPID public key as a base64url string, with no authentication required.

#### Scenario: Fetching the key
- **WHEN** a client requests `GET /api/push/vapid-public-key`
- **THEN** the response is 200 with `{ "publicKey": "<base64url>" }`

### Requirement: Reminder schedule endpoint
`PUT /api/reminders` SHALL require a Bearer token (401 if missing or invalid). The body SHALL be `endpoint`, an https URL on an allowed push-service host, and `reminders`, at most 100 objects each with an `itemId` UUID and a `dueAt` ISO timestamp (400 otherwise). It SHALL replace the endpoint and reminders of the Durable Object named by the token's `sub`.

#### Scenario: Endpoint not on the allowlist
- **WHEN** an authenticated request has `endpoint` "https://example.com/hook"
- **THEN** the response is 400 and nothing is stored

#### Scenario: Too many reminders
- **WHEN** an authenticated request has 101 reminders
- **THEN** the response is 400

### Requirement: Reminder schedule deletion
`DELETE /api/reminders` SHALL require a Bearer token (401 if missing or invalid) and SHALL remove the identity's push endpoint and all of its reminders, responding 204 even if none were stored.

#### Scenario: Clearing reminders
- **GIVEN** an identity with a push endpoint and two reminders
- **WHEN** it calls `DELETE /api/reminders`
- **THEN** the response is 204 and no push is ever sent for those reminders

### Requirement: Reminder schedule lookup
`GET /api/reminders` SHALL require a Bearer token (401 if missing or invalid) and SHALL return the identity's stored schedule: whether a push endpoint is stored, its host, when the schedule was last stored, any pending push retry time, and each reminder's `itemId`, `dueAt` and `sentAt` (null while unsent). It SHALL NOT return the full endpoint URL.

#### Scenario: Reading the schedule
- **GIVEN** an identity whose 13:08 reminder is unsent and whose 09:00 reminder was pushed at 09:00
- **WHEN** it calls `GET /api/reminders`
- **THEN** the response is 200, `hasEndpoint` is true, and it lists the 13:08 reminder with `sentAt` null and the 09:00 reminder with `sentAt` 09:00

#### Scenario: Nothing stored
- **WHEN** an identity with no endpoint calls `GET /api/reminders`
- **THEN** the response is 200 with `hasEndpoint` false and no reminders

### Requirement: Reminder storage
Each identity's Durable Object SHALL store at most one push endpoint and one reminder per item. A replacement SHALL drop items left out of it, ignore reminders whose due time has passed, and keep an item's "sent" state only when its due time is unchanged.

#### Scenario: Same due time sent again
- **GIVEN** an item's 12:00 reminder was pushed at 12:00
- **WHEN** at 12:05 the client sends the schedule again with that item still due at 12:00
- **THEN** no second push is sent for it

#### Scenario: New due time
- **GIVEN** an item's 12:00 reminder was pushed
- **WHEN** the client sends the item due at 16:10
- **THEN** a push is sent at 16:10

### Requirement: Reminder delivery
The Durable Object SHALL wake at the earliest unsent reminder time and send one Web Push with no body to the stored endpoint, covering every reminder that is due then. The push SHALL be signed with VAPID and sent with `TTL` 3600 and `Urgency` high. The reminders it covers SHALL be marked sent.

#### Scenario: Two items due together
- **GIVEN** two reminders due at 12:00
- **WHEN** the alarm fires at 12:00
- **THEN** exactly one push request is made and both reminders are marked sent

#### Scenario: Reminder at 03:00 with an idle object
- **GIVEN** the only activity was a schedule upload at 22:00 with a reminder at 03:00
- **WHEN** 03:00 arrives
- **THEN** the push is sent within seconds of 03:00

### Requirement: Push failures
When the push service answers 404 or 410, the Durable Object SHALL delete the endpoint and all reminders. When it answers 429 or 5xx or the request fails, it SHALL retry after 60 seconds, at most 3 times, then mark the reminders sent.

#### Scenario: Subscription expired
- **WHEN** the push service answers 410 Gone
- **THEN** the endpoint and reminders are deleted and no further pushes are attempted

## MODIFIED Requirements

### Requirement: Per-identity event store
Each identity SHALL have its own Durable Object holding a `sync_events` table (`event_id` primary key, `event_type`, `item_id`, `timestamp`, `payload`, `received_at`). Storing SHALL be idempotent by `event_id`: a duplicate SHALL NOT be inserted and SHALL return `{ "stored": false, "eventId": … }`, while a new event returns `stored: true`. The object SHALL reject non-POST requests to its event route with 405 and storage errors with 500.

#### Scenario: Retried upload
- **WHEN** the same event is posted twice
- **THEN** the first response has `stored: true`, the second `stored: false`, and one row exists

### Requirement: Inactive data deletion
Each Durable Object SHALL check weekly and delete all of its storage when neither an event nor a reminder schedule has been received in the last 30 days. Its single alarm SHALL fire at the earlier of the next weekly check and the next unsent reminder.

#### Scenario: Abandoned identity
- **WHEN** an identity has not uploaded events or a reminder schedule for over 30 days
- **THEN** its stored events, reminders and push endpoint are deleted at the next weekly check

#### Scenario: Reminder-only activity
- **GIVEN** an identity whose last event was 40 days ago but which uploaded a reminder schedule 2 days ago
- **WHEN** the weekly check runs
- **THEN** nothing is deleted

#### Scenario: Reminder earlier than the weekly check
- **GIVEN** the next weekly check is in 5 days and a reminder is due in 3 hours
- **WHEN** the schedule is stored
- **THEN** the alarm fires in 3 hours, sends the push, and is then set for the weekly check
