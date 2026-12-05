// Tracked-item storage in IndexedDB (database P4ndaData).
// Loaded before Blazor so the item read starts while the .NET runtime is still booting.
//
// Stores:
//   items        { id, json }          json = ItemSummary serialised by .NET (opaque here)
//   occurrences  { itemId, t, a, s, u } t = actual time in ms (index only); a/s = .NET DateTime strings
//                auto-increment key, index byItemTime on [itemId, t] (doses may share a time)
//   meta         { key, value }        migratedFromLocalStorage, legacyLocalStorageRemoved (ISO times)
//
// Data crosses to .NET as JSON strings so it is parsed once, with the source-generated serialiser.

(function () {
	const DB_NAME = 'P4ndaData';
	const DB_VERSION = 1;
	const ITEMS = 'items';
	const OCCURRENCES = 'occurrences';
	const META = 'meta';
	const BY_ITEM_TIME = 'byItemTime';
	const MIGRATED_KEY = 'migratedFromLocalStorage';
	const LEGACY_REMOVED_KEY = 'legacyLocalStorageRemoved';
	const MIN_T = -8640000000000000;
	const MAX_T = 8640000000000000;

	let dbPromise = null;

	function openDb() {
		if (dbPromise) return dbPromise;
		dbPromise = new Promise((resolve, reject) => {
			if (!('indexedDB' in self)) {
				reject(new Error('IndexedDB is not available in this browser.'));
				return;
			}
			const request = indexedDB.open(DB_NAME, DB_VERSION);
			request.onupgradeneeded = () => {
				const db = request.result;
				if (!db.objectStoreNames.contains(ITEMS)) {
					db.createObjectStore(ITEMS, { keyPath: 'id' });
				}
				if (!db.objectStoreNames.contains(OCCURRENCES)) {
					const store = db.createObjectStore(OCCURRENCES, { autoIncrement: true });
					store.createIndex(BY_ITEM_TIME, ['itemId', 't']);
				}
				if (!db.objectStoreNames.contains(META)) {
					db.createObjectStore(META, { keyPath: 'key' });
				}
			};
			request.onsuccess = () => {
				const db = request.result;
				// Let a future version upgrade proceed in another tab.
				db.onversionchange = () => { db.close(); dbPromise = null; };
				resolve(db);
			};
			request.onerror = () => { dbPromise = null; reject(request.error); };
			request.onblocked = () => console.warn('P4ndaData upgrade blocked by another open tab.');
		});
		return dbPromise;
	}

	function done(tx) {
		return new Promise((resolve, reject) => {
			tx.oncomplete = () => resolve();
			tx.onerror = () => reject(tx.error);
			tx.onabort = () => reject(tx.error || new Error('Transaction aborted'));
		});
	}

	function request(req) {
		return new Promise((resolve, reject) => {
			req.onsuccess = () => resolve(req.result);
			req.onerror = () => reject(req.error);
		});
	}

	function itemRange(itemId, fromT, toT) {
		return IDBKeyRange.bound([itemId, fromT ?? MIN_T], [itemId, toT ?? MAX_T]);
	}

	function toRecord(itemId, o) {
		return { itemId, t: o.t, a: o.a, s: o.s, u: o.u ?? null };
	}

	function fromRecord(r) {
		return { a: r.a, s: r.s, u: r.u };
	}

	// Deletes an item's occurrences in [fromT, toT] inside an open transaction. Resolves once the deletes
	// are queued, so anything added afterwards in the same transaction is never caught by them.
	function deleteRange(tx, itemId, fromT, toT) {
		const store = tx.objectStore(OCCURRENCES);
		return request(store.index(BY_ITEM_TIME).getAllKeys(itemRange(itemId, fromT, toT)))
			.then(keys => { for (const key of keys) store.delete(key); });
	}

	async function readItems() {
		const db = await openDb();
		const tx = db.transaction([ITEMS, META], 'readonly');
		const [records, marker, legacyRemoved] = await Promise.all([
			request(tx.objectStore(ITEMS).getAll()),
			request(tx.objectStore(META).get(MIGRATED_KEY)),
			request(tx.objectStore(META).get(LEGACY_REMOVED_KEY)),
		]);
		// Item JSON is passed through untouched.
		return '{"migrated":' + (marker ? 'true' : 'false')
			+ ',"migratedAt":' + JSON.stringify(marker && marker.value ? marker.value : null)
			+ ',"legacyRemoved":' + (legacyRemoved ? 'true' : 'false')
			+ ',"items":[' + records.map(r => r.json).join(',') + ']}';
	}

	// Started as soon as this script loads; the first loadItems() call uses it, unless anything has been
	// written since (for example the app opened on the editor and an item was saved or deleted).
	let prefetch = readItems();
	prefetch.catch(() => { /* reported when .NET asks */ });

	function discardPrefetch() {
		prefetch = null;
	}

	async function loadItems() {
		if (prefetch) {
			const p = prefetch;
			prefetch = null;
			return p;
		}
		return readItems();
	}

	// Occurrences for one item as a JSON array of { a, s, u }, oldest first unless newestFirst.
	async function getOccurrences(itemId, fromT, toT, limit, newestFirst) {
		const db = await openDb();
		const tx = db.transaction(OCCURRENCES, 'readonly');
		const index = tx.objectStore(OCCURRENCES).index(BY_ITEM_TIME);
		const range = itemRange(itemId, fromT, toT);

		if (!limit && !newestFirst) {
			const all = await request(index.getAll(range));
			return JSON.stringify(all.map(fromRecord));
		}

		return new Promise((resolve, reject) => {
			const result = [];
			const cursorReq = index.openCursor(range, newestFirst ? 'prev' : 'next');
			cursorReq.onsuccess = () => {
				const cursor = cursorReq.result;
				if (!cursor || (limit && result.length >= limit)) {
					resolve(JSON.stringify(result));
					return;
				}
				result.push(fromRecord(cursor.value));
				cursor.continue();
			};
			cursorReq.onerror = () => reject(cursorReq.error);
		});
	}

	// One item record's JSON, or null.
	async function getItem(itemId) {
		const db = await openDb();
		const record = await request(db.transaction(ITEMS, 'readonly').objectStore(ITEMS).get(itemId));
		return record ? record.json : null;
	}

	// Settings-only change (e.g. favourite): just the item record.
	async function putItem(itemId, itemJson) {
		discardPrefetch();
		const db = await openDb();
		const tx = db.transaction(ITEMS, 'readwrite');
		tx.objectStore(ITEMS).put({ id: itemId, json: itemJson });
		await done(tx);
	}

	// Track Now: one new occurrence plus the updated item record, in one transaction.
	async function addOccurrence(itemId, itemJson, occurrenceJson) {
		discardPrefetch();
		const db = await openDb();
		const tx = db.transaction([ITEMS, OCCURRENCES], 'readwrite');
		tx.objectStore(OCCURRENCES).add(toRecord(itemId, JSON.parse(occurrenceJson)));
		tx.objectStore(ITEMS).put({ id: itemId, json: itemJson });
		await done(tx);
	}

	// Replaces the item record and its occurrences from fromT onward (all of them when fromT is null).
	async function replaceRange(itemId, itemJson, fromT, occurrencesJson) {
		discardPrefetch();
		const occurrences = JSON.parse(occurrencesJson);
		const db = await openDb();
		const tx = db.transaction([ITEMS, OCCURRENCES], 'readwrite');
		const finished = done(tx);
		await deleteRange(tx, itemId, fromT, null);
		const store = tx.objectStore(OCCURRENCES);
		for (const o of occurrences) store.add(toRecord(itemId, o));
		tx.objectStore(ITEMS).put({ id: itemId, json: itemJson });
		await finished;
	}

	async function deleteItem(itemId) {
		discardPrefetch();
		const db = await openDb();
		const tx = db.transaction([ITEMS, OCCURRENCES], 'readwrite');
		const finished = done(tx);
		await deleteRange(tx, itemId, null, null);
		tx.objectStore(ITEMS).delete(itemId);
		await finished;
	}

	// Deletes the pre-IndexedDB copies (localStorage keys starting with prefix), then records that it was done.
	// Safe to repeat: a failure part-way leaves the marker unset and the next start tries again.
	async function removeLegacyItems(prefix) {
		const keys = [];
		for (let i = 0; i < localStorage.length; i++) {
			const key = localStorage.key(i);
			if (key !== null && key.startsWith(prefix)) keys.push(key);
		}
		for (const key of keys) localStorage.removeItem(key);

		const db = await openDb();
		const tx = db.transaction(META, 'readwrite');
		const finished = done(tx);
		tx.objectStore(META).put({ key: LEGACY_REMOVED_KEY, value: new Date().toISOString(), removed: keys.length });
		await finished;
		return keys.length;
	}

	// Import and migration: [{ id, json, occurrences: [{ t, a, s, u }] }]. Each item listed replaces any
	// existing one with the same id; other items are kept. All or nothing.
	async function bulkReplace(payloadJson, markMigrated) {
		discardPrefetch();
		const items = JSON.parse(payloadJson);
		const db = await openDb();
		const tx = db.transaction([ITEMS, OCCURRENCES, META], 'readwrite');
		const finished = done(tx);
		const occurrenceStore = tx.objectStore(OCCURRENCES);
		const itemStore = tx.objectStore(ITEMS);
		for (const item of items) {
			await deleteRange(tx, item.id, null, null);
			for (const o of item.occurrences) occurrenceStore.add(toRecord(item.id, o));
			itemStore.put({ id: item.id, json: item.json });
		}
		if (markMigrated) {
			tx.objectStore(META).put({ key: MIGRATED_KEY, value: new Date().toISOString() });
		}
		await finished;
	}

	// Every item with its full history: [{ json, occurrences: [{ a, s, u }] }], oldest first.
	async function exportAll() {
		const db = await openDb();
		const tx = db.transaction([ITEMS, OCCURRENCES], 'readonly');
		const items = await request(tx.objectStore(ITEMS).getAll());
		const index = tx.objectStore(OCCURRENCES).index(BY_ITEM_TIME);
		const parts = await Promise.all(items.map(async item => {
			const occurrences = await request(index.getAll(itemRange(item.id, null, null)));
			return '{"json":' + JSON.stringify(item.json) + ',"occurrences":' + JSON.stringify(occurrences.map(fromRecord)) + '}';
		}));
		return '[' + parts.join(',') + ']';
	}

	// --- Storage protection (Storage API) ---

	async function persisted() {
		try {
			return !!(navigator.storage && navigator.storage.persisted && await navigator.storage.persisted());
		} catch {
			return false;
		}
	}

	async function persist() {
		try {
			if (!(navigator.storage && navigator.storage.persist)) return false;
			if (await persisted()) return true;
			return !!(await navigator.storage.persist());
		} catch {
			return false;
		}
	}

	// JSON { usage, quota } in bytes, or null when the browser doesn't report it.
	async function estimate() {
		try {
			if (!(navigator.storage && navigator.storage.estimate)) return null;
			const e = await navigator.storage.estimate();
			return JSON.stringify({ usage: e.usage ?? 0, quota: e.quota ?? 0 });
		} catch {
			return null;
		}
	}

	// Safari (WebKit, not Chromium/Firefox on iOS) in a browser tab rather than an installed app.
	function isSafariBrowserTab() {
		const ua = navigator.userAgent || '';
		const isWebKit = /AppleWebKit/.test(ua) && /Safari/.test(ua);
		const isOtherEngine = /Chrome|Chromium|CriOS|Edg|EdgiOS|OPR|FxiOS|Firefox|Android/.test(ua);
		const standalone = window.matchMedia?.('(display-mode: standalone)').matches || navigator.standalone === true;
		return isWebKit && !isOtherEngine && !standalone;
	}

	window.itemStore = {
		loadItems,
		getItem,
		putItem,
		getOccurrences,
		addOccurrence,
		replaceRange,
		deleteItem,
		bulkReplace,
		removeLegacyItems,
		exportAll,
		persist,
		persisted,
		estimate,
		isSafariBrowserTab,
	};
})();
