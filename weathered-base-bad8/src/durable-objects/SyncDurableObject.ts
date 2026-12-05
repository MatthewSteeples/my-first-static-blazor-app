import { DurableObject } from "cloudflare:workers";
import { drizzle, type DrizzleSqliteDODatabase } from "drizzle-orm/durable-sqlite";
import { migrate } from "drizzle-orm/durable-sqlite/migrator";
import { inArray, max } from "drizzle-orm";
import journal from "../../drizzle/migrations/meta/_journal.json";
import m0000 from "../../drizzle/migrations/0000_lush_skreet.sql";
import m0001 from "../../drizzle/migrations/0001_reminders.sql";
import { reminders, syncEvents } from "../db/schema";
import {
	applySchedule,
	describeSchedule,
	dueReminders,
	isInactive,
	nextAlarmAt,
	ONE_WEEK_MS,
	type IncomingReminder,
	type ReminderRow,
} from "../reminders/schedule";
import { parseVapidKeys, sendPush } from "../push/vapid";

const RETRY_DELAY_MS = 60 * 1000;
const MAX_PUSH_RETRIES = 3;

// Key-value storage keys (alongside the SQLite tables).
const KEY_PUSH_ENDPOINT = "pushEndpoint";
const KEY_APP_ORIGIN = "appOrigin";
const KEY_LAST_SCHEDULE_AT = "lastScheduleAt";
const KEY_NEXT_INACTIVITY_CHECK_AT = "nextInactivityCheckAt";
const KEY_PUSH_RETRY_AT = "pushRetryAt";
const KEY_PUSH_RETRY_COUNT = "pushRetryCount";

export interface ReminderScheduleRequest {
	endpoint: string;
	appOrigin: string;
	reminders: IncomingReminder[];
}

export class SyncDurableObject extends DurableObject<Env> {
	private db: DrizzleSqliteDODatabase;

	constructor(ctx: DurableObjectState, env: Env) {
		super(ctx, env);
		this.db = drizzle(ctx.storage);

		ctx.blockConcurrencyWhile(async () => {
			await this.runMigrations();
			await this.ensureAlarm();
		});
	}

	private async runMigrations() {
		await migrate(this.db, {
			journal,
			migrations: {
				m0000: m0000,
				m0001: m0001,
			},
		});
	}

	/** Existing objects only had the weekly alarm: keep its time as the next inactivity check. */
	private async ensureAlarm() {
		let nextCheck = await this.ctx.storage.get<number>(KEY_NEXT_INACTIVITY_CHECK_AT);
		if (nextCheck === undefined) {
			const existingAlarm = await this.ctx.storage.getAlarm();
			nextCheck = existingAlarm ?? Date.now() + ONE_WEEK_MS;
			await this.ctx.storage.put(KEY_NEXT_INACTIVITY_CHECK_AT, nextCheck);
		}

		await this.scheduleAlarm();
	}

	private readReminders(): ReminderRow[] {
		return this.db.select().from(reminders).all();
	}

	/** One alarm covers both the weekly inactivity check and the next unsent reminder. */
	private async scheduleAlarm() {
		const nextCheck = (await this.ctx.storage.get<number>(KEY_NEXT_INACTIVITY_CHECK_AT)) ?? Date.now() + ONE_WEEK_MS;
		const retryAt = (await this.ctx.storage.get<number>(KEY_PUSH_RETRY_AT)) ?? null;
		await this.ctx.storage.setAlarm(nextAlarmAt(this.readReminders(), nextCheck, retryAt));
	}

	async alarm() {
		const now = Date.now();

		const nextCheck = (await this.ctx.storage.get<number>(KEY_NEXT_INACTIVITY_CHECK_AT)) ?? now;
		if (now >= nextCheck) {
			const latest = this.db.select({ latest: max(syncEvents.receivedAt) }).from(syncEvents).get()?.latest;
			const latestEventAt = latest ? new Date(latest).getTime() : null;
			const lastScheduleAt = (await this.ctx.storage.get<number>(KEY_LAST_SCHEDULE_AT)) ?? null;

			if (isInactive(latestEventAt, lastScheduleAt, now)) {
				await this.ctx.storage.deleteAll();
				// Recreate the tables so this instance can still serve later requests.
				await this.runMigrations();
				return;
			}

			await this.ctx.storage.put(KEY_NEXT_INACTIVITY_CHECK_AT, now + ONE_WEEK_MS);
		}

		await this.deliverDueReminders(now);
		await this.scheduleAlarm();
	}

	private markSent(rows: ReminderRow[], now: number) {
		if (rows.length === 0) return;
		this.db
			.update(reminders)
			.set({ sentAt: new Date(now).toISOString() })
			.where(inArray(reminders.itemId, rows.map((r) => r.itemId)))
			.run();
	}

	private async clearRetry() {
		await this.ctx.storage.delete([KEY_PUSH_RETRY_AT, KEY_PUSH_RETRY_COUNT]);
	}

	private async clearReminderData() {
		this.db.delete(reminders).run();
		await this.ctx.storage.delete([KEY_PUSH_ENDPOINT, KEY_APP_ORIGIN, KEY_PUSH_RETRY_AT, KEY_PUSH_RETRY_COUNT]);
	}

	/** Sends one payload-less push covering every reminder that is due now. */
	private async deliverDueReminders(now: number) {
		const due = dueReminders(this.readReminders(), now);
		if (due.length === 0) return;

		const retryAt = await this.ctx.storage.get<number>(KEY_PUSH_RETRY_AT);
		if (retryAt !== undefined && now < retryAt) return;

		const endpoint = await this.ctx.storage.get<string>(KEY_PUSH_ENDPOINT);
		const appOrigin = await this.ctx.storage.get<string>(KEY_APP_ORIGIN);
		if (!endpoint || !appOrigin) {
			this.markSent(due, now);
			return;
		}

		let keys;
		try {
			keys = parseVapidKeys(this.env.VAPID_PRIVATE_KEY);
		} catch (error) {
			console.error("Reminder push skipped:", (error as Error).message);
			this.markSent(due, now);
			return;
		}

		const outcome = await sendPush(endpoint, appOrigin, keys);
		console.log(`Reminder push ${outcome} for ${due.length} reminder(s)`);

		switch (outcome) {
			case "sent":
			case "failed":
				this.markSent(due, now);
				await this.clearRetry();
				return;
			case "gone":
				await this.clearReminderData();
				return;
			case "retry": {
				const count = ((await this.ctx.storage.get<number>(KEY_PUSH_RETRY_COUNT)) ?? 0) + 1;
				if (count > MAX_PUSH_RETRIES) {
					this.markSent(due, now);
					await this.clearRetry();
				} else {
					await this.ctx.storage.put({ [KEY_PUSH_RETRY_AT]: now + RETRY_DELAY_MS, [KEY_PUSH_RETRY_COUNT]: count });
				}
				return;
			}
		}
	}

	async fetch(request: Request): Promise<Response> {
		const path = new URL(request.url).pathname;

		try {
			switch (path) {
				case "/event":
					if (request.method !== "POST") break;
					return await this.storeEvent(request);
				case "/reminders":
					if (request.method === "GET") return await this.readSchedule();
					if (request.method === "PUT") return await this.replaceReminders(request);
					if (request.method === "DELETE") return await this.deleteReminders();
					break;
				default:
					return Response.json({ error: "Not found" }, { status: 404 });
			}

			return Response.json({ error: "Method not allowed" }, { status: 405 });
		} catch (error) {
			return Response.json(
				{ error: (error as Error)?.message ?? "Internal error" },
				{ status: 500 }
			);
		}
	}

	private async storeEvent(request: Request): Promise<Response> {
		const body = await request.json() as {
			eventId: string;
			eventType: string;
			itemId: string;
			timestamp: string;
			payload?: string | null;
		};

		const result = await this.db
			.insert(syncEvents)
			.values({
				eventId: body.eventId,
				eventType: body.eventType,
				itemId: body.itemId,
				timestamp: body.timestamp,
				payload: body.payload ?? null,
				receivedAt: new Date().toISOString(),
			})
			.onConflictDoNothing({ target: syncEvents.eventId });

		// Check if the row was actually inserted
		const inserted = (result as any)?.changes !== 0;

		return Response.json({
			stored: inserted,
			eventId: body.eventId,
		});
	}

	private async replaceReminders(request: Request): Promise<Response> {
		const body = await request.json() as ReminderScheduleRequest;
		const now = Date.now();

		const next = applySchedule(this.readReminders(), body.reminders, now);

		this.db.delete(reminders).run();
		for (const row of next) {
			this.db.insert(reminders).values(row).run();
		}

		const previousEndpoint = await this.ctx.storage.get<string>(KEY_PUSH_ENDPOINT);
		if (previousEndpoint !== body.endpoint) {
			await this.clearRetry();
		}

		await this.ctx.storage.put({
			[KEY_PUSH_ENDPOINT]: body.endpoint,
			[KEY_APP_ORIGIN]: body.appOrigin,
			[KEY_LAST_SCHEDULE_AT]: now,
		});

		await this.scheduleAlarm();
		return Response.json({ stored: next.length });
	}

	private async readSchedule(): Promise<Response> {
		const [endpoint, lastScheduleAt, retryAt] = await Promise.all([
			this.ctx.storage.get<string>(KEY_PUSH_ENDPOINT),
			this.ctx.storage.get<number>(KEY_LAST_SCHEDULE_AT),
			this.ctx.storage.get<number>(KEY_PUSH_RETRY_AT),
		]);
		return Response.json(describeSchedule(this.readReminders(), endpoint ?? null, lastScheduleAt ?? null, retryAt ?? null));
	}

	private async deleteReminders(): Promise<Response> {
		await this.clearReminderData();
		await this.scheduleAlarm();
		return new Response(null, { status: 204 });
	}
}
