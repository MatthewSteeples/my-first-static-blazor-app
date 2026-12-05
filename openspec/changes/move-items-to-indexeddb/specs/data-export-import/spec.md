# Spec Delta

## MODIFIED Requirements

### Requirement: Export
The **Export** button (on Settings and the Grid page) SHALL download a file named `tracker.json` containing a JSON object with `Identity` (the full browser identity, including its private key) and `TrackedItems` (every stored item, with full history, limits and stock acquisitions). Export SHALL create a browser identity first if none exists. After the download starts, the system SHALL record the export time on this device.

#### Scenario: Backup before moving devices
- **WHEN** the user selects **Export**
- **THEN** the browser downloads `tracker.json` with all tracked items and the identity

#### Scenario: Export round trip
- **WHEN** an exported file is parsed back
- **THEN** the tracked items and identity are equal to those exported

#### Scenario: Full history exported
- **GIVEN** an item with 5,000 past occurrences
- **WHEN** the user exports
- **THEN** the file contains all 5,000 occurrences for that item, oldest first

#### Scenario: Export time recorded
- **WHEN** the user exports
- **THEN** the Settings Storage section shows that export as the last export

### Requirement: Merging imported items
On import the system SHALL store every item with a non-empty Id, replacing the record and all occurrences of any item with the same Id and leaving other existing items in place, with all imported items written in a single transaction, and SHALL emit a `Created` sync event per imported item. It SHALL then show "Successfully imported N tracked item(s)." with an identity message and, after 3 seconds, reload the app at the Home page.

#### Scenario: Merge with existing data
- **GIVEN** the device has items A and B and the file contains items B and C
- **WHEN** the import completes
- **THEN** the device has A, the imported version of B, and C

#### Scenario: Item without an Id
- **WHEN** an item in the file has an empty GUID
- **THEN** it is not imported and not counted

#### Scenario: Replaced item keeps no old occurrences
- **GIVEN** the device has item B with occurrences at 08:00 and 12:00 and the file's item B has only the 08:00 occurrence
- **WHEN** the import completes
- **THEN** item B has only the 08:00 occurrence

#### Scenario: Failed import changes nothing
- **WHEN** storing the imported items fails part-way
- **THEN** no imported item is stored and the existing items are unchanged
