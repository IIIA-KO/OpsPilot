---
title: Read a result
description: What each part of an investigation means and how far you can trust it.
---

To follow along, open [a finished investigation in the demo](/demo/workspaces/sample-shop/investigations/database-timeout/).

## Start one

Open **Investigations** and choose **New**. The description matters most, because the AI looks for the cause of what you write there. Say what people see, since when, and what changed before it.

- The time range can be up to 24 hours. A short range around the start of the problem works best. Include a few normal minutes before it, so that the change is visible.
- Leave **Service** empty if you are not sure. The cause is often in another service than the symptom.
- Do not enter passwords or personal data.

## The steps

An investigation runs in the background, and you can leave the page. If a data source does not answer, OpsPilot tries again. If one source keeps failing, it continues with the others and shows the gap.

| Status    | Meaning                                                                |
| --------- | ---------------------------------------------------------------------- |
| Completed | The analysis is ready                                                  |
| Failed    | The page gives the reason. **Retry** continues after you have fixed it |
| Cancelled | A person stopped it                                                    |

A failed analysis does not lose the evidence.

## The analysis

- **Problem and result:** what you reported, the most likely cause, its confidence and the severity.
- **Cause chain:** from the problem to the deepest cause that the evidence shows. Each step is explained by the next one.
- **Impact:** what was affected and by how much.
- **Fixes:** proposals, and how to check that they worked. OpsPilot does not carry them out.
- **What is missing:** what the AI could not know, and where you could find it.
- **Other possible causes:** weaker explanations.
- **What the evidence shows:** the observations, separate from the conclusions.

## Check it

Numbers such as `E14` name a piece of evidence. Choose one to see the metric or log line, its source, its time and the query that found it. **Evidence** lists all of it.

Before you act on a cause, ask yourself:

- Does the evidence really say this, or only fit it?
- Did the cause start before the effect?
- Is something important listed under **What is missing**?

OpsPilot checks that every cited piece of evidence exists and belongs to this investigation. It also lowers a confidence that the evidence cannot carry. It cannot check whether the reasoning is right. That is your part.

## What the AI cannot see

OpsPilot collects at most 200 pieces of evidence, among them at most 100 log lines. On a busy system this is a small part. By default it reads only error lines, so a harmless-looking line such as "pool size changed to 5" is missed unless you [let the AI ask for more](/docs/ai-providers/#let-the-ai-ask-for-more).

## Analyze again

**Analyze again** uses the stored evidence with the provider you choose. The result becomes a new version next to the others, and you can choose the main one. The provider may charge for it again.

OpsPilot deletes evidence 90 days after an investigation ends. The analysis stays, but it cannot be repeated after that.
