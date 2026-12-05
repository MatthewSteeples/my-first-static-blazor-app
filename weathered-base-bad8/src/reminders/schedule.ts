// Pure reminder scheduling rules for the per-identity Durable Object.
// Kept free of Durable Object / Drizzle types so they can be unit tested.

export const ONE_WEEK_MS = 7 * 24 * 60 * 60 * 1000;
export const THIRTY_DAYS_MS = 30 * 24 * 60 * 60 * 1000;
export const MAX_REMINDERS = 100;

export interface ReminderRow {
	itemId: string;
	/** ISO-8601 UTC. */
	dueAt: string;
	/** ISO-8601 UTC when the push covering this reminder was sent (or given up on), otherwise null. */
	sentAt: string | null;
}

export interface IncomingReminder {
	itemId: string;
	dueAt: string;
}

/**
 * Replaces the stored schedule with the incoming one.
 * - Items left out of `incoming` are dropped.
 * - Reminders whose due time is not later than `now` are ignored.
 * - An item keeps its `sentAt` only when its due time is unchanged, so the same due time is never pushed twice.
 */
export function applySchedule(existing: ReminderRow[], incoming: IncomingReminder[], now: number): ReminderRow[] {
	const byItem = new Map(existing.map((r) => [r.itemId.toLowerCase(), r]));
	const result = new Map<string, ReminderRow>();

	for (const reminder of incoming) {
		const dueMs = Date.parse(reminder.dueAt);
		if (Number.isNaN(dueMs) || dueMs <= now) continue;

		const key = reminder.itemId.toLowerCase();
		const previous = byItem.get(key);
		const sameDueTime = previous !== undefined && Date.parse(previous.dueAt) === dueMs;

		result.set(key, {
			itemId: key,
			dueAt: new Date(dueMs).toISOString(),
			sentAt: sameDueTime ? previous.sentAt : null,
		});
	}

	return [...result.values()];
}

/** Unsent reminders whose due time has arrived. */
export function dueReminders(rows: ReminderRow[], now: number): ReminderRow[] {
	return rows.filter((r) => r.sentAt === null && Date.parse(r.dueAt) <= now);
}

/**
 * When the single alarm should next fire: the earlier of the next unsent reminder and the weekly inactivity check.
 * While a push retry is pending, unsent reminders are not retried before `retryAt`.
 */
export function nextAlarmAt(rows: ReminderRow[], nextInactivityCheckAt: number, retryAt: number | null = null): number {
	let next = nextInactivityCheckAt;

	for (const row of rows) {
		if (row.sentAt !== null) continue;
		let due = Date.parse(row.dueAt);
		if (retryAt !== null && due < retryAt) due = retryAt;
		if (due < next) next = due;
	}

	return next;
}

/**
 * True when the object has had neither an event nor a reminder schedule in the last 30 days.
 * Timestamps are epoch milliseconds, or null when there has never been one.
 */
export function isInactive(latestEventAt: number | null, lastScheduleAt: number | null, now: number): boolean {
	const latest = Math.max(latestEventAt ?? -Infinity, lastScheduleAt ?? -Infinity);
	if (!Number.isFinite(latest)) return true;
	return now - latest > THIRTY_DAYS_MS;
}

const ALLOWED_PUSH_HOSTS: Array<(host: string) => boolean> = [
	(h) => h === "fcm.googleapis.com",
	(h) => h === "push.services.mozilla.com" || h.endsWith(".push.services.mozilla.com"),
	(h) => h === "push.apple.com" || h.endsWith(".push.apple.com"),
	(h) => h.endsWith(".notify.windows.com"),
];

/** Only https endpoints on known browser push services are accepted, so the Worker can't be pointed at arbitrary URLs. */
export function isAllowedPushEndpoint(endpoint: string): boolean {
	let url: URL;
	try {
		url = new URL(endpoint);
	} catch {
		return false;
	}

	if (url.protocol !== "https:" || url.username || url.password || url.port) return false;
	const host = url.hostname.toLowerCase();
	return ALLOWED_PUSH_HOSTS.some((allowed) => allowed(host));
}
