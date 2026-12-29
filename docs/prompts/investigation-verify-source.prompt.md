---
description: 'Check repo code, config or a stored procedure against the deployed version.'
argument-hint: 'File path, SP name, or config key'
agent: agent
tools: ['edit', 'search']
---

**Use when** a finding rests on something read from the repository, before that finding is
allowed into the RCA chain. Source control drift is assumed until disproven.

Target: `${input:target}`

1. Find it in the workspace and quote the exact lines the investigation depends on.
2. Give the command that retrieves the deployed version — do not run it:
   - stored procedure: `SELECT OBJECT_DEFINITION(OBJECT_ID('schema.proc_name'));`
   - service or assembly: the version endpoint, build number or release tag to compare
   - config: the environment-specific source that actually wins at runtime
3. Wait to paste it back. Compare behaviour, not formatting.
4. Record the outcome in today's Investigation entry:
   - identical → `Verified <artifact> matches deployed version as of <date>.`
   - different → both versions, which one the environment runs, and which earlier findings
     in the document are now invalid, named explicitly.

If the deployed version cannot be retrieved, downgrade every finding that depends on this
artifact to `Hypothesis:` and list which ones you changed.
