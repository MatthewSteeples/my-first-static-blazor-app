# Tasks

## 1. Confirmation dialog

- [x] 1.1 Add `Client/Components/ConfirmDeleteDialog.razor` using the Fluent UI v5 dialog pattern (`IDialogInstance` cascading parameter) with an `ItemName` parameter, a message that the item and its history will be removed, and Delete / Cancel buttons; verify `dotnet build` succeeds
- [x] 1.2 Change `Delete` in `Client/Pages/Edit.razor` to `async Task`, show the dialog through `IDialogService.ShowDialogAsync`, and only remove the item, emit the `Deleted` event and navigate home when the result is confirmed; verify `dotnet build` succeeds
- [x] 1.3 Run the client: open an item, select Delete then Cancel and verify the item remains and unsaved edits are intact; select Delete then confirm and verify the item is gone from Home

## Workflow follow-up

- Archive the change after review so `tracked-items` reflects the confirmation.
