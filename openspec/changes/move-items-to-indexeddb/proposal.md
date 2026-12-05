# Proposal

## Why

Each tracked item is stored as one localStorage JSON string that holds its entire dose history. Start-up loads and parses every item's full history (one interop call per item), sorting recomputes next-due from full history inside every comparison, every **Track Now** rewrites the whole history, and localStorage's ~5 MB origin limit is reachable after a few years of regular use, at which point a dose silently fails to save. Long-term users will have thousands of doses per item, so storage needs to scale with history while keeping start-up fast and next-due cheap.

## What Changes

- Tracked items move from localStorage keys `TrackedItem{Id}` to an IndexedDB database `P4ndaData` with two stores: `items` (one small record per item with metadata, limits, stock and derived fields: last actual time, dose count, total stock used and the recent doses that status and next-due need) and `occurrences` (one record per dose, keyed by item and actual time).
- Start-up reads only the `items` store, started before the .NET runtime finishes booting. Full history is read only by pages that need it (editor, stats, export, sync payloads) and the card's **Show More** history.
- Recording a dose writes one occurrence and one item record in a single transaction. A back-dated dose recalculates safety timestamps only for doses that its limit windows can affect.
- Status, next-due and projection logic move into one shared calculator used by both the full item and the item summary. Doses are considered in safety-timestamp order rather than stored (insertion) order, which fixes the "position `count - Qty`" rule picking the wrong dose after a back-dated entry.
- On first start after the update, existing localStorage items are copied into IndexedDB in one transaction, using the existing legacy-tolerant reader. The old keys are left in place, unwritten, as a fallback, and deleted on the first start at least three months after migration.
- The app asks the browser to mark its storage persistent (`navigator.storage.persist()`) after the first item is saved and when reminders are enabled.
- Settings gains a **Storage** section: whether data is protected from automatic clearing, space used, a **Protect my data** button, a tip for Safari users to add the app to the Home Screen, and the date of the last export.
- Export records the time it was made. Home shows a dismissible backup reminder when items exist and there has been no export for 30 days.
- The export file format and the sync event payloads are unchanged. App settings, browser identity and theme stay in localStorage.

## Capabilities

### New Capabilities
- `data-protection`: requesting persistent storage, the Settings Storage section and the backup reminder that protect on-device data from being cleared.

### Modified Capabilities
- `tracked-items`: items are stored in IndexedDB as an item record plus per-dose records, migrated once from localStorage; save and delete act on the new stores.
- `dose-limits`: the earliest permitted time and spaced suggestion use doses ordered by safety timestamp, and only doses inside the limit windows are needed to compute status and next-due.
- `home-dashboard`: cards are built from item records; the past-occurrences list loads further history on demand; **Track Now** stores one dose record.
- `data-export-import`: export reads every item's full history from the stores and records the export time; import writes items and doses to the stores.

## Impact

- New code: `Shared/DoseCalculator.cs`, `Shared/ItemSummary.cs`, `Client/Services/ItemStore.cs`, `Client/wwwroot/js/item-store.js`, new tests in `Shared.Tests`.
- Changed: `Shared/TrackedItem.cs`, `Shared/Target.cs`, `Shared/Comparers/TrackedItemComparer.cs`, `Shared/SerializationContext.cs`, `Client/Program.cs`, `Client/wwwroot/index.html`, `Client/Pages/{Home,Grid,Edit,ViewStats,Import,Settings}.razor`, `Client/Components/{TrackedItemComponent,Export,UsageHistoryChart}.razor`, `Client/Services/{DueReminderService,AppSettingsService}.cs`.
- No server or API changes. No new packages; Blazored.LocalStorage stays for settings, identity and reading legacy items.
- Data stays on the device. Nothing new is sent anywhere.
