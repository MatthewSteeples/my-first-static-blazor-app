import { sqliteTable, text } from "drizzle-orm/sqlite-core";

export const syncEvents = sqliteTable("sync_events", {
	eventId: text("event_id").primaryKey(),
	eventType: text("event_type").notNull(),
	itemId: text("item_id").notNull(),
	timestamp: text("timestamp").notNull(),
	payload: text("payload"),
	receivedAt: text("received_at").notNull(),
});

// One row per item with a reminder. Holds only the item id and times: never names or history.
export const reminders = sqliteTable("reminders", {
	itemId: text("item_id").primaryKey(),
	dueAt: text("due_at").notNull(),
	sentAt: text("sent_at"),
});
