# usage-statistics Specification

## Purpose
A per-item statistics page showing the last 30 days of usage as summary cards, a bar chart and a grouped breakdown table. Implemented in `Client/Pages/ViewStats.razor`, `Client/Components/UsageHistoryChart.razor` and `Shared/TrackedItemStatistics.cs`.

## Requirements

### Requirement: Stats page routes
The stats page SHALL be available at `/stats/{id}` and `/viewstats/{id}`, opened from a card's **Stats** button or the editor's **View Stats** button. It SHALL show "Loading stats..." while loading and "That tracked item could not be found." with a **Back Home** button when no item has that Id. It SHALL offer **Back** and **Edit Item** buttons and use "{name} Stats" as the page title.

#### Scenario: Missing item
- **WHEN** the user opens `/stats/` with an Id that is not stored
- **THEN** the not-found message and **Back Home** button are shown

### Requirement: 30-day daily usage
The system SHALL build one data point per day for the 30 days ending today in the device's time zone, filling days with no activity with zero. Each occurrence SHALL be counted on the local date of its actual timestamp, adding 1 to the day's incident count and its `StockUsed` (missing as zero) to the day's stock used. Occurrences outside the window SHALL be ignored. Timestamps with unspecified kind SHALL be treated as UTC.

#### Scenario: Zero-filled days
- **WHEN** an item was tracked on only 2 of the last 30 days
- **THEN** there are 30 points, 28 of them zero

#### Scenario: Time zone boundary
- **WHEN** an occurrence at 23:30 UTC falls on the next calendar day in the device's time zone
- **THEN** it is counted on that next day

### Requirement: Summary cards
The page SHALL show total tracked incidents for the 30 days; the most active day (highest count, latest date on ties) or "No activity" when there is none; total stock used, only when the item has stock tracking; and current stock, only when the item has stock acquisitions.

#### Scenario: No history
- **WHEN** the item has no occurrences in the last 30 days
- **THEN** the most active day card shows "No activity" and "No tracked incidents yet"

### Requirement: Usage chart
The page SHALL show a 30-day bar chart of incidents tracked, switchable to stock used only when the item has stock tracking. The chart SHALL show the 30-day total, a scale of the maximum, half the maximum and zero, five date labels across the axis, a per-day tooltip, and "No {metric} recorded in the last 30 days." when every value is zero. Stock values SHALL show up to 2 decimal places and incident counts as whole numbers.

#### Scenario: Stock metric unavailable
- **WHEN** the item has no stock tracking
- **THEN** only the "Incidents tracked" metric button is shown and a hint explains how to enable stock usage

### Requirement: Usage breakdown table
The page SHALL show a table of the same 30 days grouped per day (default), per week or per month, newest period first, with incident counts and, when stock is tracked, stock used. Weeks SHALL start on the current culture's first day of the week. Each row's period SHALL cover only dates inside the 30-day window, so the first and last week or month may be partial.

#### Scenario: Weekly grouping
- **WHEN** the user selects **Per week**
- **THEN** each row shows a "start - end" date range for one week, starting on the culture's first day of the week
