# Spec Delta

## Purpose

Reminds the user with a system notification when an item they opted in for becomes due, even while the app is closed. Delivery uses Web Push from the sync API, under its own consent. The reminder never records a dose itself.

## ADDED Requirements

### Requirement: Reminder opt-in
Reminders SHALL be off for every item unless the user turns on **Remind me when due** for that item. Only items with this setting on and at least one limit with Qty > 0 and a window longer than zero SHALL get reminders. The switch SHALL carry a "Beta" label.

#### Scenario: New item has no reminder
- **WHEN** the user creates an item
- **THEN** **Remind me when due** is off and no reminder is ever shown for it

#### Scenario: Item without limits
- **GIVEN** an item with **Remind me when due** on and no limits
- **THEN** no reminder is scheduled for it

### Requirement: Reminder consent
Reminders SHALL need their own consent, which is off by default and doesn't depend on **Enable Cloudflare/API posting**. The first time a reminder is turned on without consent, a dialog SHALL say that the push endpoint, item ids and due times are sent to the server, and that names and history are not. Declining SHALL turn the switch off.

#### Scenario: First reminder with posting off
- **GIVEN** API posting is off and reminder consent has not been given
- **WHEN** the user turns on **Remind me when due**
- **THEN** the consent dialog is shown, and accepting continues to the notification permission request

#### Scenario: Declining consent
- **WHEN** the user declines the consent dialog
- **THEN** the switch is off and nothing is sent to the server

#### Scenario: Consent already given
- **GIVEN** reminder consent was given earlier
- **WHEN** the user turns on a reminder for another item
- **THEN** no consent dialog is shown

### Requirement: Subscribing to reminders
After consent, turning on **Remind me when due** SHALL ask for notification permission if it hasn't been decided, then subscribe the browser to push. If permission is denied, push is unsupported or the server can't be reached, the switch SHALL turn off again and the editor SHALL show the reason.

#### Scenario: Permission granted
- **GIVEN** consent is given and notification permission has not been asked
- **WHEN** the user turns on **Remind me when due** and allows notifications
- **THEN** the switch stays on and the browser is subscribed to push

#### Scenario: Permission denied
- **WHEN** the user turns on **Remind me when due** and the browser denies notification permission
- **THEN** the switch is off and the editor says reminders need notification permission

#### Scenario: Push unsupported
- **GIVEN** a browser without push support, such as iOS Safari outside an installed home-screen app
- **WHEN** the user turns on **Remind me when due**
- **THEN** the switch is off and the editor says to install the app to the home screen to get reminders

### Requirement: Reminder time
An item's reminder time SHALL be its next spaced suggestion, the first time from the spaced projection of future occurrences. For limits with Qty 1 this equals the earliest allowed time. A reminder time that is not later than the current time SHALL NOT be scheduled.

#### Scenario: One every 4 hours
- **GIVEN** an item with reminders on and one limit of 1 per 4 hours, last taken at 08:00 local time
- **WHEN** the schedule is worked out at 10:00
- **THEN** the item's reminder time is 12:00

#### Scenario: Paracetamol with two limits
- **GIVEN** an item with limits of 1 per 4 hours and 4 per 24 hours, last taken at 08:00
- **WHEN** the schedule is worked out at 10:00
- **THEN** the item's reminder time is 14:00, although its card shows "Next due" 12:00

#### Scenario: Four a day only
- **GIVEN** an item with one limit of 4 per 24 hours, taken once at 08:00
- **WHEN** the schedule is worked out at 08:05
- **THEN** the item's reminder time is 14:00

#### Scenario: Already due
- **GIVEN** an item with reminders on that has never been tracked
- **WHEN** the schedule is worked out
- **THEN** no reminder is scheduled for that item

#### Scenario: Editing history moves the reminder
- **GIVEN** a 1 per 4 hours item with a reminder for 12:00 from a dose at 08:00
- **WHEN** the user edits that occurrence to 09:00 and saves at 10:00
- **THEN** the item's reminder time becomes 13:00

### Requirement: One reminder per due time
Each reminder time SHALL produce at most one notification. A reminder SHALL NOT repeat if no dose is tracked, and SHALL NOT be held back by time of day.

#### Scenario: Dose not taken
- **GIVEN** a reminder for 12:00 fired and nothing was tracked
- **WHEN** the rest of the day passes
- **THEN** no further reminder is shown for that item until a dose is tracked or its history is edited

#### Scenario: Overnight reminder
- **GIVEN** a 1 per 4 hours item taken at 23:00
- **WHEN** 03:00 arrives
- **THEN** the reminder is sent, and the device's own Do Not Disturb setting decides whether it makes a sound

### Requirement: Keeping the server schedule current
While consent is given, the client SHALL send the server the push endpoint and, for each scheduled item, only its id and reminder time. It SHALL send them whenever a save, track, delete or import changes the schedule, and when the app starts. A failed upload SHALL be retried in the background and on the next app start.

#### Scenario: Tracking reschedules
- **GIVEN** a reminder for 12:00 on a 1 per 4 hours item has fired
- **WHEN** the user selects **Track Now** at 12:10
- **THEN** the server receives a schedule with that item due at 16:10

#### Scenario: Offline track
- **GIVEN** the device is offline
- **WHEN** the user tracks a dose
- **THEN** the schedule upload is retried and reaches the server once the device is back online

#### Scenario: Posting stays off
- **GIVEN** reminder consent is given and API posting is off
- **WHEN** the user tracks a dose
- **THEN** the reminder schedule is uploaded and no sync event is queued or sent

### Requirement: Data shared for reminders
Item names, occurrences, limits and stock SHALL NOT be sent to the server for reminders. Push messages SHALL carry no content. The notification text SHALL be built on the device.

#### Scenario: Inspecting an upload
- **WHEN** the client uploads its reminder schedule
- **THEN** the request body holds only the push endpoint and a list of item ids with due times

### Requirement: Showing a reminder
When a push arrives, the app SHALL show a notification titled "{Name} is due" for each scheduled item whose reminder time has arrived (allowing 60 seconds of clock drift). If it arrives more than 5 minutes late, the title SHALL be "{Name} has been due since {time}". At most one notification per item SHALL be on screen. If no item is due, the app SHALL still show the next reminder time, or "A dose may be due" when no item is known.

#### Scenario: App closed at due time
- **GIVEN** "Paracetamol" is scheduled for 12:00 and the app is fully closed
- **WHEN** the push for 12:00 arrives
- **THEN** a notification titled "Paracetamol is due" is shown

#### Scenario: Late delivery
- **GIVEN** "Paracetamol" is scheduled for 12:00 and the phone has no signal until 12:40
- **WHEN** the push arrives at 12:40
- **THEN** the notification is titled "Paracetamol has been due since 12:00"

#### Scenario: Dose tracked offline before the push
- **GIVEN** the user tracked Paracetamol offline at 11:50 so its reminder time is now 15:50, but the server still has 12:00
- **WHEN** the 12:00 push arrives
- **THEN** the notification says the next Paracetamol dose is from 15:50

### Requirement: Hiding item names
Settings SHALL offer **Hide item names in notifications**, off by default. While it is on, reminder notifications SHALL use "A dose" in place of the item name.

#### Scenario: Names hidden
- **GIVEN** **Hide item names in notifications** is on
- **WHEN** the Paracetamol reminder fires
- **THEN** the notification is titled "A dose is due" and tapping it still highlights the Paracetamol card

### Requirement: Opening the app from a reminder
Selecting a reminder notification SHALL focus an open app window, or open the app if none is open, show Home, scroll to that item's card and highlight it. Selecting a reminder SHALL NOT record an occurrence.

#### Scenario: Tap reminder
- **WHEN** the user selects the "Paracetamol is due" notification
- **THEN** the app shows Home with the Paracetamol card scrolled into view and highlighted, and no occurrence has been added

#### Scenario: Item deleted since
- **GIVEN** the item was deleted after the notification was shown
- **WHEN** the user selects the notification
- **THEN** the app shows Home without error

### Requirement: Withdrawing consent pauses reminders
Withdrawing reminder consent in Settings SHALL make the client ask the server to delete its push endpoint and schedule, unsubscribe from push and clear its local schedule copy. Item reminder flags SHALL be kept and shown as paused. Giving consent again SHALL resume them.

#### Scenario: Withdraw and resume
- **GIVEN** two items have reminders on
- **WHEN** the user withdraws reminder consent
- **THEN** the server holds no reminders or push endpoint for the identity, both items show reminders as paused, and giving consent again schedules both without editing them

### Requirement: Last reminder turned off
When no item has **Remind me when due** on, the client SHALL ask the server to delete its push endpoint and schedule, unsubscribe and clear its local schedule copy, while keeping consent.

#### Scenario: Turning the last reminder off
- **GIVEN** only one item has reminders on
- **WHEN** the user turns it off and saves
- **THEN** the server holds no reminders or push endpoint for the identity

### Requirement: Reminders follow identity changes
When an import replaces the browser identity's keys, the client SHALL delete the reminder data stored under the old identity before switching, then upload the schedule under the new identity.

#### Scenario: Importing different identity keys
- **GIVEN** reminders are active under identity A
- **WHEN** the user imports a file with identity B's keys
- **THEN** identity A's server reminders are deleted and the schedule is uploaded under identity B

### Requirement: Reminders are per device
Reminders SHALL apply only to the device where they were set up. Settings SHALL say so.

#### Scenario: Same item on two devices
- **GIVEN** the same item has reminders on, on a phone and a laptop
- **WHEN** it becomes due
- **THEN** each device shows its own reminder, and tracking on one device doesn't change the other's reminders

### Requirement: Reminder status in Settings
Settings SHALL have a Reminders section, labelled "Beta", with the consent switch and the hide-names switch. It SHALL show whether notifications are allowed, blocked, not yet asked or unsupported, and whether the device is subscribed. It SHALL list what is sent to the server.

#### Scenario: Notifications blocked
- **GIVEN** the browser has blocked notifications for the app
- **WHEN** the user opens Settings
- **THEN** the Reminders section says notifications are blocked and must be allowed in the browser's site settings

### Requirement: Upcoming reminders in Settings
While reminder consent is on, the Reminders section in Settings SHALL list this device's planned reminders with item names, due times and server status (scheduled, sent, or not on the server), read from `GET /api/reminders` and named on the device. It SHALL show when the last schedule upload succeeded or failed, and say when the server can't be reached.

#### Scenario: Reminder waiting on the server
- **GIVEN** Oramorph was tracked at 11:08 with a 1 per 2 hours limit and the upload succeeded
- **WHEN** the user opens Settings at 12:00
- **THEN** the list shows "Oramorph" due 13:08 as scheduled, and the last upload as succeeded

#### Scenario: Upload never arrived
- **GIVEN** the last schedule upload failed
- **WHEN** the user opens Settings
- **THEN** the list marks the device's planned reminders that the server doesn't hold as "Not on server", and shows the last upload as failed with its time
