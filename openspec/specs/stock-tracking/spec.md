# stock-tracking Specification

## Purpose
Keeping a running count of how much of an item the user has left, based on stock acquisitions (packs bought or received) and the stock used by each dose. Implemented in `Shared/TrackedItem.cs`, `Shared/StockAcquisition.cs`, `Shared/TrackedItemStatistics.cs` and the item card.

## Requirements

### Requirement: Stock level calculation
The current stock level SHALL equal the sum of all stock acquisition quantities minus the sum of `StockUsed` over all occurrences, treating a missing `StockUsed` as zero.

#### Scenario: Pack bought and doses taken
- **GIVEN** an acquisition of 32 and three occurrences using 2 each
- **THEN** the current stock is 26

### Requirement: Default stock usage
When an occurrence is recorded with **Track Now** or **Track**, its `StockUsed` SHALL be the item's Default Stock Usage (which may be empty). The user MAY change the stock used per occurrence in the editor.

#### Scenario: Two tablets per dose
- **GIVEN** Default Stock Usage is 2
- **WHEN** the user selects **Track Now**
- **THEN** the new occurrence records 2 stock used

### Requirement: Stock shown on the item card
The item card SHALL show the stock level only when Default Stock Usage is greater than zero, at least one stock acquisition exists and the stock level is -100 or more.

#### Scenario: No acquisitions recorded
- **WHEN** an item has a default stock usage but no stock acquisitions
- **THEN** no stock value is shown on its card

### Requirement: Low stock warning
When Default Stock Usage is greater than zero and at least one stock acquisition exists, the card SHALL show a "Stock running low" icon when the stock level is at or below 7 times the Default Stock Usage.

#### Scenario: Running low
- **GIVEN** Default Stock Usage is 2 and current stock is 14
- **THEN** the low stock icon is shown

### Requirement: Stock tracking detection
An item SHALL be considered to have stock tracking when its Default Stock Usage is greater than zero, or it has any stock acquisition, or any occurrence has a recorded `StockUsed`. Statistics screens use this to decide whether to show stock figures.

#### Scenario: Only recorded stock values
- **WHEN** an item has no default usage or acquisitions but one occurrence records stock used
- **THEN** the item is considered to have stock tracking
