---
title: Write the RCA document
description: Turn an analysis into a root cause document that your team corrects, approves and shares.
---

An RCA (root cause analysis) document records what happened, why, and what you do about it. OpsPilot writes the first draft from an analysis. See [a finished one in the demo](/demo/workspaces/sample-shop/investigations/database-timeout/rca/).

## Create it

Open a completed investigation, choose **Write the RCA** and then **Create the draft**. The person who started the investigation can do this, and so can every owner and admin.

## The eight sections

| Section             | Content                                                                                          |
| ------------------- | ------------------------------------------------------------------------------------------------ |
| Problem statement   | Who is affected, what fails and what people see                                                  |
| Resources           | Links to tickets, dashboards and documents                                                       |
| Root cause analysis | The chain from the problem to the root cause. Each line ends with "because", except the last one |
| Systemic impact     | How far it reaches, and since when                                                               |
| Actions             | What was already done to limit the damage                                                        |
| Remediations        | The permanent fixes, in order                                                                    |
| Investigation       | What was found, with the evidence quoted                                                         |
| Open questions      | What is still unknown                                                                            |

OpsPilot does not know your tickets or what your team has done, so complete **Resources** and **Actions** yourself.

## Correct and approve

Choose **Edit** and change what is wrong. If two people edit at the same time, OpsPilot asks the second one what to do, and nothing gets lost silently.

An owner or admin approves the finished document. A later change removes the approval.

**Write again** replaces the whole text with a new draft from the analysis you choose. Your changes to the old text are lost.

## Share it

**Download** saves a Markdown file. It contains the quoted evidence, so people can read it without access to OpsPilot.

:::caution
The document quotes real logs and metrics. Read it once more before it leaves your company.
:::
