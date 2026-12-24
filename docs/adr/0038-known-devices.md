# 0038. Known browsers can sign in while an account is locked

- **Status:** Accepted, 2026-12-24
- **Related:** ADR 0028; AUTHENTICATION_DESIGN.md §15.2; DATA_MODEL.md §5.10; CONFIGURATION.md §7.1

## Context

Five wrong passwords lock an account for 15 minutes. That stops password guessing, but anyone who knows an email address can send five wrong passwords every 15 minutes and keep its owner out. AUTHENTICATION_DESIGN.md §15.2 asks us to avoid that.

## Decision

- A successful sign-in gives the browser a second cookie with a random device key. The database stores only the key's hash, the account and an expiry, 90 days later by default.
- When a sign-in carries a valid device key of the same account, the account lock does not apply to it. The password is still required.
- Each device has its own limit of wrong passwords, equal to the account's. A correct password resets it. Once it is used up, the browser is treated like an unknown one.
- Signing in from a known device leaves the account's lock and its count alone. Otherwise every sign-in by the owner would give the guesser new attempts.
- Every sign-in replaces the browser's key. A password reset and disabling the account delete all devices; a password change deletes all but the current one. Signing out keeps the cookie, because signing in again is what it is for.
- The answer to a failed sign-in is the same in every case.

## Alternatives considered

- **Lock per account and client address.** Rejected: an attacker with many addresses gets new attempts from each one.
- **Slow sign-in down instead of locking.** Rejected: the owner has to wait too.
- **CAPTCHA or an emailed unlock link.** Rejected for now: a self-hosted installation may have no internet access and no mail server.
- **A signed cookie without a table.** Rejected: it could not be revoked, and its wrong passwords could not be counted.

## Consequences

- **A browser that has never signed in is still blocked during an attack.** So is one whose cookies were cleared. An operator can lift the lock with `reset-password`, but the attacker can cause it again; the lasting answer is to block the attacker's address at the proxy.
- A stolen device cookie gives its thief a few password attempts that ignore the lock, never access.
- A browser remembers one account. Signing in to a second account replaces the first one's device key.
