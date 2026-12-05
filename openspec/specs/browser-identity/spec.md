# browser-identity Specification

## Purpose
An anonymous, per-browser cryptographic identity used instead of a user account. Its keypair signs the tokens that authenticate the optional sync API. Implemented in `Client/Services/BrowserIdentityService.cs`, `Shared/BrowserIdentity.cs` and `Client/wwwroot/js/crypto.js`.

## Requirements

### Requirement: Identity created at startup
On app startup the system SHALL load the browser identity from localStorage key `BrowserIdentity`, or create and store one if it is missing or cannot be deserialised. An identity SHALL have a random GUID `Id`, a UTC `CreatedAt`, `Algorithm` "ECDSA", `Curve` "P-256", and a public and private key.

#### Scenario: First launch
- **WHEN** the app starts with no stored identity
- **THEN** a new identity is created and saved before the UI runs

#### Scenario: Corrupt stored identity
- **WHEN** the stored identity cannot be deserialised
- **THEN** a new identity is created and replaces it

### Requirement: Key generation
The system SHALL generate an extractable ECDSA P-256 keypair with WebCrypto and store each key as a JWK JSON string. When WebCrypto is unavailable or fails, it SHALL fall back to placeholder keys `pub_{guid}` and `priv_{guid}`; such an identity cannot sign sync tokens.

#### Scenario: WebCrypto unavailable
- **WHEN** `crypto.subtle` is not available
- **THEN** the identity is created with placeholder keys and sync token creation returns nothing

### Requirement: Updating keys
The system SHALL allow the keypair to be replaced (used by import) while keeping the identity's `Id` and `CreatedAt`.

#### Scenario: Keys replaced by import
- **WHEN** an import replaces the keys
- **THEN** the identity Id shown in Settings is unchanged

### Requirement: Identity shown in Settings
The Settings page SHALL show the identity Id, creation time (UTC), algorithm and curve, and the public key truncated with the full value in a tooltip, and SHALL note that the identity is included in exports.

#### Scenario: Viewing the identity
- **WHEN** the user opens Settings
- **THEN** the Browser Identity card shows the identity details
