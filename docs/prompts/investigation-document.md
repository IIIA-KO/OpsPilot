# RCA [DATE]: [TICKET-ID] [Brief Title]

## Problem Statement

[Who is affected] [what failed or misbehaved] [observable symptom: error message, stuck
state, incorrect data]. [Scope: how many instances, over what timeframe.]

## Resources

- [TICKET-ID] (Jira)
- [INCIDENT-ID] (ServiceNow)
- [Runbook / design doc / related incident]

## RCA

**Trigger:**

- [Date] - [initial event] (evidence: [citation])

**Chain of Events:**

- [Date] - [system action or state change] (evidence: [citation])
- [Date] - [next event] (evidence: [citation])
- ...8-12 bullets maximum, facts only

**Root Cause:**

[Component] fails to [behavior] because [mechanism] under [condition], persisting due to
[missing guard/validation].

## Systemic Impact

*(Delete this section if the issue is a single isolated occurrence.)*

- Scope: [N instances] ([X% of total])
- Affected paths/systems: [list]
- Timeline: [started] / [discovered] / [ongoing rate]
- Pattern evidence: [query + result proving the pattern]

## Actions

*(Immediate containment. Temporary by definition.)*

- [Date] - [manual fix or workaround] (by: [person/team], outcome: [result])

## Remediations

*(Permanent fixes preventing recurrence.)*

**Code Fixes:**

- [TICKET-ID]: [one-line description]
  ```[language]
  [3-5 lines showing the fix]
  ```

**Database Changes:**

- [TICKET-ID]: [one-line description]
  ```sql
  [query or DDL]
  ```

**Triggers/Guards:**

- [TICKET-ID]: [one-line description]

**Deployment Sequence:**

1. [Step - what and why]
2. [Step - what and why]
3. [Monitoring period and success criteria]

## Investigation

*(Reverse chronological. Newest entry goes at the TOP of this section.)*

### [MOST RECENT DATE]

[What was investigated, in impersonal narrative form.]

Query to [purpose]:

```sql
[actual query]
```
Result: [count or findings]

[What this proves.]

Checked [file path] lines [X-Y]. Finding: [what the code does or fails to do].

Hypothesis: [statement, explicitly unproven]
Need to verify: [evidence that would confirm or disprove it]

### [EARLIER DATE]

[Earlier findings.]
