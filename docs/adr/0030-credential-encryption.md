# 0030. Encrypting integration credentials

- **Status:** Accepted, 2026-12-25. Implemented in Phase 3
- **Related:** SECURITY.md §8; OPEN_DECISIONS.md D-25; CONFIGURATION.md §14.3; also covers the planned ADR 0022 (authentication methods)

## Context

OpsPilot must store the token or password for a customer's Prometheus and Loki, and use it later. A hash is not enough, because the original value is needed. A stolen database backup must not reveal it.

## Decision

- Two methods: bearer token, and user name with password. An integration can also have none.
- Credentials are encrypted with AES-256-GCM (.NET `AesGcm`) and a new random nonce each time.
- The workspace ID, integration ID, key version and the server address (scheme, host, port) are part of the encryption. A ciphertext copied to another row cannot be decrypted. Neither can one whose server address was changed directly in the database.
- The key is 32 random bytes in base64, in `Security:CredentialEncryption:Key`. It never enters the database. In Docker Compose it is a secret file; the API reads files in `/run/secrets` as settings.
- Each row stores its key version. To change the key, set a new `Key` and `KeyVersion` and move the old key to `PreviousKeys:<version>`.
- Without a key the application starts, but it refuses to store credentials. There is no built-in key.
- The API never returns credentials, only `authenticationConfigured`.
- API keys of AI providers are encrypted in the same way (Phase 5.4), with the provider ID and a marker of their own, so that neither kind can be opened as the other. The API returns only `apiKeyConfigured`.

## Alternatives considered

- **ASP.NET Core Data Protection.** Rejected (D-25): it is made for short-lived data such as cookies and manages its keys itself.
- **The key in `.env`, passed as an environment variable.** Rejected: environment variables are visible in `docker inspect` and to child processes. Compose also cannot create a secret from a variable in a container with a read-only file system.

## Consequences

- Whoever loses the key loses the credentials: users must enter them again. Back up the key apart from the database.
- The container user must be able to read the key file. On the host, the folder `secrets` is closed to other users instead (`chmod 700`).
- Nothing re-encrypts old rows yet. A row moves to the new key when its credentials are entered again, so an old key can go only when no row uses its version.
