import { OpenAPIRoute } from "chanfana";
import { z } from "zod";
import { type AppContext } from "../types";
import {
	getBearerToken,
	extractJwk,
	verifyEs256JwtSignature,
	validateJwtClaimsAndKeyBinding,
	getJwtSubject,
} from "../auth/jwt";
import { isAllowedPushEndpoint, MAX_REMINDERS } from "../reminders/schedule";
import { parseVapidKeys } from "../push/vapid";
import type { ReminderScheduleRequest } from "../durable-objects/SyncDurableObject";

const ErrorSchema = z.object({ error: z.string() });

const ReminderScheduleBodySchema = z.object({
	endpoint: z.string().url().refine(isAllowedPushEndpoint, "Push endpoint is not on an allowed push service"),
	reminders: z
		.array(
			z.object({
				itemId: z.string().uuid(),
				dueAt: z.string().datetime({ offset: true }),
			}),
		)
		.max(MAX_REMINDERS),
});

function jsonResponse(c: AppContext, status: number, body: unknown) {
	return c.json(body as any, status as any);
}

/** Verifies the Bearer token and returns the identity's thumbprint, or a 401 response. */
async function authenticate(c: AppContext): Promise<{ subject: string } | { response: Response }> {
	const token = getBearerToken(c);
	if (!token) return { response: jsonResponse(c, 401, { error: "Missing JWT" }) };

	const jwk = extractJwk(token, c);
	if (!jwk) return { response: jsonResponse(c, 401, { error: "Missing public key in JWT header" }) };

	try {
		const valid = await verifyEs256JwtSignature(token, jwk);
		if (!valid) return { response: jsonResponse(c, 401, { error: "Invalid JWT signature" }) };
		await validateJwtClaimsAndKeyBinding(token, jwk);
	} catch (error) {
		return { response: jsonResponse(c, 401, { error: (error as Error)?.message ?? "Invalid token" }) };
	}

	return { subject: getJwtSubject(token) };
}

function stubFor(c: AppContext, subject: string) {
	return c.env.SYNC_DO.get(c.env.SYNC_DO.idFromName(subject));
}

export class VapidPublicKey extends OpenAPIRoute {
	schema = {
		tags: ["Reminders"],
		summary: "Get the VAPID public key browsers subscribe with",
		responses: {
			"200": {
				description: "The public key",
				content: { "application/json": { schema: z.object({ publicKey: z.string() }) } },
			},
			"503": {
				description: "Push is not configured",
				content: { "application/json": { schema: ErrorSchema } },
			},
		},
	};

	async handle(c: AppContext) {
		try {
			return jsonResponse(c, 200, { publicKey: parseVapidKeys(c.env.VAPID_PRIVATE_KEY).publicKey });
		} catch {
			return jsonResponse(c, 503, { error: "Push is not configured" });
		}
	}
}

export class PutReminders extends OpenAPIRoute {
	schema = {
		tags: ["Reminders"],
		summary: "Replace this identity's push endpoint and reminder schedule (item ids and due times only)",
		request: {
			body: {
				content: { "application/json": { schema: ReminderScheduleBodySchema } },
				required: true,
			},
		},
		responses: {
			"200": {
				description: "Schedule stored",
				content: { "application/json": { schema: z.object({ stored: z.number() }) } },
			},
			"400": { description: "Bad request", content: { "application/json": { schema: ErrorSchema } } },
			"401": { description: "JWT missing or invalid", content: { "application/json": { schema: ErrorSchema } } },
		},
	};

	async handle(c: AppContext) {
		const auth = await authenticate(c);
		if ("response" in auth) return auth.response;

		const body = await c.req.json().catch(() => undefined);
		const parsed = ReminderScheduleBodySchema.safeParse(body);
		if (!parsed.success) {
			return jsonResponse(c, 400, { error: "Invalid reminder schedule body" });
		}

		const request: ReminderScheduleRequest = {
			endpoint: parsed.data.endpoint,
			appOrigin: new URL(c.req.url).origin,
			reminders: parsed.data.reminders,
		};

		const doResponse = await stubFor(c, auth.subject).fetch(new Request("https://do/reminders", {
			method: "PUT",
			headers: { "Content-Type": "application/json" },
			body: JSON.stringify(request),
		}));

		return jsonResponse(c, doResponse.status, await doResponse.json());
	}
}

const ScheduleSnapshotSchema = z.object({
	hasEndpoint: z.boolean(),
	endpointHost: z.string().nullable(),
	lastScheduleAt: z.string().nullable(),
	retryAt: z.string().nullable(),
	reminders: z.array(z.object({ itemId: z.string(), dueAt: z.string(), sentAt: z.string().nullable() })),
});

export class GetReminders extends OpenAPIRoute {
	schema = {
		tags: ["Reminders"],
		summary: "Read back this identity's stored reminder schedule (for troubleshooting)",
		responses: {
			"200": {
				description: "The stored schedule. The push endpoint is reported by host only.",
				content: { "application/json": { schema: ScheduleSnapshotSchema } },
			},
			"401": { description: "JWT missing or invalid", content: { "application/json": { schema: ErrorSchema } } },
		},
	};

	async handle(c: AppContext) {
		const auth = await authenticate(c);
		if ("response" in auth) return auth.response;

		const doResponse = await stubFor(c, auth.subject).fetch(new Request("https://do/reminders", { method: "GET" }));
		return jsonResponse(c, doResponse.status, await doResponse.json());
	}
}

export class DeleteReminders extends OpenAPIRoute {
	schema = {
		tags: ["Reminders"],
		summary: "Delete this identity's push endpoint and reminder schedule",
		responses: {
			"204": { description: "Deleted (or nothing was stored)" },
			"401": { description: "JWT missing or invalid", content: { "application/json": { schema: ErrorSchema } } },
		},
	};

	async handle(c: AppContext) {
		const auth = await authenticate(c);
		if ("response" in auth) return auth.response;

		const doResponse = await stubFor(c, auth.subject).fetch(new Request("https://do/reminders", { method: "DELETE" }));
		if (doResponse.status !== 204) {
			return jsonResponse(c, doResponse.status, await doResponse.json());
		}
		return c.body(null, 204);
	}
}
