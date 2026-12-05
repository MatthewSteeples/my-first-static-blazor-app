# Spec Delta

## MODIFIED Requirements

### Requirement: Import file parsing
The page at `/import` SHALL accept a `.json` file and parse it as either the export format (`Identity` plus `TrackedItems`) or a plain array of tracked items, chosen by the file's top-level JSON value. It SHALL show "Please select a file to import." when no file is chosen and a "Failed to parse file: …" error when the JSON is invalid. Null entries in `TrackedItems` SHALL be skipped.

#### Scenario: No file chosen
- **WHEN** the user selects **Import Data** without choosing a file
- **THEN** the error "Please select a file to import." is shown

## ADDED Requirements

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
