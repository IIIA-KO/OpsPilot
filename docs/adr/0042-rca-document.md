# 0042. The RCA document is a separate text that people own

- **Status:** Accepted, 2026-12-29. Implemented in Phase 6B
- **Related:** API_SPECIFICATION.md §14.4; DATA_MODEL.md §5.7.4; AUTHENTICATION_DESIGN.md §11.2; D-70; ADR 0016

## Context

The AI result already contains an RCA draft. People have to correct it, and a team has to be able to say that it stands behind the text. The AI result itself must stay as the AI gave it, so that everyone can see what came from the AI and what from a person.

## Decision

- **One document per investigation, separate from the result.** It starts from one result, on the site the newest unless the person chooses another, and remembers which version that was. Later analyses do not change it, unless a person asks for a new draft.
- **Eight sections of plain text, in the order of a classic RCA:** problem statement, resources, root cause chain, systemic impact, actions, remediations, investigation, what is missing. The problem statement names no cause.
- **Complete on its own.** The draft contains its evidence as numbered blocks with source, time and content, so a client can read it without OpsPilot. It follows the structure of an official incident report: problem statement, chain of causes from the problem to the root cause, one-sentence root cause, impact, actions, remediations with their deployment order, dated investigation log. The rules are in AI_DESIGN §7.9.
- **A new draft replaces the whole text,** after a question on the site and with the revision the person has read. The audit log records it.
- **No active content.** Names such as `E5` in the text lead to the evidence on the site. There is no HTML and no Markdown rendering, so telemetry inside the text cannot become active content.
- **A revision number protects against lost work.** Saving and approving name the revision the person has read. If someone else saved in between, the API answers `409` and the page keeps the unsaved text.
- **Members edit the document of their own investigations; Owners and Admins edit every one and approve.** An edit removes the approval, because nobody has approved the new text.
- **Export is a Markdown file made in the browser.** Special characters are escaped. It contains no evidence names: the links are removed, and a name that a person or an older version wrote is replaced by the evidence while it still exists.
- **The audit log records who created, changed and approved it,** never the text.

## Alternatives considered

- **Edit the AI result.** Rejected: nobody could tell the AI's words from a person's.
- **One rich text field.** Rejected: it needs an editor and a sanitizer, and it makes the documents of a team less alike.
- **Keep every revision.** Rejected for now: the audit log says who changed the text and when. A history can be added later.
- **An export endpoint.** Rejected for now: the browser already has all the data.

## Consequences

- A document stays after its evidence is deleted. Its links then no longer lead anywhere, but its quotes stay. Redacted log excerpts therefore live longer than the evidence retention, and leave the company when somebody shares the file. The site says so next to the download.
- A new draft removes the text of the team for good, because there is no history.
