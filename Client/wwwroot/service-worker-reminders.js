// Due-dose reminders: shared by service-worker.js and service-worker.published.js via importScripts.
// Relies on openAuthDb(), authStoreName and appSettingsKey defined by the importing service worker.
//
// Pushes carry no content. The page keeps a local copy of the schedule ({ itemId, name, dueAtUtc }) in the
// 'reminders' store, and this script builds the notification text from it on the device.

const reminderStoreName = 'reminders';
const reminderPendingKey = 'reminders-pending';
const reminderLastRequestKey = 'reminders-last-request';
const reminderLastResultKey = 'reminders-last-result';
const reminderSyncTag = 'reminders';
const reminderDriftMs = 60 * 1000;
const reminderLateMs = 5 * 60 * 1000;

self.addEventListener('push', event => event.waitUntil(onReminderPush()));
self.addEventListener('notificationclick', event => event.waitUntil(onReminderClick(event)));
self.addEventListener('sync', event => {
    if (event.tag === reminderSyncTag) {
        event.waitUntil(onReminderSync());
    }
});

function idbRequest(storeName, mode, run) {
    return openAuthDb().then(db => new Promise((resolve, reject) => {
        const tx = db.transaction(storeName, mode);
        const req = run(tx.objectStore(storeName));
        tx.oncomplete = () => resolve(req?.result);
        tx.onerror = () => reject(tx.error);
    }));
}

async function readReminderEntries() {
    try {
        return (await idbRequest(reminderStoreName, 'readonly', store => store.getAll())) || [];
    } catch {
        return [];
    }
}

async function readAppSettings() {
    try {
        return (await idbRequest(authStoreName, 'readonly', store => store.get(appSettingsKey))) || {};
    } catch {
        return {};
    }
}

function formatReminderTime(ms) {
    return new Date(ms).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
}

/** Returns the { title, tag, itemId } notifications to show for a push received at `now`. Exported for testing. */
function buildReminderNotifications(entries, settings, now) {
    const hideNames = settings?.hideNamesInNotifications === true;
    const withTimes = entries
        .map(e => ({ ...e, dueMs: Date.parse(e.dueAtUtc) }))
        .filter(e => !Number.isNaN(e.dueMs));

    const due = withTimes.filter(e => e.dueMs <= now + reminderDriftMs);
    if (due.length > 0) {
        return due.map(e => {
            const name = hideNames ? 'A dose' : e.name;
            const late = now - e.dueMs > reminderLateMs;
            return {
                title: late ? `${name} has been due since ${formatReminderTime(e.dueMs)}` : `${name} is due`,
                tag: `due-${e.itemId}`,
                itemId: e.itemId
            };
        });
    }

    // Safari cancels subscriptions whose pushes show nothing, so always show something.
    if (withTimes.length > 0) {
        const next = withTimes.reduce((a, b) => (b.dueMs < a.dueMs ? b : a));
        const time = formatReminderTime(next.dueMs);
        return [{
            title: hideNames ? `Next dose from ${time}` : `${next.name}: next dose from ${time}`,
            tag: `due-${next.itemId}`,
            itemId: next.itemId
        }];
    }

    return [{ title: 'A dose may be due', tag: 'due-unknown', itemId: null }];
}

async function onReminderPush() {
    const [entries, settings] = await Promise.all([readReminderEntries(), readAppSettings()]);
    const notifications = buildReminderNotifications(entries, settings, Date.now());

    await Promise.all(notifications.map(n => self.registration.showNotification(n.title, {
        tag: n.tag,
        data: { itemId: n.itemId },
        icon: 'icon-192.png',
        badge: 'icon-192.png'
    })));
}

async function onReminderClick(event) {
    event.notification.close();
    const itemId = event.notification.data?.itemId || null;

    const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
    const existing = windows.find(c => new URL(c.url).origin === self.location.origin);

    if (existing) {
        await existing.focus();
        existing.postMessage({ type: 'OPEN_ITEM', itemId });
        return;
    }

    // Never records a dose: it only opens Home with the item highlighted.
    await self.clients.openWindow(itemId ? `./?item=${encodeURIComponent(itemId)}` : './');
}

/** Retries the last schedule upload (or delete) that failed while the page was offline. */
async function onReminderSync() {
    try {
        const pending = await idbRequest(authStoreName, 'readonly', store => store.get(reminderPendingKey));
        if (!pending) return;

        const settings = await readAppSettings();
        const last = await idbRequest(authStoreName, 'readonly', store => store.get(reminderLastRequestKey));
        // Withdrawn consent may still owe the server a DELETE.
        if (!last || (settings.remindersConsent !== true && last.method !== 'DELETE')) return;

        const token = await getStoredJwt();
        if (!token) return;

        const response = await fetch('/api/reminders', {
            method: last.method,
            headers: {
                'Authorization': `Bearer ${token}`,
                'Content-Type': 'application/json'
            },
            body: last.method === 'PUT' ? JSON.stringify(last.body) : undefined,
            cache: 'no-store'
        });

        await idbRequest(authStoreName, 'readwrite', store => store.put(
            { at: new Date().toISOString(), method: last.method, ok: response.ok, status: String(response.status), source: 'background' },
            reminderLastResultKey));

        if (response.ok) {
            await idbRequest(authStoreName, 'readwrite', store => store.delete(reminderPendingKey));
        } else if (response.status >= 500) {
            throw new Error(`Reminder upload failed (${response.status})`); // let the browser retry
        }
    } catch (error) {
        console.warn('Service worker: reminder sync failed', error);
        throw error;
    }
}
