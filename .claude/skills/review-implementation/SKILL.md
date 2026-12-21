---
name: review-implementation
description: Review OpsPilot changes (working tree, a phase, or named files) against the phase acceptance criteria and the project's engineering, testing and security standards, and produce actionable findings. Use after implementing a task or phase, or when asked to review code. Takes an optional phase number or paths.
argument-hint: "[phase-number | paths]"
---

# Review implementation: $ARGUMENTS

Review the changes, not the whole repository. Read-only: report findings; do not fix them unless the user asks.

1. **Scope.** If a phase number is given, take its acceptance criteria from `docs/IMPLEMENTATION_PLAN.md`. Determine changed files with `git status --short` and `git diff --stat` (or use the given paths). If there is nothing to compare against (no commits), review the files in scope as they are and say so.
2. **Standards.** Load only what applies: `.claude/rules/*` for the touched paths, and the relevant spec sections from the authority table in `CLAUDE.md`. Check `docs/OPEN_DECISIONS.md` for entries the change touches.
3. **Acceptance.** For each criterion, find evidence: a test, a command result you ran, or code you traced. Run the focused build and tests if they have not been run in this session.
4. **Engineering checks.** Correctness and failure paths; cancellation, timeouts and limits on external calls; transactions not spanning network calls; idempotent job handling; API contract and Problem Details; logging without secrets; scope creep (code beyond the task).
5. **Tests.** Missing behaviours, edge cases and security regressions (`.claude/rules/testing.md`). Weakened or deleted assertions.
6. **Specialist reviews.** Delegate to `security-reviewer` when security-relevant paths changed and to `architect` when boundaries or project references changed. They have no shell: pass them the changed file list and the relevant diff hunks. Merge their findings, removing duplicates.

## Output
```
## Verdict
<Ready | Ready after fixes | Not ready> — one sentence.

## Acceptance criteria
| Criterion | Evidence | Pass / Fail / Not verified |

## Findings
### Confirmed defects
- <title> — <path:line> — <why, with doc §> — <fix>
### Potential risks
- ...
### Missing tests
- ...
### Documentation inconsistencies
- <doc § vs code, or OPEN_DECISIONS ID>
### Optional improvements
- ...

## Commands run
<command → result>
```
Every finding needs a location and a concrete fix. Do not pad sections; write "None" when empty.
