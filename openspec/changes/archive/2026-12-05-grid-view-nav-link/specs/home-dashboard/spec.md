# Spec Delta

## MODIFIED Requirements

### Requirement: Navigation
The app SHALL provide navigation to Home (`/`), Grid (`/Grid`), Settings (`/settings`) and Getting Started (`/getting-started`), in that order, as a sidebar on wide screens and a bottom navigation bar on narrow screens, branded "P4nda Tracker". The entry for the current page SHALL be highlighted. Unknown routes SHALL show "Sorry, there's nothing at this address." Unhandled UI exceptions SHALL be caught by an error boundary that shows the exception text.

#### Scenario: Unknown route
- **WHEN** the user opens a URL that matches no page
- **THEN** a "Not found" page with that message is shown inside the normal layout

#### Scenario: Opening the grid from the menu
- **WHEN** the user selects **Grid** in the sidebar or bottom navigation
- **THEN** the Grid page opens and the Grid entry is highlighted

### Requirement: Grid view
The page at `/Grid` SHALL list items in the same order as Home in a table with a sortable Name column, Last Tracked, Next Due and a **Track** button, plus **+ Add New**, **Export** and **Import Data** actions. **Track** SHALL record and sync an occurrence like **Track Now** but without a toast. The grid SHALL be reachable from the main navigation and from the Import page.

#### Scenario: Track from the grid
- **WHEN** the user selects **Track** on a row
- **THEN** an occurrence is added, saved and synced
