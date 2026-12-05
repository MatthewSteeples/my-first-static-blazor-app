import { describe, expect, test, vi } from "vitest";
import { classifyPushStatus, createVapidJwt, parseVapidKeys, sendPush, PUSH_TTL_SECONDS } from "./vapid";
import { decodeJwtJsonPart, verifyEs256JwtSignature } from "../auth/jwt";

async function generateKeys() {
	const pair = (await crypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"])) as CryptoKeyPair;
	const privateJwk = (await crypto.subtle.exportKey("jwk", pair.privateKey)) as JsonWebKey;
	const publicJwk = (await crypto.subtle.exportKey("jwk", pair.publicKey)) as JsonWebKey;
	return { keys: parseVapidKeys(JSON.stringify(privateJwk)), publicJwk };
}

const ENDPOINT = "https://fcm.googleapis.com/fcm/send/abc123";
const SUBJECT = "https://tracker.example";

describe("parseVapidKeys", () => {
	test("derives a 65-byte uncompressed public key", async () => {
		const { keys } = await generateKeys();
		const raw = Uint8Array.from(atob(keys.publicKey.replace(/-/g, "+").replace(/_/g, "/") + "="), (c) => c.charCodeAt(0));

		expect(raw.length).toBe(65);
		expect(raw[0]).toBe(0x04);
	});

	test("rejects a missing or public-only key", async () => {
		const { publicJwk } = await generateKeys();

		expect(() => parseVapidKeys(undefined)).toThrow();
		expect(() => parseVapidKeys(JSON.stringify(publicJwk))).toThrow();
	});
});

describe("createVapidJwt", () => {
	test("is a valid ES256 JWT for the push service origin", async () => {
		const { keys, publicJwk } = await generateKeys();

		const jwt = await createVapidJwt("https://fcm.googleapis.com", SUBJECT, keys, 1_700_000_000);

		expect(await verifyEs256JwtSignature(jwt, publicJwk)).toBe(true);
		const [header, payload] = jwt.split(".");
		expect(decodeJwtJsonPart(header!, "header")).toEqual({ typ: "JWT", alg: "ES256" });
		expect(decodeJwtJsonPart(payload!, "payload")).toEqual({
			aud: "https://fcm.googleapis.com",
			exp: 1_700_000_000 + 12 * 60 * 60,
			sub: SUBJECT,
		});
	});
});

describe("classifyPushStatus", () => {
	test.each([
		[201, "sent"],
		[200, "sent"],
		[404, "gone"],
		[410, "gone"],
		[429, "retry"],
		[500, "retry"],
		[503, "retry"],
		[400, "failed"],
		[403, "failed"],
	])("%i → %s", (status, outcome) => {
		expect(classifyPushStatus(status)).toBe(outcome);
	});
});

describe("sendPush", () => {
	test("posts an empty body with TTL, high urgency and a vapid header", async () => {
		const { keys } = await generateKeys();
		const fetchFn = vi.fn(async (..._args: Parameters<typeof fetch>) => new Response(null, { status: 201 }));

		const outcome = await sendPush(ENDPOINT, SUBJECT, keys, fetchFn as unknown as typeof fetch);

		expect(outcome).toBe("sent");
		const [url, init] = fetchFn.mock.calls[0]!;
		expect(url).toBe(ENDPOINT);
		const headers = init!.headers as Record<string, string>;
		expect(init!.method).toBe("POST");
		expect(init!.body).toBeUndefined();
		expect(headers.TTL).toBe(String(PUSH_TTL_SECONDS));
		expect(headers.Urgency).toBe("high");
		expect(headers.Authorization).toMatch(new RegExp(`^vapid t=[\\w-]+\\.[\\w-]+\\.[\\w-]+, k=${keys.publicKey}$`));
	});

	test.each([
		[410, "gone"],
		[404, "gone"],
		[429, "retry"],
		[502, "retry"],
	])("status %i → %s", async (status, outcome) => {
		const { keys } = await generateKeys();
		const fetchFn = async () => new Response(null, { status });

		expect(await sendPush(ENDPOINT, SUBJECT, keys, fetchFn as unknown as typeof fetch)).toBe(outcome);
	});

	test("network failure → retry", async () => {
		const { keys } = await generateKeys();
		const fetchFn = async () => {
			throw new TypeError("network");
		};

		expect(await sendPush(ENDPOINT, SUBJECT, keys, fetchFn as unknown as typeof fetch)).toBe("retry");
	});
});
