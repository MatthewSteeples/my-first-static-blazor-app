# Design

## Context

See proposal.md for the motivation. Current state that shapes the approach:

- Blazor WebAssembly PWA. Items are read and written through Blazored.LocalStorage (`TrackedItem{Id}` keys) from `Home`, `Grid`, `Edit`, `ViewStats`, `Import`, `Export`, `TrackedItemComponent` and `DueReminderService`, each with its own load loop.
- All dose logic is in `Shared/Target.cs` and `Shared/TrackedItem.cs` and runs over `PastOccurrences` in stored (insertion) order. `AddOccurrence` computes a safety timestamp from occurrences whose actual time is **strictly** before the new one, so doses recorded in the same instant don't see each other. `Edit.Save` re-adds every occurrence, which is O(n²).
- The app already uses IndexedDB (`BlazorTracker`, owned by `periodic-sync.js`, `sync-queue.js`, `reminders.js` and the service workers) with plain JS wrappers and no library.
- Sync events carry the full `TrackedItem` JSON, but are only sent when the experimental posting setting is on. `SyncEventService.EnqueueAsync` currently receives the payload already serialised.
- The in-flight `add-due-dose-reminders` change modifies other `tracked-items` requirements (`Tracked item data`, `Edit an item`); this change doesn't touch those.

## Goals / Non-Goals

**Goals:**
- Start-up cost proportional to the number of items, not the number of doses.
- Status and next-due cost proportional to the doses inside the limit windows.
- One implementation of the safety-critical calculations, shared by full items and summaries.
- Atomic writes: a dose and the item's derived fields never disagree.

**Non-Goals:**
- Changing the export file format or sync payload format.
- Moving app settings, identity or theme out of localStorage.
- Reading items from the service worker (made possible, not done).

## Decisions

### 1. Two stores plus a meta store in a new database `P4ndaData` (version 1)

- `items`: `{ id, json }` where `json` is the `ItemSummary` serialised by .NET's source-generated `SerializationContext`.
- `occurrences`: auto-increment primary key with fields `itemId`, `actual`, `safety` (epoch milliseconds) and `stockUsed`, and an index `byItemActual` on `[itemId, actual]`.
- `meta`: `migratedFromLocalStorage` marker.

Why: item records stay tiny and are read in one `getAll()`. Keeping the summary as an opaque JSON string means JS never parses or re-serialises it: `loadItems()` joins the strings into one JSON array and .NET deserialises once. Occurrences need range queries (paged history, deleting an item's history) and are written one at a time, so they are real records. An auto-increment key with a non-unique index is needed because several doses can share an actual time (the `4 at the same moment` test, minute truncation in the editor), which rules out `[itemId, actual]` as the primary key.

Alternatives: reuse `BlazorTracker` (rejected: its version is bumped by the reminders change and by the service workers; tying item data to those upgrades risks a blocked upgrade taking the main data offline). One record per item holding the full history (rejected: same rewrite cost as today). SQLite compiled to WASM on OPFS (rejected: multi-MB download hurts start-up, and Safari support for synchronous OPFS handles in workers is recent).

### 2. `ItemSummary`: item metadata plus derived fields, computed in C#

Fields: `Id, Name, Category, Favourite, RemindWhenDue, Targets, Schedule, DefaultStockUsage, StockAcquisitions`, plus `LastActual`, `Count`, `TotalStockUsed`, `WindowStart` and `Recent` (list of `{Actual, Safety, StockUsed}` sorted by actual).

`Recent` holds every occurrence with safety timestamp ≥ `WindowStart`, plus at least the newest 5. `WindowStart = min(writeTimeUtc, LastActual) − longest eligible Frequency`. Because time moves forward, every later evaluation at `now ≥ writeTime` needs only occurrences with safety ≥ `now − Frequency` ≥ `WindowStart`, so `Recent` is always sufficient. If the device clock has gone backwards (`now − longest Frequency < WindowStart`), `ItemStore` loads occurrences from `now − longest Frequency` before calculating rather than trusting `Recent`.

Why in C#: the window logic is safety-critical and must be unit-tested in `Shared.Tests`; JS stays a dumb store.

### 3. `DoseCalculator`: one implementation over a sorted window

Static methods taking eligible targets and a list of safety timestamps **sorted ascending**: `GetStatus`, `GetEarliestOccurrence`, `GetSpacedOccurrence`, `GetNextDue`, `GetFutureOccurrences`, `GetFutureSpacedOccurrences`, and `RecomputeSafety(occurrences sorted by actual)`.

- `Target` and `TrackedItem` methods become thin wrappers that sort and delegate, so all existing tests keep exercising the real code.
- Sorting fixes the back-dated-dose bug in the spec delta: with stored order, position `count − Qty` can pick an earlier dose and report next-due hours too early.
- `RecomputeSafety` walks occurrences in actual-time order keeping a window (a sorted list of safety timestamps of earlier doses with safety ≥ current actual − longest Frequency). For each occurrence it uses only doses with a strictly earlier actual time, preserving today's tie behaviour. That makes `Save` O(n·w) instead of O(n²) with identical results.
- Track Now (time = now ≥ `LastActual`) needs only `Recent`; no occurrences are read. A back-dated Track (actual < `LastActual`, only possible when the device clock has gone backwards) loads the full history, adds the dose, recalculates later doses with `RecomputeSafety` and replaces the item in one transaction. It is rare enough that the simpler full rewrite was chosen over a partial-range update. Back-dating through the editor already goes through `Save`.

Equivalence is enforced by a test that keeps a frozen copy of today's `AddOccurrence` algorithm and compares results over generated, in-order histories (including ties and multiple targets).

### 4. `item-store.js` and `IItemStore`

`item-store.js` (loaded before `blazor.webassembly.js`) opens `P4ndaData` and immediately starts `items.getAll()` plus the migration-marker read, keeping the promise. `loadItems()` returns that promise on first call so the read overlaps with .NET start-up, and does a fresh read afterwards.

JS functions: `loadItems`, `isMigrated`, `getOccurrences(itemId, fromMs, toMs, limit, newestFirst)`, `putItem(id, json, occurrencesToPut, occurrenceKeysToDelete)` (one transaction), `replaceItem(id, json, occurrences)`, `deleteItem(id)`, `bulkReplace(items, markMigrated)`, `exportAll()`, `persist()`, `persisted()`, `estimate()`.

`ItemStore` (scoped C# service) owns serialisation and the cached summary list: `LoadSummariesAsync`, `GetItemAsync` (summary + all occurrences → `TrackedItem`), `GetRecentOccurrencesAsync` (paging), `TrackAsync`, `SaveAsync`, `ToggleFavouriteAsync`, `DeleteAsync`, `ImportAsync`, `ExportAsync`, and the storage-protection calls. Interop moves occurrences as a JSON array of short-named records (`a`, `s`, `u`) to keep payloads small.

### 5. Callers

- `Home`/`TrackedItemComponent`/`Grid`: take `ItemSummary`. Next due is computed once per item before sorting; `TrackedItemComparer` compares summaries using `LastActual` and the precomputed next due.
- `Edit`, `ViewStats`, `UsageHistoryChart`, `TrackedItemStatistics`: unchanged model (`TrackedItem`) loaded through `GetItemAsync`.
- `DueReminderService`/`ReminderPlanner`: summaries only.
- `SyncEventService` gains `EnqueueItemChangedAsync(type, itemId, Func<Task<string?>> payload)`: the payload (which needs the full history) is only built when posting is on, so Track Now stays cheap for everyone else.

### 6. Storage protection and backup reminder

`AppSettings` gains `LastExportUtc`, `FirstItemsStoredUtc` and `BackupReminderDismissedUtc` (nullable; older settings JSON reads them as null). `persist()` is called after a save when `persisted()` is false, and when reminders are enabled. Safari detection for the Home Screen tip: WebKit user agent without Chromium tokens and not `display-mode: standalone` / `navigator.standalone`.

## Risks / Trade-offs

- [Migration bug loses data] → localStorage keys are left untouched; migration is one transaction; scenario tests with large and legacy-format data; marker only set in the same transaction.
- [User downgrades to an older build after migrating] → the old build reads the stale localStorage copy and won't see doses tracked since. Acceptable for one release; called out in the release note.
- [`Recent` window misses doses when limits change] → the summary is rebuilt from full history on every `SaveAsync`, which is the only way limits change; `WindowStart` is recomputed then.
- [Two tabs writing at once] → each write is a transaction on the item record; the cached summary list is refreshed after every write and on `visibilitychange`. Same exposure as today, no worse.
- [IndexedDB unavailable (some private modes, very old browsers)] → `ItemStore` surfaces an error page saying storage is unavailable rather than silently losing data.
- [Sorting changes results for existing data] → only for histories containing back-dated entries, where the old result was wrong; covered by the new scenarios. In-order histories are checked for identical safety timestamps, status, next due and first spaced time. The **Next Occurrences** list can also differ further down: the old projection fed each projected time back in recorded order, so it could list times out of order (for example 22:30, 04:15, 23:30) and then project from the wrong dose. The new list follows safety-timestamp order.
- [A start-up read taken before a write is stale] → found in testing when the app was opened on the editor: `item-store.js` discards its early read on every write.

## Migration Plan

1. Ship the new build. On first start, `ItemStore` sees no marker, reads `TrackedItem*` keys with Blazored (legacy TimeSpan formats), builds summaries and occurrence rows, and calls `bulkReplace(..., markMigrated: true)`.
2. Old keys stay as a fallback. On the first start at least three calendar months after the migration time stored in the `meta` marker, `ItemStore` deletes every `TrackedItem*` localStorage key (in the background, after the items are loaded) and records `legacyLocalStorageRemoved` in `meta` so it runs once. The rule is `LegacyStorageCleanup.IsDue` in Shared, unit-tested. Keys are removed before the marker is written, so a failure part-way is retried on the next start.
3. Rollback: redeploy the previous build; it reads localStorage as before (stale as noted above). After the three-month removal an older build would find no items; the user's data is still in IndexedDB and returns with the newer build.
