// Due-dose reminders: page-side helpers for push subscription, the local schedule copy the service worker reads,
// and schedule uploads. Depends on periodic-sync.js (window.periodicSyncSetup.getJwt) for the identity token.
// Shared DB constants must match periodic-sync.js, sync-queue.js and the service workers.

(function () {
	const DB_NAME = 'BlazorTracker';
	const DB_VERSION = 3;
	const AUTH_STORE = 'auth';
	const SYNC_STORE = 'syncQueue';
	const REMINDER_STORE = 'reminders';
	const PENDING_KEY = 'reminders-pending';
	const LAST_REQUEST_KEY = 'reminders-last-request';
	// { at: ISO time, method, ok, status: HTTP status or 'network' | 'no-token', source: 'page' | 'background' }
	const LAST_RESULT_KEY = 'reminders-last-result';
	const SYNC_TAG = 'reminders';

	function openDb() {
		return new Promise((resolve, reject) => {
			const request = indexedDB.open(DB_NAME, DB_VERSION);
			request.onupgradeneeded = () => {
				const db = request.result;
				if (!db.objectStoreNames.contains(AUTH_STORE)) db.createObjectStore(AUTH_STORE);
				if (!db.objectStoreNames.contains(SYNC_STORE)) db.createObjectStore(SYNC_STORE, { keyPath: 'id' });
				if (!db.objectStoreNames.contains(REMINDER_STORE)) db.createObjectStore(REMINDER_STORE, { keyPath: 'itemId' });
			};
			request.onsuccess = () => resolve(request.result);
			request.onerror = () => reject(request.error);
		});
	}

	async function withStore(storeName, mode, run) {
		const db = await openDb();
		return new Promise((resolve, reject) => {
			const tx = db.transaction(storeName, mode);
			const req = run(tx.objectStore(storeName));
			tx.oncomplete = () => resolve(req?.result);
			tx.onerror = () => reject(tx.error);
		});
	}

	function base64UrlToBytes(value) {
		const b64 = value.replace(/-/g, '+').replace(/_/g, '/');
		const padded = b64 + '='.repeat((4 - (b64.length % 4)) % 4);
		return Uint8Array.from(atob(padded), c => c.charCodeAt(0));
	}

	function sameKey(buffer, bytes) {
		if (!buffer) return false;
		const a = new Uint8Array(buffer);
		return a.length === bytes.length && a.every((v, i) => v === bytes[i]);
	}

	function isSupported() {
		return 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
	}

	async function getRegistration() {
		return navigator.serviceWorker.ready;
	}

	async function getJwt() {
		return window.periodicSyncSetup?.getJwt ? await window.periodicSyncSetup.getJwt() : null;
	}

	async function registerRetry() {
		try {
			const registration = await getRegistration();
			if (registration?.sync) await registration.sync.register(SYNC_TAG);
		} catch {
			// Background Sync unsupported: the page retries on its next start.
		}
	}

	async function recordResult(method, ok, status) {
		try {
			await withStore(AUTH_STORE, 'readwrite', store =>
				store.put({ at: new Date().toISOString(), method, ok, status: String(status), source: 'page' }, LAST_RESULT_KEY));
		} catch {
			// Diagnostics only
		}
	}

	window.dueReminders = {
		// 'granted' | 'denied' | 'default' | 'unsupported'
		getPermission: function () {
			return isSupported() ? Notification.permission : 'unsupported';
		},

		requestPermission: async function () {
			if (!isSupported()) return 'unsupported';
			if (Notification.permission !== 'default') return Notification.permission;
			return await Notification.requestPermission();
		},

		getSubscriptionEndpoint: async function () {
			if (!isSupported()) return null;
			try {
				const subscription = await (await getRegistration()).pushManager.getSubscription();
				return subscription?.endpoint ?? null;
			} catch {
				return null;
			}
		},

		// Returns { endpoint } or { error: 'unsupported' | 'denied' | 'server' | 'subscribe' }.
		subscribe: async function () {
			if (!isSupported()) return { error: 'unsupported' };
			if (Notification.permission !== 'granted') return { error: 'denied' };

			let publicKey;
			try {
				const response = await fetch('/api/push/vapid-public-key', { cache: 'no-store' });
				if (!response.ok) return { error: 'server' };
				publicKey = (await response.json()).publicKey;
			} catch {
				return { error: 'server' };
			}

			try {
				const registration = await getRegistration();
				const keyBytes = base64UrlToBytes(publicKey);
				const existing = await registration.pushManager.getSubscription();
				if (existing && sameKey(existing.options?.applicationServerKey, keyBytes)) {
					return { endpoint: existing.endpoint };
				}
				// Key rotated (or none yet): subscribe again with the current key.
				if (existing) await existing.unsubscribe();

				const subscription = await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: keyBytes });
				return { endpoint: subscription.endpoint };
			} catch {
				return { error: 'subscribe' };
			}
		},

		unsubscribe: async function () {
			if (!isSupported()) return;
			try {
				const subscription = await (await getRegistration()).pushManager.getSubscription();
				if (subscription) await subscription.unsubscribe();
			} catch {
				// Nothing to do
			}
		},

		// entries: [{ itemId, name, dueAtUtc }] — names stay on the device.
		writeLocalSchedule: async function (entriesJson) {
			const entries = typeof entriesJson === 'string' ? JSON.parse(entriesJson) : entriesJson;
			await withStore(REMINDER_STORE, 'readwrite', store => {
				store.clear();
				for (const entry of entries) store.put(entry);
				return null;
			});
		},

		clearLocalSchedule: async function () {
			await withStore(REMINDER_STORE, 'readwrite', store => store.clear());
		},

		// method: 'PUT' with body { endpoint, reminders: [{ itemId, dueAt }] }, or 'DELETE'. Returns true when the server accepted it.
		upload: async function (method, bodyJson) {
			const body = typeof bodyJson === 'string' ? JSON.parse(bodyJson) : bodyJson;
			await withStore(AUTH_STORE, 'readwrite', store => {
				store.put({ method, body: body ?? null }, LAST_REQUEST_KEY);
				return store.put(true, PENDING_KEY);
			});

			try {
				const token = await getJwt();
				if (!token) {
					await recordResult(method, false, 'no-token');
					await registerRetry();
					return false;
				}

				const response = await fetch('/api/reminders', {
					method,
					headers: { 'Authorization': `Bearer ${token}`, 'Content-Type': 'application/json' },
					body: method === 'PUT' ? JSON.stringify(body) : undefined,
					cache: 'no-store'
				});

				await recordResult(method, response.ok, response.status);
				if (response.ok) {
					await withStore(AUTH_STORE, 'readwrite', store => store.delete(PENDING_KEY));
					return true;
				}

				if (response.status >= 500) await registerRetry();
				return false;
			} catch {
				await recordResult(method, false, 'network');
				await registerRetry();
				return false;
			}
		},

		// Troubleshooting: what the server holds for this identity. Returns a JSON string:
		// the server's snapshot, or { error: 'no-token' | 'network' | '<HTTP status>' }.
		getServerSchedule: async function () {
			try {
				const token = await getJwt();
				if (!token) return JSON.stringify({ error: 'no-token' });
				const response = await fetch('/api/reminders', {
					method: 'GET',
					headers: { 'Authorization': `Bearer ${token}` },
					cache: 'no-store'
				});
				if (!response.ok) return JSON.stringify({ error: String(response.status) });
				return JSON.stringify(await response.json());
			} catch {
				return JSON.stringify({ error: 'network' });
			}
		},

		// The device's planned reminders ([{ itemId, name, dueAtUtc }]) and the last upload outcome, as a JSON string.
		getLocalStatus: async function () {
			const read = async (storeName, run) => { try { return await withStore(storeName, 'readonly', run); } catch { return null; } };
			const entries = (await read(REMINDER_STORE, store => store.getAll())) || [];
			const lastResult = (await read(AUTH_STORE, store => store.get(LAST_RESULT_KEY))) || null;
			const pending = (await read(AUTH_STORE, store => store.get(PENDING_KEY))) === true;
			return JSON.stringify({ entries, lastResult, pending });
		},

		isUploadPending: async function () {
			try {
				return (await withStore(AUTH_STORE, 'readonly', store => store.get(PENDING_KEY))) === true;
			} catch {
				return false;
			}
		},

		// Forwards OPEN_ITEM messages from the service worker (notification taps) to .NET.
		listenForOpenItem: function (dotNetRef) {
			if (!('serviceWorker' in navigator)) return;
			navigator.serviceWorker.addEventListener('message', event => {
				if (event.data?.type === 'OPEN_ITEM') {
					dotNetRef.invokeMethodAsync('OpenItem', event.data.itemId ?? null);
				}
			});
		},

		listenForVisibility: function (dotNetRef) {
			document.addEventListener('visibilitychange', () => {
				if (document.visibilityState === 'visible') dotNetRef.invokeMethodAsync('OnVisible');
			});
		},

		// Scrolls the item's card into view and highlights it briefly. Returns false when the card isn't on the page.
		highlightItem: function (itemId) {
			const card = document.getElementById(`item-${itemId}`);
			if (!card) return false;
			card.scrollIntoView({ behavior: 'smooth', block: 'center' });
			card.classList.add('reminder-highlight');
			setTimeout(() => card.classList.remove('reminder-highlight'), 4000);
			return true;
		},

		removeQuery: function () {
			if (window.location.search) {
				history.replaceState(history.state, '', window.location.pathname + window.location.hash);
			}
		}
	};
})();
