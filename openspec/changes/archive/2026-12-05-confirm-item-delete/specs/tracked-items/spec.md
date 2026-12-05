# Spec Delta

## MODIFIED Requirements

### Requirement: Delete an item
**Delete** SHALL first ask the user to confirm in a dialog that names the item and says its history will be removed. Only on confirmation SHALL the system remove the item from localStorage, emit a `Deleted` sync event with no payload and return to the Home page.

#### Scenario: Delete
- **WHEN** the user selects **Delete** in the editor and confirms
- **THEN** the item no longer appears on the Home page

#### Scenario: Delete cancelled
- **WHEN** the user selects **Delete** and then cancels the dialog
- **THEN** the item is not deleted, no sync event is emitted and the editor stays open with any unsaved edits intact
