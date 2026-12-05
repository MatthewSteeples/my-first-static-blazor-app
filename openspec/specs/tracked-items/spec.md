# tracked-items Specification

## Purpose
Creating, editing, deleting and storing tracked items (medications or anything else whose doses are logged) on the user's device. Implemented mainly in `Client/Pages/Edit.razor`, `Client/Components/TargetEditor.razor`, `Shared/TrackedItem.cs`, `Shared/OccurrenceTimestampHelper.cs`, `Shared/TimeSpanJsonConverter.cs`, `Shared/SerializationContext.cs`, `Shared/ItemSummary.cs`, `Client/Services/ItemStore.cs` and `Client/wwwroot/js/item-store.js` (IndexedDB storage and migration).

## Requirements

### Requirement: Local-only storage
The system SHALL store each tracked item in the browser's localStorage under the key `TrackedItem{Id}`, where `Id` is the item's GUID, serialised as JSON with the source-generated `SerializationContext`. The app SHALL work without a user account or server. All timestamps SHALL be stored in UTC and shown in the device's local time.

#### Scenario: Item persisted after save
- **WHEN** the user saves an item
- **THEN** localStorage contains the item's JSON under the key `TrackedItem` followed by the item's GUID

#### Scenario: Items loaded by key prefix
- **WHEN** a page needs all tracked items
- **THEN** it loads every localStorage entry whose key starts with `TrackedItem`

### Requirement: Tracked item data
A tracked item SHALL have an Id (GUID), a Name, a Favourite flag, an optional Default Stock Usage (decimal), a list of past occurrences, a list of limits and a list of stock acquisitions. Each occurrence SHALL record an actual timestamp, a safety timestamp and an optional stock used. The model also carries `Category` and `Schedule` fields that no screen currently reads or writes.

#### Scenario: New item defaults
- **WHEN** a new item is created
- **THEN** it has empty occurrence, limit and stock acquisition lists and is not a favourite

### Requirement: Time span compatibility
Export files SHALL write limit windows in the invariant constant format (`c`, for example `1.00:00:00`); localStorage currently receives the legacy format (for example `1.00:00:00:`) from Blazored.LocalStorage. When reading, the system SHALL also accept the legacy Blazored.LocalStorage 4.x format (`d.hh:mm:ss:FFF`, for example `1.00:00:00:`), general TimeSpan strings and numeric ticks, and SHALL treat an empty string as zero. An unparseable value MUST fail deserialisation.

#### Scenario: Legacy frequency still loads
- **WHEN** a stored limit has `Frequency` set to `"0.04:00:00:"`
- **THEN** it loads as 4 hours

### Requirement: Create an item
Selecting **+ Add New** SHALL open the editor at `/edit/{new GUID}`. When the editor's Id has no stored item, it SHALL start a new item with that Id and SHALL NOT show the **View Stats** button.

#### Scenario: Add New
- **WHEN** the user selects **+ Add New** on the Home page
- **THEN** the editor opens for a brand-new item with a freshly generated GUID

### Requirement: Edit an item
The editor at `/edit/{id}` SHALL let the user change the Name and Default Stock Usage; edit past occurrences (date, time, stock used) and delete them; add and remove limits (Qty and Hours); and add, edit (date acquired, quantity, note) and remove stock acquisitions. Past occurrences SHALL be listed newest first, 5 at a time, with **Show More** adding 5 more. A new stock acquisition SHALL default to the current date.

#### Scenario: Adding a limit
- **WHEN** the user selects **+ Add Limit**
- **THEN** a new limit row with Qty and Hours inputs appears

#### Scenario: Limit help
- **WHEN** the user hovers the info icon next to **Limits**
- **THEN** a tooltip explains the paracetamol example of 1 every 4 hours and 4 every 24 hours

### Requirement: Minute-precision occurrence times
Occurrence times SHALL be edited in local time at minute precision. Changing the date SHALL keep the local time of day; changing the time SHALL keep the local date. The time input SHALL accept `HH:mm`, `HH:mm:ss` and `HH:mm:ss.fff`, ignoring seconds. An empty or invalid time SHALL leave the timestamp unchanged apart from truncation to the minute. Truncation MUST keep the timestamp's `DateTimeKind`.

#### Scenario: Changing the date keeps the time
- **GIVEN** an occurrence at 14:37 local time on 3 May
- **WHEN** the user changes its date to 4 May
- **THEN** the occurrence is at 14:37 local time on 4 May

#### Scenario: Invalid time text
- **WHEN** the user enters a time that cannot be parsed
- **THEN** the occurrence keeps its existing time, truncated to the minute

### Requirement: Save recalculates safety times
On **Save**, the system SHALL rebuild the item's occurrence list by re-adding every occurrence (truncated to the minute, keeping its stock used) so that safety timestamps reflect the current limits. It SHALL then persist the item, emit a sync event (`Created` for a new item, `Updated` otherwise) and return to the Home page.

#### Scenario: Limits changed after doses were recorded
- **WHEN** the user tightens a limit and saves
- **THEN** every past occurrence's safety timestamp is recalculated under the new limit

### Requirement: Cancel discards changes
**Cancel** SHALL return to the Home page without persisting any edits made in the editor.

#### Scenario: Cancel after editing
- **WHEN** the user changes the Name and selects **Cancel**
- **THEN** the stored item keeps its previous Name

### Requirement: Delete an item
**Delete** SHALL first ask the user to confirm in a dialog that names the item and says its history will be removed. Only on confirmation SHALL the system remove the item from localStorage, emit a `Deleted` sync event with no payload and return to the Home page.

#### Scenario: Delete
- **WHEN** the user selects **Delete** in the editor and confirms
- **THEN** the item no longer appears on the Home page

#### Scenario: Delete cancelled
- **WHEN** the user selects **Delete** and then cancels the dialog
- **THEN** the item is not deleted, no sync event is emitted and the editor stays open with any unsaved edits intact
