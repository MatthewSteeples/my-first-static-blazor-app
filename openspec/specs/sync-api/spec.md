# sync-api Specification

## Purpose
The Cloudflare Worker in `weathered-base-bad8/` (Hono with chanfana OpenAPI). It authenticates browsers by their self-signed identity tokens and stores uploaded sync events in a SQLite-backed Durable Object per identity. It also serves the published Blazor client as static assets. The `/api/tasks` routes are unmodified template stubs that return sample data and are not part of the product.

## Requirements

### Requirement: Token signature
Protected endpoints SHALL accept an ES256 JWT whose public key is taken from the JWT header `jwk`, or failing that the `x-public-key-jwk` request header. They SHALL require `alg` equal to "ES256" and a valid ECDSA P-256 SHA-256 signature, in either raw (r||s) or DER form.

#### Scenario: Tampered signature
- **WHEN** a request carries a token whose signature has been altered
- **THEN** the endpoint responds 401

### Requirement: Token claims
A token SHALL be rejected unless `kid` and `sub` both equal the RFC 7638 thumbprint of the public key; `iat` and `exp` are numbers; `iat` is no more than 5 minutes in the future; `exp` is no more than 5 minutes in the past; and the lifetime (`exp - iat`) is at most 30 days.

#### Scenario: Key substitution
- **WHEN** the token's `sub` is not the thumbprint of the key in its header
- **THEN** the endpoint responds 401 with "JWT sub does not match public key"

#### Scenario: Overlong token
- **WHEN** a token's `exp` is more than 30 days after its `iat`
- **THEN** the endpoint responds 401

### Requirement: Sync check endpoint
`GET` and `POST /api/sync` SHALL take the token from the Bearer header or a `token` body field, and the key additionally from a `publicKeyJwk` body field. It SHALL respond 400 for an invalid body or when no key can be found, 401 with `valid: false` when the token is missing or fails verification, and 200 `{ "valid": true }` otherwise. It stores nothing.

#### Scenario: Valid token
- **WHEN** a correctly signed, unexpired token is posted
- **THEN** the response is 200 `{ "valid": true }`

### Requirement: Sync event endpoint
`POST /api/sync/event` SHALL require a Bearer token (401 if missing or invalid) and SHALL then validate the body: `eventId` and `itemId` UUIDs, `eventType` one of `Created`, `Updated`, `Deleted`, `timestamp` string and optional nullable `payload` string (400 if invalid). It SHALL forward the event to the Durable Object named by the token's `sub` and return that object's status and JSON.

#### Scenario: Unknown event type
- **WHEN** an authenticated request has `eventType` "Moved"
- **THEN** the response is 400 "Invalid sync event body"

### Requirement: Per-identity event store
Each identity SHALL have its own Durable Object holding a `sync_events` table (`event_id` primary key, `event_type`, `item_id`, `timestamp`, `payload`, `received_at`). Storing SHALL be idempotent by `event_id`: a duplicate SHALL NOT be inserted and SHALL return `{ "stored": false, "eventId": … }`, while a new event returns `stored: true`. The object SHALL reject non-POST requests with 405 and storage errors with 500.

#### Scenario: Retried upload
- **WHEN** the same event is posted twice
- **THEN** the first response has `stored: true`, the second `stored: false`, and one row exists

### Requirement: Inactive data deletion
Each Durable Object SHALL check weekly with an alarm and delete all of its storage when it has no events or its latest event was received more than 30 days ago.

#### Scenario: Abandoned identity
- **WHEN** an identity has not uploaded anything for over 30 days
- **THEN** its stored events are deleted at the next weekly check

### Requirement: Diagnostic endpoints
`GET /api/hello` SHALL return the text "hello world", and the Worker root SHALL serve the OpenAPI documentation. The client page at `/test` SHALL call `/api/hello` and let the user call `/api/sync` with a valid or deliberately tampered token, showing the status and response.

#### Scenario: Health check
- **WHEN** a client requests `GET /api/hello`
- **THEN** the response body is "hello world"
