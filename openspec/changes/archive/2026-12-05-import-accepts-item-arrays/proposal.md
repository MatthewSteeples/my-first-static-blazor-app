# Proposal

## Why

The Import page tells users that a file "can contain an array of TrackedItem objects or the newer format with identity", but only the newer `{ Identity, TrackedItems }` format parses. A plain array, which is what older backups contain, fails with "Failed to parse file". Users with old backups cannot restore them.

## What Changes

- Import accepts a file whose top-level JSON is an array of tracked items, as well as the current export format.
- A plain-array import has no identity, so the browser identity is left unchanged and no identity confirmation is shown.
- A file whose top-level JSON is neither an array nor an object is rejected with a clear error.
- Export is unchanged: it still writes the `{ Identity, TrackedItems }` format.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `data-export-import`: "Import file parsing" now accepts a plain array of tracked items as well as the export format.

## Impact

- `Client/Pages/Import.razor`: file analysis step.
- `Shared/`: new parsing helper so the format detection can be unit tested.
- `Shared.Tests/`: tests for both formats and invalid input.
- No change to stored data, export files or the sync API.
