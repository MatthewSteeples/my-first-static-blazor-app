# dose-limits Specification

## Purpose
Core safety logic for P4nda Tracker. A tracked item may have one or more limits ("targets"), each saying how many doses are allowed within a rolling time window (for example 1 every 4 hours and 4 every 24 hours for paracetamol). This capability decides whether an item is within its limits, when it is next safe to take, and how future doses should be spaced. The logic lives in `Shared/DoseCalculator.cs` (used by `Shared/Target.cs`, `Shared/TrackedItem.cs` and `Shared/ItemSummary.cs`) and is covered by `Shared.Tests`.

## Requirements

### Requirement: Limit definition
A limit SHALL consist of a quantity (`Qty`, whole number) and a rolling window (`Frequency`, a time span). A limit SHALL only be considered eligible when `Qty > 0` and `Frequency > 0`; ineligible limits MUST be ignored by every calculation in this capability.

#### Scenario: Zero-quantity limit is ignored
- **WHEN** an item has a single limit with `Qty = 0` and `Frequency = 4 hours`
- **THEN** the item's status is `Ok` and no future occurrences are projected

#### Scenario: Limit window entered in hours
- **WHEN** the user enters `Hours = 4` for a limit in the editor
- **THEN** the limit's `Frequency` is stored as a 4-hour time span

### Requirement: Item status
The system SHALL compute an item status of `Ok`, `AtLimit` or `OverLimit`. For each eligible limit, it SHALL count the occurrences whose safety timestamp is strictly later than `now - Frequency`: fewer than `Qty` is `Ok`, exactly `Qty` is `AtLimit`, more than `Qty` is `OverLimit`. The item status SHALL be the most severe status across all eligible limits, and SHALL be `Ok` when there are no eligible limits.

#### Scenario: Reaching and exceeding a daily limit
- **GIVEN** an item with a limit of 4 per 1 day
- **WHEN** 4 occurrences are recorded at the same moment
- **THEN** the status is `AtLimit`
- **AND WHEN** a fifth occurrence is recorded
- **THEN** the status is `OverLimit`

#### Scenario: Most severe limit wins
- **GIVEN** an item with limits 1 per 4 hours and 4 per 24 hours
- **WHEN** the 4-hour limit is `OverLimit` and the 24-hour limit is `Ok`
- **THEN** the item status is `OverLimit`

### Requirement: Safety timestamps
Every recorded occurrence SHALL store both an `ActualTimestamp` (when it was taken) and a `SafetyTimestamp` (the earliest time it would have been within all limits). Status and next-due calculations SHALL use safety timestamps, so a dose taken early pushes later doses back. When an item has no eligible limits, the safety timestamp SHALL equal the actual timestamp.

#### Scenario: No limits
- **WHEN** a dose is recorded for an item with no eligible limits
- **THEN** its safety timestamp equals its actual timestamp

### Requirement: Safety timestamp calculation
When an occurrence is added at time T, its safety timestamp SHALL be the latest, across eligible limits, of the earliest permitted time at T, computed only from the safety timestamps of occurrences whose actual timestamp is before T.

#### Scenario: Dose taken early is shifted for safety
- **GIVEN** limits 4 per 1 day and 1 per 4 hours, with doses at 12:00 and 16:00
- **WHEN** a dose is recorded at 19:00
- **THEN** its actual timestamp is 19:00 and its safety timestamp is 20:00

#### Scenario: Dose taken on time is not shifted
- **GIVEN** limits 4 per 1 day and 1 per 4 hours, with a dose at 12:00
- **WHEN** a dose is recorded at 16:00
- **THEN** its safety timestamp is 16:00

### Requirement: Out-of-order occurrences
When an occurrence is added with an actual timestamp earlier than existing occurrences, the system SHALL recalculate the safety timestamp of every later occurrence, in turn, using only the occurrences before it.

#### Scenario: Back-dated dose
- **WHEN** a dose is added with a time earlier than an already-recorded dose
- **THEN** the already-recorded dose's safety timestamp is recalculated taking the back-dated dose into account

### Requirement: Earliest permitted time per limit
For a single limit at time `now`, the system SHALL consider occurrences at or after `now - Frequency`. If there are fewer than `Qty`, the earliest permitted time SHALL be `now`. If there are exactly `Qty`, it SHALL be the oldest of them plus `Frequency`. If there are more than `Qty`, it SHALL be the occurrence at position `count - Qty` (in stored order) plus `Frequency`.

#### Scenario: Once per day
- **GIVEN** a limit of 1 per day and a dose at 2024-02-28 12:00
- **WHEN** the earliest permitted time is computed at 12:00 the same day
- **THEN** it is 2024-02-29 12:00

### Requirement: Next due time
The next due time of an item SHALL be the latest earliest-permitted time across all eligible limits. If that time equals `now` and every eligible limit has `Qty > 1`, the system SHALL instead use the spaced suggestion (the latest spaced time across eligible limits), so that doses are spread out rather than all allowed immediately.

#### Scenario: Single limit of 4 per day spaces doses evenly
- **GIVEN** an item with one limit of 4 per 1 day and no history
- **WHEN** 5 future occurrences are projected from 2024-02-28 12:00
- **THEN** they are 28th 12:00, 28th 18:00, 29th 00:00, 29th 06:00 and 29th 12:00

### Requirement: Spaced suggestion
For a single limit, the spaced suggestion SHALL be `now` when there are no occurrences after `now - Frequency`. When there are fewer than `Qty` such occurrences, it SHALL be the earliest of them plus `(Frequency / Qty) × count`, or `now` if that is not later than `now`. When there are `Qty` or more, it SHALL equal the earliest permitted time.

#### Scenario: Spreading 4 doses across a day
- **GIVEN** a limit of 4 per 1 day and one dose at 12:00
- **WHEN** the spaced suggestion is computed at 12:00
- **THEN** it is 18:00
- **AND WHEN** a second dose is added at 12:00
- **THEN** the spaced suggestion is 00:00 the next day

### Requirement: Future occurrence projection
The system SHALL project a requested number of future occurrences by repeatedly computing the next due time and treating each projected time as a hypothetical occurrence for the next projection. It SHALL also project a fully spaced series, starting each step from the previous projection and using spaced suggestions. Items without eligible limits SHALL project nothing.

#### Scenario: Projection with no limits
- **WHEN** an item has no eligible limits
- **THEN** projecting future occurrences returns an empty list
