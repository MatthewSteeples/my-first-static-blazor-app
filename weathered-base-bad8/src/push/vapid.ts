// Payload-less Web Push with VAPID (RFC 8292), using WebCrypto only.
// No body is sent, so no RFC 8291 payload encryption is needed: the service worker builds the text on the device.

import { base64UrlToUint8Array, uint8ArrayToBase64Url } from "../auth/jwt";

export const PUSH_TTL_SECONDS = 3600;
const JWT_LIFETIME_SECONDS = 12 * 60 * 60;

export type PushOutcome =
	/** Accepted by the push service. */
	| "sent"
	/** 404/410: the subscription no longer exists. */
	| "gone"
	/** 429, 5xx or network failure: worth retrying. */
	| "retry"
	/** Any other rejection: give up on this push but keep the subscription. */
	| "failed";

export interface VapidKeys {
	/** EC P-256 private key as a JWK (with d, x and y). */
	privateJwk: JsonWebKey;
	/** Raw uncompressed public key (0x04 || x || y), base64url. */
	publicKey: string;
}

/** Parses the VAPID_PRIVATE_KEY secret (a JWK JSON string) and derives the public key from its x/y. */
export function parseVapidKeys(privateKeyJwkJson: string | undefined): VapidKeys {
	if (!privateKeyJwkJson) throw new Error("VAPID_PRIVATE_KEY is not configured");

	const jwk = JSON.parse(privateKeyJwkJson) as JsonWebKey;
	if (jwk.kty !== "EC" || jwk.crv !== "P-256" || !jwk.d || !jwk.x || !jwk.y) {
		throw new Error("VAPID_PRIVATE_KEY must be an EC P-256 private JWK with d, x and y");
	}

	const x = base64UrlToUint8Array(jwk.x);
	const y = base64UrlToUint8Array(jwk.y);
	const raw = new Uint8Array(65);
	raw[0] = 0x04;
	raw.set(x, 1);
	raw.set(y, 33);

	return {
		privateJwk: { kty: "EC", crv: "P-256", d: jwk.d, x: jwk.x, y: jwk.y },
		publicKey: uint8ArrayToBase64Url(raw),
	};
}

function encodeJson(value: unknown): string {
	return uint8ArrayToBase64Url(new TextEncoder().encode(JSON.stringify(value)));
}

/** Builds the ES256 VAPID JWT for one push service origin. */
export async function createVapidJwt(audience: string, subject: string, keys: VapidKeys, nowSeconds = Math.floor(Date.now() / 1000)): Promise<string> {
	const header = encodeJson({ typ: "JWT", alg: "ES256" });
	const payload = encodeJson({ aud: audience, exp: nowSeconds + JWT_LIFETIME_SECONDS, sub: subject });
	const signingInput = `${header}.${payload}`;

	const key = await crypto.subtle.importKey("jwk", keys.privateJwk, { name: "ECDSA", namedCurve: "P-256" }, false, ["sign"]);
	// WebCrypto returns the raw r||s (IEEE P1363) form JWS expects.
	const signature = new Uint8Array(await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, key, new TextEncoder().encode(signingInput)));

	return `${signingInput}.${uint8ArrayToBase64Url(signature)}`;
}

export function classifyPushStatus(status: number): PushOutcome {
	if (status >= 200 && status < 300) return "sent";
	if (status === 404 || status === 410) return "gone";
	if (status === 429 || status >= 500) return "retry";
	return "failed";
}

/** Sends one push with no body. `subject` must be an https: or mailto: URL identifying the sender. */
export async function sendPush(
	endpoint: string,
	subject: string,
	keys: VapidKeys,
	fetchFn: typeof fetch = fetch,
): Promise<PushOutcome> {
	const audience = new URL(endpoint).origin;
	const jwt = await createVapidJwt(audience, subject, keys);

	try {
		const response = await fetchFn(endpoint, {
			method: "POST",
			headers: {
				TTL: String(PUSH_TTL_SECONDS),
				Urgency: "high",
				"Content-Length": "0",
				Authorization: `vapid t=${jwt}, k=${keys.publicKey}`,
			},
		});
		return classifyPushStatus(response.status);
	} catch {
		return "retry";
	}
}
