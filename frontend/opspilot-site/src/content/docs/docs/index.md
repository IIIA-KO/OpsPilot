---
title: What OpsPilot is
description: What OpsPilot does during an incident, what it needs, and what it never does.
---

OpsPilot helps a team find the cause of an incident. You describe what is going wrong and choose a time range. OpsPilot reads the metrics and logs of that time from your Prometheus and Loki, and an AI model that you choose explains the likely cause.

Every cause in the explanation names the metrics or log lines it rests on, so you can check it.

## What happens in an investigation

1. **You report the problem.** A title, what people see, and when.
2. **OpsPilot collects evidence.** Request rates, server errors, response times and error logs, within fixed limits. Secrets that it recognizes are masked before anything is stored.
3. **The AI writes an analysis.** Likely causes with a confidence, the effect, proposed fixes and what is still unknown. OpsPilot rejects an analysis that cites evidence which does not exist.
4. **Your team writes the RCA document.** OpsPilot turns the analysis into a first draft. People correct it and approve it.

## What you need

- A computer or server with Docker.
- Prometheus, Loki, or both. OpsPilot comes with sample data if you only want to try it.
- For the analysis: a key for Anthropic, OpenAI or Google Gemini, or a model that you run yourself. Without one, OpsPilot still collects the evidence.

You run OpsPilot yourself. There is no OpsPilot account and no OpsPilot cloud.

## OpsPilot is in beta

OpsPilot is at an early stage. You can use it, but expect rough edges:

- Settings, the API and the look of the pages can still change with an update.
- It has been tested with sample data, but not yet with the systems of real teams.
- There are no numbered releases yet.

Try it next to the tools that you use today, not instead of them. [Make a backup](/docs/backup/) before every update.

## What it does not do

- **It does not change your systems.** It only reads from Prometheus and Loki. The AI cannot run commands.
- **It does not prove a cause.** An analysis is a well-founded suggestion. It can be wrong, and it says how confident it is.
- **It does not watch your systems.** It has no alerts. A person starts every investigation.
- **It does not read your code, traces or deployments.** It knows what is in your metrics and logs, and what you write in the report.

## Where to go next

**[Choose how to run it](/docs/choose/)** compares the demo in your browser, an installation on your computer and one on a server.
