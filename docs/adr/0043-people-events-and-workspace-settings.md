# 0043. People join with an invitation link, and each workspace has its own settings

- **Status:** Proposed, 2026-12-29. Built after Phase 6B; the owner still confirms D-85 and D-86
- **Related:** API_SPECIFICATION.md §10.8, §11; AUTHENTICATION_DESIGN.md §6.2, §11.2, §11.3; D-34, D-35, D-63, D-84 to D-87; ADR 0041

## Context

Only commands on the server could add people, change roles or remove access. An Owner without access to the server could not run their own workspace. The audit events of D-63 were stored, but nobody could read them in the site.

Keycloak solves the same problem: a server that an operator hosts, with areas that their own administrators manage. OpsPilot takes over its structure and leaves out what a small team does not need.

## Decision

- **A workspace is what a realm is in Keycloak.** The menu names every area, a switcher changes the workspace, and Owners and Admins get the pages People, Events and Workspace settings.
- **An invitation link adds people.** An Owner or Admin enters an email address and a role and gets a link to pass on. OpsPilot sends no email, so it needs no mail server.
- **The link belongs to one address.** It works once and for 7 days. The code is stored only as a hash and shown once. It stands after the `#` of the link, so browsers do not send it to the server with the page request, and logs do not contain it.
- **It never makes an Owner.** An Owner can make a member an Owner afterwards.
- **An invitation ends with the right to invite.** Removing or demoting the inviter, disabling their account or resetting its password deletes their invitations. Removing a person also deletes an invitation for their address.
- **Admins do not touch Owners.** Only an Owner makes, changes or removes an Owner, and the last active Owner always stays.
- **Accounts stay with the operator.** An account can belong to several workspaces, so resetting a password or disabling an account is not a right of one workspace.

## Difference from the setup code

ADR 0041 lets only the Worker create the setup code, because that code hands over an empty server. An invitation is created by the API: the person who asks is signed in, has the permission, and can give away at most the role Admin in one workspace.

## Alternatives considered

- **An Owner sets the first password, like Keycloak's administrators.** Rejected: two people would know the password.
- **Invitations by email.** Rejected for now: every self-hosted installation would need a mail server.
- **Open registration with approval.** Rejected: it opens the server to strangers and needs one more page.

## Consequences

- OpsPilot does not check that the invited person owns the address. An Owner or Admin could create an account for the address of somebody else. The operator can reset or disable it.
- Whoever holds a valid code learns whether its address has an account already.
- Invitations that end because the operator disables the inviter or resets their password disappear without an event of the workspace, because those account events belong to no workspace.
- Workspaces are still created by the operator or by the first setup. Creating them in the site needs a role for the whole server, which does not exist.
- Exporting and importing the settings of a workspace, as Keycloak does with a realm, is left for later. Recommendation: an export without credentials.
