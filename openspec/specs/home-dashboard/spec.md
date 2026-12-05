# home-dashboard Specification

## Purpose
The everyday screens for logging doses: the Home page card list (`Client/Pages/Home.razor`, `Client/Components/TrackedItemComponent.razor`), the alternative table at `/Grid` (`Client/Pages/Grid.razor`), item ordering (`Shared/Comparers/TrackedItemComparer.cs`, over `Shared/IDoseView.cs`), item summaries (`Shared/ItemSummary.cs`, read through `Client/Services/ItemStore.cs`), relative time display (`Client/DateTimeHelper.cs`), navigation (`Client/Layout`) and the Getting Started guide.

## Requirements

### Requirement: Navigation
The app SHALL provide navigation to Home (`/`), Grid (`/Grid`), Settings (`/settings`) and Getting Started (`/getting-started`), in that order, as a sidebar on wide screens and a bottom navigation bar on narrow screens, branded "P4nda Tracker". The entry for the current page SHALL be highlighted. Unknown routes SHALL show "Sorry, there's nothing at this address." Unhandled UI exceptions SHALL be caught by an error boundary that shows the exception text.

#### Scenario: Unknown route
- **WHEN** the user opens a URL that matches no page
- **THEN** a "Not found" page with that message is shown inside the normal layout

#### Scenario: Opening the grid from the menu
- **WHEN** the user selects **Grid** in the sidebar or bottom navigation
- **THEN** the Grid page opens and the Grid entry is highlighted

### Requirement: Empty state
When no items are stored, the Home page SHALL show "No items currently tracked.", tell the user to select **+ Add New**, state that no account is required and data stays on the device, and link to the Getting Started guide.

#### Scenario: First run
- **WHEN** a new user opens the Home page
- **THEN** the empty state and the **+ Add New** button are shown and the search box is hidden

### Requirement: Item ordering
Items SHALL be ordered with favourites first; then items that have been tracked before those never tracked; then, between two tracked items whose latest actual timestamps are more than one day apart, the more recently tracked first; otherwise the item with the earlier next due time first (items without limits last).

#### Scenario: Favourite pinned to the top
- **WHEN** one item is a favourite and another is not
- **THEN** the favourite is listed first regardless of history

#### Scenario: Soonest due first among recent items
- **WHEN** two items were both last tracked within a day of each other
- **THEN** the one with the earlier next due time is listed first

### Requirement: Search
When at least one item exists, the Home page SHALL show a search box that filters items by case-insensitive substring match on Name, with a clear button while text is entered. When nothing matches, it SHALL show "No items match your search."

#### Scenario: Filter by name
- **WHEN** the user types "para"
- **THEN** only items whose names contain "para" in any case are shown

### Requirement: Item card
Each item card SHALL show the item name; a warning icon when `AtLimit` and an error icon when `OverLimit`, with a matching card status style; a favourite toggle; an edit button; "Last tracked" (or "Never"); "Next due" when the item has limits, followed in brackets by the spaced suggestion when it differs; the stock level when stock is tracked; and **Track Now** and **Stats** buttons.

#### Scenario: Over-limit item
- **WHEN** an item's status is `OverLimit`
- **THEN** its card shows the error icon titled "Over limit"

### Requirement: Card history lists
Each item card SHALL have a collapsible "Past Occurrences" list, grouped by local date with newest first, and, when the item has limits, a collapsible "Next Occurrences" list of projected times. Each list SHALL start with 5 entries, and **Show More** SHALL add 5.

#### Scenario: Show more history
- **WHEN** the user selects **Show More** under Past Occurrences
- **THEN** 5 more past occurrences are shown

### Requirement: Relative time display
Times on cards and in the grid SHALL be shown relative to now: "Now" when the time equals the reference time exactly, the short time when it is on the same local day, and the general date and time otherwise.

#### Scenario: Due later today
- **WHEN** an item is next due at 18:00 today
- **THEN** "Next due" shows only the time

### Requirement: Track Now
**Track Now** SHALL add an occurrence at the current UTC time using the item's default stock usage, persist the item, emit an `Updated` sync event and show a 5-second success toast "Tracked {name}" with an **Edit Time** action that opens the item's editor.

#### Scenario: Quick log
- **WHEN** the user selects **Track Now** on a card
- **THEN** "Last tracked" shows "Now" and a toast offers **Edit Time**

### Requirement: Favourite toggle
Toggling the star SHALL flip the item's Favourite flag, persist it and emit an `Updated` sync event.

#### Scenario: Mark as favourite
- **WHEN** the user selects the empty star on a card
- **THEN** the star fills and the item sorts first on the next load

### Requirement: Grid view
The page at `/Grid` SHALL list items in the same order as Home in a table with a sortable Name column, Last Tracked, Next Due and a **Track** button, plus **+ Add New**, **Export** and **Import Data** actions. **Track** SHALL record and sync an occurrence like **Track Now** but without a toast. The grid SHALL be reachable from the main navigation and from the Import page.

#### Scenario: Track from the grid
- **WHEN** the user selects **Track** on a row
- **THEN** an occurrence is added, saved and synced

### Requirement: Getting Started guide
The page at `/getting-started` SHALL explain how to set up an item (using paracetamol as the example), what is good to track and usage tips, and SHALL state that the app is a personal record-keeping tool and that users must follow advice from their doctor, pharmacist and product packaging.

#### Scenario: Medical disclaimer
- **WHEN** the user opens Getting Started
- **THEN** the disclaimer is shown at the top of the page
