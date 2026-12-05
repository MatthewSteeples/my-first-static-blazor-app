import { describe, expect, test } from "vitest";
import {
	applySchedule,
	dueReminders,
	isAllowedPushEndpoint,
	isInactive,
	nextAlarmAt,
	ONE_WEEK_MS,
	type ReminderRow,
	describeSchedule,
} from "./schedule";

const DAY = 24 * 60 * 60 * 1000;
const at = (hh: number, mm = 0) => Date.UTC(2024, 1, 28, hh, mm);
const iso = (ms: number) => new Date(ms).toISOString();
const ITEM_A = "6f1d1c3e-1111-4a5b-9c9d-0123456789ab";
const ITEM_B = "7a2e2d4f-2222-4b6c-8d0e-123456789abc";

describe("applySchedule", () => {
	test("same due time keeps sentAt, so it is not pushed twice", () => {
		const existing: ReminderRow[] = [{ itemId: ITEM_A, dueAt: iso(at(12)), sentAt: iso(at(12)) }];

		// Re-sent at 11:59 (e.g. app restarted just before) with the same due time.
		const result = applySchedule(existing, [{ itemId: ITEM_A, dueAt: iso(at(12)) }], at(11, 59));

		expect(result).toEqual([{ itemId: ITEM_A, dueAt: iso(at(12)), sentAt: iso(at(12)) }]);
	});

	test("changed due time clears sentAt", () => {
		const existing: ReminderRow[] = [{ itemId: ITEM_A, dueAt: iso(at(12)), sentAt: iso(at(12)) }];

		const result = applySchedule(existing, [{ itemId: ITEM_A, dueAt: iso(at(16, 10)) }], at(12, 10));

		expect(result).toEqual([{ itemId: ITEM_A, dueAt: iso(at(16, 10)), sentAt: null }]);
	});

	test("due times that have passed are dropped", () => {
		const result = applySchedule([], [{ itemId: ITEM_A, dueAt: iso(at(12)) }], at(12, 5));

		expect(result).toEqual([]);
	});

	test("items left out of the new schedule are removed", () => {
		const existing: ReminderRow[] = [
			{ itemId: ITEM_A, dueAt: iso(at(12)), sentAt: null },
			{ itemId: ITEM_B, dueAt: iso(at(13)), sentAt: null },
		];

		const result = applySchedule(existing, [{ itemId: ITEM_B, dueAt: iso(at(13)) }], at(10));

		expect(result.map((r) => r.itemId)).toEqual([ITEM_B]);
	});

	test("timestamps with offsets are normalised to UTC ISO", () => {
		const result = applySchedule([], [{ itemId: ITEM_A.toUpperCase(), dueAt: "2024-02-28T13:00:00+01:00" }], at(10));

		expect(result).toEqual([{ itemId: ITEM_A, dueAt: iso(at(12)), sentAt: null }]);
	});
});

describe("dueReminders", () => {
	test("returns unsent reminders whose time has arrived", () => {
		const rows: ReminderRow[] = [
			{ itemId: ITEM_A, dueAt: iso(at(12)), sentAt: null },
			{ itemId: ITEM_B, dueAt: iso(at(12)), sentAt: iso(at(12)) },
			{ itemId: "c", dueAt: iso(at(13)), sentAt: null },
		];

		expect(dueReminders(rows, at(12)).map((r) => r.itemId)).toEqual([ITEM_A]);
	});
});

describe("nextAlarmAt", () => {
	test("reminder earlier than the weekly check wins", () => {
		const rows: ReminderRow[] = [{ itemId: ITEM_A, dueAt: iso(at(15)), sentAt: null }];

		expect(nextAlarmAt(rows, at(12) + 5 * DAY)).toBe(at(15));
	});

	test("weekly check wins when it is earlier or nothing is unsent", () => {
		const rows: ReminderRow[] = [
			{ itemId: ITEM_A, dueAt: iso(at(12) + 8 * DAY), sentAt: null },
			{ itemId: ITEM_B, dueAt: iso(at(13)), sentAt: iso(at(13)) },
		];

		expect(nextAlarmAt(rows, at(12) + ONE_WEEK_MS)).toBe(at(12) + ONE_WEEK_MS);
	});

	test("pending retry holds overdue reminders until retryAt", () => {
		const rows: ReminderRow[] = [{ itemId: ITEM_A, dueAt: iso(at(12)), sentAt: null }];

		expect(nextAlarmAt(rows, at(12) + ONE_WEEK_MS, at(12, 1))).toBe(at(12, 1));
	});
});

describe("isInactive", () => {
	const now = at(12);

	test("40-day-old event but a 2-day-old schedule is kept", () => {
		expect(isInactive(now - 40 * DAY, now - 2 * DAY, now)).toBe(false);
	});

	test("nothing for over 30 days is deleted", () => {
		expect(isInactive(now - 31 * DAY, now - 35 * DAY, now)).toBe(true);
	});

	test("never any activity is deleted", () => {
		expect(isInactive(null, null, now)).toBe(true);
	});

	test("recent event alone is kept", () => {
		expect(isInactive(now - DAY, null, now)).toBe(false);
	});
});

describe("isAllowedPushEndpoint", () => {
	test.each([
		"https://fcm.googleapis.com/fcm/send/abc",
		"https://updates.push.services.mozilla.com/wpush/v2/abc",
		"https://web.push.apple.com/abc",
		"https://wns2-par02p.notify.windows.com/w/?token=abc",
	])("accepts %s", (endpoint) => {
		expect(isAllowedPushEndpoint(endpoint)).toBe(true);
	});

	test.each([
		"https://example.com/hook",
		"http://fcm.googleapis.com/fcm/send/abc",
		"https://fcm.googleapis.com.evil.example/x",
		"https://fcm.googleapis.com:8443/x",
		"https://user:pass@fcm.googleapis.com/x",
		"not a url",
	])("rejects %s", (endpoint) => {
		expect(isAllowedPushEndpoint(endpoint)).toBe(false);
	});
});

describe("describeSchedule", () => {
	const at = (iso: string) => Date.parse(iso);

	test("reports the endpoint by host only, and lists reminders by due time with their sent state", () => {
		const snapshot = describeSchedule(
			[
				{ itemId: "b", dueAt: "2026-12-05T13:08:00.000Z", sentAt: null },
				{ itemId: "a", dueAt: "2026-12-05T09:00:00.000Z", sentAt: "2026-12-05T09:00:01.000Z" },
			],
			"https://fcm.googleapis.com/fcm/send/secret-token",
			at("2026-12-05T11:08:01.000Z"),
			null,
		);

		expect(snapshot.hasEndpoint).toBe(true);
		expect(snapshot.endpointHost).toBe("fcm.googleapis.com");
		expect(JSON.stringify(snapshot)).not.toContain("secret-token");
		expect(snapshot.lastScheduleAt).toBe("2026-12-05T11:08:01.000Z");
		expect(snapshot.retryAt).toBeNull();
		expect(snapshot.reminders.map((r) => [r.itemId, r.sentAt])).toEqual([
			["a", "2026-12-05T09:00:01.000Z"],
			["b", null],
		]);
	});

	test("nothing stored", () => {
		expect(describeSchedule([], null, null, null)).toEqual({
			hasEndpoint: false,
			endpointHost: null,
			lastScheduleAt: null,
			retryAt: null,
			reminders: [],
		});
	});
});
