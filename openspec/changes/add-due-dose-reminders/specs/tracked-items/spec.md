# Spec Delta

## MODIFIED Requirements

### Requirement: Tracked item data
A tracked item SHALL have an Id (GUID), a Name, a Favourite flag, a Remind When Due flag, an optional Default Stock Usage (decimal), a list of past occurrences, a list of limits and a list of stock acquisitions. Each occurrence SHALL record an actual timestamp, a safety timestamp and an optional stock used. The model also carries `Category` and `Schedule` fields that no screen currently reads or writes.

#### Scenario: New item defaults
- **WHEN** a new item is created
- **THEN** it has empty occurrence, limit and stock acquisition lists, is not a favourite and has Remind When Due off

#### Scenario: Older data without the reminder flag
- **GIVEN** an item in localStorage or an export file that was written before Remind When Due existed
- **WHEN** it is loaded or imported
- **THEN** it loads without error with Remind When Due off

#### Scenario: Reminder flag round-trips through export
- **GIVEN** an item with Remind When Due on
- **WHEN** the user exports and then imports the data
- **THEN** the imported item has Remind When Due on

### Requirement: Edit an item
The editor at `/edit/{id}` SHALL let the user change the Name and Default Stock Usage; turn **Remind me when due** on or off; edit past occurrences (date, time, stock used) and delete them; add and remove limits (Qty and Hours); and add, edit (date acquired, quantity, note) and remove stock acquisitions. Past occurrences SHALL be listed newest first, 5 at a time, with **Show More** adding 5 more. A new stock acquisition SHALL default to the current date.

#### Scenario: Adding a limit
- **WHEN** the user selects **+ Add Limit**
- **THEN** a new limit row with Qty and Hours inputs appears

#### Scenario: Limit help
- **WHEN** the user hovers the info icon next to **Limits**
- **THEN** a tooltip explains the paracetamol example of 1 every 4 hours and 4 every 24 hours

#### Scenario: Turning on reminders
- **GIVEN** notification permission is already granted
- **WHEN** the user turns on **Remind me when due** and selects **Save**
- **THEN** the saved item has Remind When Due on
