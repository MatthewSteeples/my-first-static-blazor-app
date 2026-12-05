# data-export-import Specification

## Purpose
Because all data lives on one device, users back up and move their data with a JSON export file and restore it with an import. Implemented in `Client/Components/Export.razor`, `Client/Pages/Import.razor`, `Client/Pages/Settings.razor` and `Shared/ExportData.cs`.

## Requirements

### Requirement: Export
The **Export** button (on Settings and the Grid page) SHALL download a file named `tracker.json` containing a JSON object with `Identity` (the full browser identity, including its private key) and `TrackedItems` (every stored item, with full history, limits and stock acquisitions). Export SHALL create a browser identity first if none exists.

#### Scenario: Backup before moving devices
- **WHEN** the user selects **Export**
- **THEN** the browser downloads `tracker.json` with all tracked items and the identity

#### Scenario: Export round trip
- **WHEN** an exported file is parsed back
- **THEN** the tracked items and identity are equal to those exported

### Requirement: Import file parsing
The page at `/import` SHALL accept a `.json` file and parse it as either the export format (`Identity` plus `TrackedItems`) or a plain array of tracked items, chosen by the file's top-level JSON value. It SHALL show "Please select a file to import." when no file is chosen and a "Failed to parse file: …" error when the JSON is invalid. Null entries in `TrackedItems` SHALL be skipped.

#### Scenario: No file chosen
- **WHEN** the user selects **Import Data** without choosing a file
- **THEN** the error "Please select a file to import." is shown

### Requirement: Plain array import
The import SHALL also accept a file whose top-level JSON value is an array of tracked items. Such a file has no identity: the browser identity SHALL be left unchanged, no identity confirmation SHALL be shown, and items SHALL be imported as for the export format, skipping null entries.

#### Scenario: Restoring an old backup
- **WHEN** the user imports a file containing `[ { "Id": "…", "Name": "Paracetamol", … } ]`
- **THEN** the item is imported and "Successfully imported 1 tracked item(s)." is shown

#### Scenario: Identity untouched
- **WHEN** a plain array file is imported
- **THEN** the browser identity's Id and keys are unchanged

### Requirement: Unsupported top-level value
A file whose top-level JSON value is neither an object nor an array SHALL be rejected with an error saying the file is not a tracker export, and nothing SHALL be imported.

#### Scenario: JSON string file
- **WHEN** the user imports a file containing `"hello"`
- **THEN** an error is shown and no items or identity are changed

### Requirement: Identity confirmation on import
When the file contains an identity and the browser already has one with a different public or private key, the system SHALL ask the user to confirm before importing, explaining that the keys will be replaced while the browser ID is kept. **Continue Import** SHALL proceed; **Cancel** SHALL import nothing and show "Import cancelled."

#### Scenario: Different keypair
- **WHEN** the imported identity's keys differ from the current identity's keys
- **THEN** an "Identity Confirmation Required" warning is shown and nothing is imported until the user continues

### Requirement: Importing identity keys
On import the system SHALL replace the current identity's public and private keys with the imported ones, keeping the current identity Id, or adopt the imported keys when no identity exists.

#### Scenario: Keys adopted
- **WHEN** the user continues an import whose identity keys differ
- **THEN** the browser identity has the imported keys and its original Id

### Requirement: Merging imported items
On import the system SHALL write every item with a non-empty Id to localStorage, overwriting any item with the same Id and leaving other existing items in place, and SHALL emit a `Created` sync event per imported item. It SHALL then show "Successfully imported N tracked item(s)." with an identity message and, after 3 seconds, reload the app at the Home page.

#### Scenario: Merge with existing data
- **GIVEN** the device has items A and B and the file contains items B and C
- **WHEN** the import completes
- **THEN** the device has A, the imported version of B, and C

#### Scenario: Item without an Id
- **WHEN** an item in the file has an empty GUID
- **THEN** it is not imported and not counted
