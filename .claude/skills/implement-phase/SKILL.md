---
name: implement-phase
description: Implement one phase of docs/IMPLEMENTATION_PLAN.md end to end — plan, delegate, build, test, review, report — and stop. Run as /implement-phase <phase-number>.
argument-hint: <phase-number>
disable-model-invocation: true
---

# Implement Phase $ARGUMENTS

Implement Phase $ARGUMENTS of `docs/IMPLEMENTATION_PLAN.md`, and only that phase. You are the orchestrator: you plan, delegate, integrate and verify. Never start the next phase.

## 1. Read the phase
Read only the Phase $ARGUMENTS section of `docs/IMPLEMENTATION_PLAN.md`: goal, tasks, deliverables, acceptance criteria, out-of-scope list, dependencies on earlier phases.

## 2. Check dependencies and open decisions
- Confirm the earlier phases this one depends on are actually present in the repository (code and passing tests), not just planned.
- Search `docs/OPEN_DECISIONS.md` for entries that name this phase or its tasks. List them. For each **Open** entry that changes what you would build, stop and ask the user to decide before writing code, offering the recommendation in the entry. Do not choose for them.

## 3. Inspect the repository
`git status --short`, `git log -5 --oneline`, the solution/project layout, and the code and tests in the areas this phase touches. Preserve uncommitted work you did not create.

## 4. Identify the documentation
Name the exact documents and sections the phase needs (use the authority table in `CLAUDE.md`). Read those sections only.

## 5. Security sequencing check (D-18)
List the risks this phase introduces (user-configurable endpoints, stored credentials, new endpoints, workspace data, AI context, public exposure). Each control those risks need ships in this phase, even if `IMPLEMENTATION_PLAN.md` schedules it later. Add those controls to the plan and say so.

## 6. Plan
Write a short plan for the user: tasks, files or projects likely to change, tests per task, risks, the OPEN_DECISIONS entries assumed. Keep it to one screen.

## 7. Break into verifiable tasks
Each task produces an observable, testable result (see `AI_AGENT_GUIDE.md` §6.1). Order: domain → application → persistence → adapters → API → frontend → integration tests, unless dependencies require otherwise.

## 8. Delegate
- `backend-developer`, `frontend-developer`, `test-engineer` for implementation; give each the task, its acceptance criteria, the doc sections, and the files it owns.
- Run agents in parallel only when their files do not overlap. Never two agents on one file.
- Keep decisions in the main session. If an agent reports an open question, resolve it with the user, not inside the agent.

## 9. Implement incrementally
Integrate one task at a time. Review each agent's diff before accepting it.

## 10. Focused tests
After each task: build, then the tests for the changed projects. Fix failures before moving on.

## 11. Broader tests
After all tasks: full `dotnet build` and `dotnet test`, frontend lint/typecheck/test/build if the frontend changed, and any container or Compose checks the acceptance criteria name. If something cannot run (e.g. Docker unavailable), record it as not run.

## 12. Reviews
- `architect` when project references, boundaries, processes or contracts changed.
- `security-reviewer` when auth, workspace data, credentials, endpoints, telemetry, AI, logging, config, containers or CI changed.
- Both reviewers are read-only with no shell: pass them the changed file list and the relevant `git diff` hunks.
- Fix Confirmed defects, or report why one is deferred.

## 13. Final diff review
`git status --short`, `git diff --stat`, `git diff`. Look for unrelated changes, secrets, debug code, temp files, unexplained new dependencies, missing tests.

## 14. Documentation
Update a spec only where the implementation changed a contract or settled an open decision; mark the OPEN_DECISIONS entry Decided and add an ADR in `docs/adr/` for architectural decisions. No documentation for its own sake.

## 15. Report and stop
Use the format in `AI_AGENT_GUIDE.md` §18, plus:
- Acceptance criteria table: criterion → evidence (test, command output) → Pass / Fail / Not verified.
- OPEN_DECISIONS entries decided, assumed or still blocking.
- What the next phase needs from the user.

Do not commit. Do not start the next phase. Ask the user how to proceed.
