---
title: Security and privacy
description: What OpsPilot stores, what leaves your network, and what you have to protect yourself.
---

## What leaves your network

- **To your data sources:** read requests to the Prometheus and Loki addresses you entered.
- **To your AI provider:** the text of the report and the masked evidence, only after an owner or admin has allowed this provider. With a model on your own machines, no evidence goes to an AI provider.
- **To us:** nothing. OpsPilot sends no usage data and does not look for updates.

## What it stores

Everything is in your own PostgreSQL database: accounts, settings, evidence, analyses, RCA documents and a list of events. Evidence is deleted after 90 days by default. The analyses and the RCA documents stay. Both can repeat log lines.

## How it protects your data

- **Read-only.** OpsPilot has no function that writes to Prometheus, Loki or your services. The AI cannot run commands, and nothing happens because of its answer.
- **Credentials.** The passwords and tokens of data sources and the AI keys are encrypted with AES-GCM. The key is a file outside the database. OpsPilot never shows them again and does not send them to the AI. The passwords of accounts are stored only as hashes.
- **Masking.** Passwords, tokens, cookies, private keys and the passwords in connection strings are masked before evidence is stored, and again before it is sent. The rules find common formats. They do not find every secret, and they do not look for personal data. You can [add your own](/docs/configuration/#add-your-own-masking-rules).
- **Addresses.** Private addresses are refused until the operator allows them. Redirects are not followed, and addresses such as `localhost` and the metadata service of a cloud are always refused.
- **Accounts.** Sessions are kept on the server and end after 12 hours by default. The server checks the role on every request.
- **AI answers.** Log lines can contain text that tries to give the AI instructions. OpsPilot marks evidence as data, checks the form of the answer and rejects references to evidence that does not exist. An AI can still be misled, so check a cause before you act on it.

## What you have to do

- Put OpsPilot behind HTTPS and keep it off the public internet if your team can reach it without that.
- Protect the server, `.env`, the `secrets` folder and the backups.
- Allow as few private addresses as possible, and look at **Events** from time to time.
- Give OpsPilot accounts that can only read your data sources.
- Decide which AI provider may see your logs, and read its rules about storing data.
- Install updates of OpsPilot, Docker and the server.

## Limits you should know

- There has been no outside security audit.
- There is no sign-in with a company account (SSO) and no second factor.
- The key files that protect sign-in cookies are stored unencrypted in a Docker volume, unless you set a [certificate](/docs/configuration/#settings-for-the-api). Whoever can read the volumes of the server can read them.

## If the encryption key or a backup leaks

1. Replace the passwords and tokens of your data sources and the AI keys at their source, so that the old ones stop working.
2. Create a new encryption key and start OpsPilot again. If you start it with `-f` options, use the same ones here:

   ```bash
   openssl rand -base64 32 > secrets/credential_encryption_key
   docker compose up -d --force-recreate api worker
   ```

3. Enter the new credentials in **Integrations** and **AI settings**. OpsPilot cannot read the old ones any more.
4. A backup also contains password hashes. Ask everybody to change their password.
