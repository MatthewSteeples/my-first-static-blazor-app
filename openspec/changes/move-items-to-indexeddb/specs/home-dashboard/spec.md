# Spec Delta

## MODIFIED Requirements

### Requirement: Card history lists
Each item card SHALL have a collapsible "Past Occurrences" list of the most recent occurrences by actual time, grouped by local date with newest first, and, when the item has limits, a collapsible "Next Occurrences" list of projected times. Each list SHALL start with 5 entries, and **Show More** SHALL add 5, reading older occurrences from storage only when they are needed.

#### Scenario: Show more history
- **WHEN** the user selects **Show More** under Past Occurrences
- **THEN** 5 more past occurrences are shown

#### Scenario: Back-dated dose listed in time order
- **GIVEN** doses recorded at 12:00 and then a back-dated dose at 09:00 the same day
- **WHEN** the user opens Past Occurrences
- **THEN** the list shows 12:00 before 09:00

### Requirement: Track Now
**Track Now** SHALL add an occurrence at the current UTC time using the item's default stock usage, store that occurrence and the updated item record in a single transaction, emit an `Updated` sync event and show a 5-second success toast "Tracked {name}" with an **Edit Time** action that opens the item's editor.

#### Scenario: Quick log
- **WHEN** the user selects **Track Now** on a card
- **THEN** "Last tracked" shows "Now" and a toast offers **Edit Time**

#### Scenario: Long history does not slow tracking
- **GIVEN** an item with 5,000 past occurrences
- **WHEN** the user selects **Track Now**
- **THEN** only the new occurrence and the item record are written
