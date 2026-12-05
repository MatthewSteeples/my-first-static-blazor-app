# Spec Delta

## MODIFIED Requirements

### Requirement: Earliest permitted time per limit
For a single limit at time `now`, the system SHALL consider occurrences whose safety timestamp is at or after `now - Frequency`, ordered by safety timestamp, earliest first. If there are fewer than `Qty`, the earliest permitted time SHALL be `now`. If there are exactly `Qty`, it SHALL be the earliest of them plus `Frequency`. If there are more than `Qty`, it SHALL be the occurrence at zero-based position `count - Qty` in that order plus `Frequency`.

#### Scenario: Once per day
- **GIVEN** a limit of 1 per day and a dose at 2024-02-28 12:00
- **WHEN** the earliest permitted time is computed at 12:00 the same day
- **THEN** it is 2024-02-29 12:00

#### Scenario: Back-dated dose does not bring the next dose forward
- **GIVEN** a limit of 1 per 4 hours and a dose recorded at 2024-02-28 12:00
- **WHEN** a dose is then added with actual time 11:00 the same day
- **THEN** the 11:00 dose has safety timestamp 11:00 and the 12:00 dose has safety timestamp 15:00
- **AND** at 13:00 the item is `OverLimit` and next due at 19:00, not 15:00

#### Scenario: Recording order is irrelevant
- **GIVEN** a limit of 2 per 24 hours and doses with safety timestamps 08:00, 10:00 and 14:00
- **WHEN** the earliest permitted time is computed at 15:00, once with the doses recorded in time order and once recorded as 14:00, 08:00, 10:00
- **THEN** both results are 10:00 the next day

### Requirement: Spaced suggestion
For a single limit, the spaced suggestion SHALL be `now` when there are no occurrences after `now - Frequency`. When there are fewer than `Qty` such occurrences, it SHALL be the earliest of them plus `(Frequency / Qty) × count`, or `now` if that is not later than `now`. When there are `Qty` or more, it SHALL equal the earliest permitted time, with occurrences ordered by safety timestamp as for the earliest permitted time.

#### Scenario: Spreading 4 doses across a day
- **GIVEN** a limit of 4 per 1 day and one dose at 12:00
- **WHEN** the spaced suggestion is computed at 12:00
- **THEN** it is 18:00
- **AND WHEN** a second dose is added at 12:00
- **THEN** the spaced suggestion is 00:00 the next day

## ADDED Requirements

### Requirement: Results independent of history length
Status, next due time, spaced suggestion and future projections SHALL depend only on occurrences whose safety timestamp falls within the longest eligible limit window before the time being evaluated. Computing them from an item's recent occurrences SHALL give the same results as computing them from its full history.

#### Scenario: Long history
- **GIVEN** an item with limits 1 per 4 hours and 4 per 24 hours and 5,000 past doses over three years
- **WHEN** status, next due and the next 10 projected occurrences are computed at a given time from the recent occurrences only and from the full history
- **THEN** the results are identical

#### Scenario: Limits widened
- **GIVEN** an item whose only limit changes from 1 per 4 hours to 1 per 7 days
- **WHEN** the item is saved and next due is computed
- **THEN** doses from the previous 7 days are taken into account
