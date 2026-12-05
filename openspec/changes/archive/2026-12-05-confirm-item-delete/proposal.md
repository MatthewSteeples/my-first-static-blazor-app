# Proposal

## Why

**Delete** in the item editor removes the item and its whole dose history immediately, with no prompt. The button sits next to **Save** and **Cancel**, so a mis-tap loses data. Because data only lives on the device, the only recovery is an old export file.

## What Changes

- Selecting **Delete** opens a confirmation dialog naming the item and saying its history will be removed.
- Confirming deletes the item as today: it is removed from storage, a `Deleted` sync event is emitted and the user returns to Home.
- Cancelling closes the dialog and leaves the user in the editor with nothing deleted and any unsaved edits still in place.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `tracked-items`: "Delete an item" now requires confirmation before deleting.

## Impact

- `Client/Pages/Edit.razor`: delete handler.
- New small dialog component in `Client/Components/`, shown with the Fluent UI dialog service (`<FluentProviders />` is already in the layout).
