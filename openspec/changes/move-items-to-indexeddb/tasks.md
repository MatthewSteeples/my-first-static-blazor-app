# Tasks

## 1. Dose calculator (Shared, safety-critical)

- [x] 1.1 Copy today's `TrackedItem.AddOccurrence`/`GetFutureOccurrences`/`GetStatus` and `Target` logic into a frozen `Shared.Tests/Legacy/LegacyDoseLogic.cs` used only as a test oracle. Verify it compiles and `dotnet test Shared.Tests` still passes.
- [x] 1.2 Add `Shared/DoseCalculator.cs` with `GetStatus`, `GetEarliestOccurrence`, `GetSpacedOccurrence`, `GetNextDue`, `GetFutureOccurrences`, `GetFutureSpacedOccurrences` over eligible targets and safety timestamps sorted ascending. Make `Target` and `TrackedItem` delegate (sorting their input). Verify every existing test in `Target.tests.cs` and `TrackedItem.tests.cs` passes unchanged.
- [x] 1.3 Add tests for the dose-limits delta: back-dated 11:00 dose after 12:00 with 1 per 4 h gives safety 11:00/15:00, `OverLimit` and next due 19:00 at 13:00; recording order 14:00, 08:00, 10:00 with 2 per 24 h gives 10:00 next day at 15:00. Verify they fail on the legacy oracle and pass on `DoseCalculator`.
- [x] 1.4 Add `DoseCalculator.RecomputeSafety` (single pass in actual-time order with a sliding window, strict "actual before" ties) and use it from `TrackedItem` for full rebuilds. Verify with a randomised test (fixed seed, 200 in-order histories up to 2,000 doses, 1–3 targets, duplicate timestamps) that safety timestamps equal the legacy oracle's.
- [x] 1.5 Add a test that recomputing 5,000 doses with limits 1/4 h and 4/24 h finishes in under 1 second on the test runner, and record the legacy time in the test output for comparison.

## 2. Item summary (Shared)

- [x] 2.1 Add `Shared/ItemSummary.cs` (metadata, `LastActual`, `Count`, `TotalStockUsed`, `WindowStart`, `Recent`) with `FromTrackedItem(item, utcNow)`, `ApplyNewOccurrence(occurrence, utcNow)` and summary-based `GetStatus`, `GetNextDue`, `GetFutureOccurrences`, `GetFutureSpacedOccurrences`, `CalculateCurrentStockLevel`, `CoversEvaluationAt(utcNow)`. Register it and a compact occurrence record (`a`, `s`, `u`) in `SerializationContext`. Verify JSON round-trip tests.
- [x] 2.2 Test the window: the 5,000-dose equivalence scenario (status, next due and 10 projections from summary vs full item at 20 sampled times); widening a limit to 7 days after save includes the last 7 days; no eligible limits keeps only the newest 5; `Recent` always holds at least the newest 5; `CoversEvaluationAt` is false when the clock is before `WindowStart + longest Frequency`. Verify with `dotnet test Shared.Tests`.
- [x] 2.3 Change `TrackedItemComparer` to compare `ItemSummary` with precomputed next due (keep behaviour from the `Item ordering` requirement) and update `TrackedItemComparer.tests.cs`. Change `ReminderPlanner.Plan` to take summaries and update its tests. Verify `dotnet test Shared.Tests`.

## 3. IndexedDB store (Client)

- [x] 3.1 Add `Client/wwwroot/js/item-store.js` (database `P4ndaData` v1: `items {id, json}`, `occurrences` auto-increment with index `byItemActual`, `meta`), with the prefetch at load and the functions listed in design.md. Load it in `index.html` before `blazor.webassembly.js` and add it to the service worker asset list if assets are listed by hand. Verify in the browser preview console that `itemStore.loadItems()` resolves to `"[]"` on a fresh profile and the three stores exist.
- [x] 3.2 Add `Client/Services/ItemStore.cs` (`IItemStore`) implementing the operations in design.md, including the clock-went-backwards fallback and a clear error when IndexedDB can't be opened. Register it in `Program.cs`. Verify by building the client (`dotnet build Client`) with no warnings from the new files.
- [x] 3.3 Add `SyncEventService.EnqueueItemChangedAsync(type, itemId, payloadFactory)` that builds the payload only when posting is on. Verify with posting off that tracking a dose does not call `GetItemAsync` (breakpoint or console log in the preview), and with posting on that the queued event still carries the full item JSON.

## 4. Migration (Client)

- [x] 4.1 In `ItemStore.LoadSummariesAsync`, when the `meta` marker is missing, read `TrackedItem*` keys with Blazored, skip unreadable entries, build summaries and occurrence rows, and write everything plus the marker with `bulkReplace(..., markMigrated: true)`. Record `FirstItemsStoredUtc` if items were migrated. Verify in the preview: seed localStorage with a legacy-format item (`Frequency` `"0.04:00:00:"`) and a 3,000-dose item, reload, and confirm both appear with the same Last tracked, Next due and status as on the previous build, 3,000 rows in `occurrences`, and the localStorage keys untouched.
- [x] 4.2 Verify migration runs once: after migrating, delete an item, reload, and confirm it does not come back. Verify a new profile with no items records the marker and shows the empty state.

## 5. Pages and components (Client)

- [x] 5.1 Switch `Home.razor` and `TrackedItemComponent.razor` to `ItemSummary` from `LoadSummariesAsync`: next due computed once before sorting, Track Now and favourite through `ItemStore`, Past Occurrences from `Recent` with **Show More** paging through `GetRecentOccurrencesAsync` newest-by-actual first. Verify in the preview: Track Now updates Last tracked to "Now" and survives reload; Show More pages past the first 10 on the 3,000-dose item; a back-dated dose is listed in time order.
- [x] 5.2 Switch `Grid.razor` to summaries and `ItemStore.TrackAsync`. Verify in the preview that Track on a row adds a dose and the order matches Home.
- [x] 5.3 Switch `Edit.razor` to `GetItemAsync`/`SaveAsync`/`DeleteAsync` (Save uses `RecomputeSafety`). Verify in the preview: editing a dose time and saving updates safety times; deleting a dose removes its row; deleting the item removes its record and all rows; Cancel stores nothing.
- [x] 5.4 Switch `ViewStats.razor` (and `UsageHistoryChart` inputs) to `GetItemAsync`. Verify the stats page shows the same 30-day figures for the 3,000-dose item as before migration.
- [ ] 5.5 Switch `DueReminderService.LoadItemsAsync` to summaries. Verify with reminders on that the uploaded schedule (network panel, `PUT /api/reminders`) has the same due time as the card's spaced suggestion.
- [x] 5.6 Switch `Export.razor` to `ExportAsync` (occurrences oldest first) and `Import.razor` to `ImportAsync` (replace each imported item and its rows, all in one transaction). Verify an export → delete all → import round trip restores identical items, and the merge scenario (A, B on device; B, C in file).
- [x] 5.7 Remove every remaining `GetItemAsync<TrackedItem>`/`SetItemAsync(nameof(TrackedItem)...` use outside migration. Verify with a search of `Client/` that only `ItemStore` references the `TrackedItem` localStorage prefix.
- [x] 5.8 Update `openspec/specs` purpose lines that list implementation files for `tracked-items` and `home-dashboard` to include `ItemStore`/`item-store.js`/`ItemSummary`/`DoseCalculator`. Verify `openspec validate --strict` passes.

## 6. Storage protection and backup reminder (Client)

- [x] 6.1 Add `LastExportUtc`, `FirstItemsStoredUtc` and `BackupReminderDismissedUtc` to `Shared/AppSettings.cs` with setters in `AppSettingsService`. Verify with a test that older settings JSON without them deserialises with nulls.
- [x] 6.2 Call `persist()` after a save when not persisted, and when reminders are enabled. Set `FirstItemsStoredUtc` on first save. Record `LastExportUtc` after export. Verify in the preview that `navigator.storage.persisted()` becomes true in Chromium after saving an item (or stays false without error where the browser declines).
- [x] 6.3 Add the Settings **Storage** section (protection status, space used, **Protect my data**, Safari Home Screen tip, last export or "Never", explanation that clearing browsing data or uninstalling removes data). Verify each data-protection scenario in the preview, using the user agent override for the Safari tip.
- [x] 6.4 Add the dismissible Home backup reminder with **Export now**. Verify in the preview by setting `LastExportUtc` to 31 days ago (shown), 2 days ago (hidden), dismissing (hidden on reload), and a new user with items stored 3 days ago (hidden).

## 7. Integration checks

- [x] 7.1 Run `dotnet test Shared.Tests` and `dotnet build Client -c Release` and confirm both succeed.
- [x] 7.2 With the 3,000-dose dataset plus four smaller items, measure time from navigation to the Home cards rendering on the previous build and on this build (Performance panel or a `performance.now()` log), and record both numbers in the PR description.
- [x] 7.3 Install the PWA, go offline, and confirm the app loads, Track Now works and the dose is still there after reopening online.

## 8. Remove the localStorage copies

- [x] 8.1 Add `LegacyStorageCleanup.IsDue(migratedAt, alreadyRemoved, utcNow)` (three calendar months) with tests for just before, exactly at, month end, already removed and a load without a migration date.
- [x] 8.2 Return `migratedAt` and `legacyRemoved` from `itemStore.loadItems`, and add `itemStore.removeLegacyItems(prefix)` (delete matching localStorage keys, then record `legacyLocalStorageRemoved` in `meta`).
- [x] 8.3 Call it from `ItemStore.LoadSummariesAsync` in the background when due. Verify in the preview: with the `meta` marker set three months back, reload and confirm the `TrackedItem*` keys are gone, settings and Home cards are unchanged and the marker is written; with it set two months back, the keys stay.

## Workflow follow-up

- Archive the change after review and merge.
