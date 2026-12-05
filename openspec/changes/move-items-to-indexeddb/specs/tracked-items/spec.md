# Spec Delta

## MODIFIED Requirements

### Requirement: Local-only storage
The system SHALL store tracked items in the browser's IndexedDB database `P4ndaData`: one record per item in store `items` (keyed by the item's GUID) and one record per occurrence in store `occurrences` (indexed by item GUID and actual timestamp; several occurrences MAY share the same actual timestamp). The app SHALL work without a user account or server. All timestamps SHALL be stored in UTC and shown in the device's local time.

#### Scenario: Item persisted after save
- **WHEN** the user saves an item
- **THEN** store `items` contains a record for the item's GUID and store `occurrences` contains one record per past occurrence

#### Scenario: Items loaded by key prefix
- **WHEN** a page needs all tracked items
- **THEN** it loads every record in store `items`

#### Scenario: Start-up reads item records only
- **WHEN** the Home page loads
- **THEN** it reads every record in store `items` and does not read store `occurrences`

#### Scenario: Data survives a reload
- **WHEN** the user tracks a dose and reloads the app
- **THEN** the dose is shown under Past Occurrences and counts towards the item's limits

### Requirement: Time span compatibility
Export files and IndexedDB records SHALL write limit windows in the invariant constant format (`c`, for example `1.00:00:00`). When reading, the system SHALL also accept the legacy Blazored.LocalStorage 4.x format (`d.hh:mm:ss:FFF`, for example `1.00:00:00:`), general TimeSpan strings and numeric ticks, and SHALL treat an empty string as zero. An unparseable value MUST fail deserialisation.

#### Scenario: Legacy frequency still loads
- **WHEN** a stored limit has `Frequency` set to `"0.04:00:00:"`
- **THEN** it loads as 4 hours

### Requirement: Save recalculates safety times
On **Save**, the system SHALL rebuild the item's occurrence list by re-adding every occurrence (truncated to the minute, keeping its stock used) so that safety timestamps reflect the current limits. It SHALL then replace the item's record and all of its occurrence records in a single transaction, emit a sync event (`Created` for a new item, `Updated` otherwise) and return to the Home page.

#### Scenario: Limits changed after doses were recorded
- **WHEN** the user tightens a limit and saves
- **THEN** every past occurrence's safety timestamp is recalculated under the new limit

#### Scenario: Deleted occurrence removed from storage
- **WHEN** the user deletes a past occurrence in the editor and saves
- **THEN** store `occurrences` no longer contains it and it no longer counts towards the item's limits

### Requirement: Delete an item
**Delete** SHALL first ask the user to confirm in a dialog that names the item and says its history will be removed. Only on confirmation SHALL the system remove the item's record and all of its occurrence records in a single transaction, emit a `Deleted` sync event with no payload and return to the Home page.

#### Scenario: Delete
- **WHEN** the user selects **Delete** in the editor and confirms
- **THEN** the item no longer appears on the Home page and none of its occurrences remain in storage

#### Scenario: Delete cancelled
- **WHEN** the user selects **Delete** and then cancels the dialog
- **THEN** the item is not deleted, no sync event is emitted and the editor stays open with any unsaved edits intact

## ADDED Requirements

### Requirement: Migration from localStorage
On the first start after this change, the system SHALL copy every localStorage entry whose key starts with `TrackedItem` into IndexedDB, reading it with the legacy-tolerant rules above, in a single transaction, and then record that migration is complete. Entries that cannot be read SHALL be skipped and left in place. The localStorage entries SHALL NOT be written to, and SHALL be kept as a fallback until the removal below.

#### Scenario: Existing user updates
- **GIVEN** localStorage holds two items, one with 3,000 occurrences
- **WHEN** the updated app starts
- **THEN** both items appear on Home with the same Last tracked, Next due and status as before the update, and all 3,000 occurrences are in store `occurrences`

#### Scenario: Migration runs once
- **GIVEN** migration has completed
- **WHEN** the app starts again
- **THEN** localStorage items are not copied again, so items deleted since migration do not reappear

#### Scenario: Interrupted migration
- **WHEN** the app is closed while migration is writing
- **THEN** no partial data is kept and migration runs again on the next start

#### Scenario: New user
- **GIVEN** localStorage holds no `TrackedItem` entries
- **WHEN** the app starts
- **THEN** migration is recorded as complete and the empty state is shown

### Requirement: Remove the localStorage copies after three months
On a start at least three calendar months after the recorded migration time, the system SHALL delete every localStorage entry whose key starts with `TrackedItem` (including entries skipped as unreadable) and then record that the removal is done, so it does not run again. Other localStorage entries (settings, identity, theme) SHALL NOT be touched. The removal SHALL NOT delay showing items, and if it fails it SHALL be retried on the next start. IndexedDB data SHALL NOT be changed by it.

#### Scenario: Before three months
- **GIVEN** migration was recorded at 2026-12-05 12:00 UTC
- **WHEN** the app starts at 2027-03-05 11:59 UTC
- **THEN** the `TrackedItem` localStorage entries are still present

#### Scenario: Three months have passed
- **GIVEN** migration was recorded at 2026-12-05 12:00 UTC and localStorage holds two `TrackedItem` entries and the app settings
- **WHEN** the app starts at 2027-03-05 12:00 UTC or later
- **THEN** both `TrackedItem` entries are deleted, the app settings remain, the Home cards are unchanged, and the removal is recorded

#### Scenario: Month end
- **GIVEN** migration was recorded at 2026-11-30 09:00 UTC
- **THEN** the removal is due from 2027-02-28 09:00 UTC

#### Scenario: Already removed
- **GIVEN** the removal has been recorded
- **WHEN** the app starts and an older build has since written a `TrackedItem` entry
- **THEN** that entry is left alone
