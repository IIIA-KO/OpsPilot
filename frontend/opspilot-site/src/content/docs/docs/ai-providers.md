---
title: Choose an AI
description: Connect Anthropic, OpenAI, Google Gemini or your own model, and decide what it may receive.
---

The AI writes the analysis. You bring your own key or your own model, and you pay your provider directly. OpsPilot sends nothing to an AI until an owner or admin has agreed to it.

## Connect a provider

Owners and admins do this in OpsPilot:

1. Open **AI settings** and choose **Add provider**.
2. Choose the **Service** and enter the **Model** exactly as your provider writes it, for example `claude-sonnet-5-6`.
3. Paste the **API key**. OpsPilot stores it encrypted and never shows it again.
4. Choose **Save and test**. The test sends a very short request without any of your data.
5. Choose **Allow evidence…** and read what will be sent and where. Confirm with **Allow evidence**.
6. Choose **Use for the analysis**.

You can add several providers and switch between them. You can also analyze the same evidence again with another provider and compare the results.

## Which model

A stronger model finds more and explains better. It also costs more and takes longer.

| Model                   | What we saw                                                                            |
| ----------------------- | -------------------------------------------------------------------------------------- |
| `claude-sonnet-5-6`     | Wrote all recordings in the demo                                                       |
| `claude-haiku-5-5`      | Careful reports. Its first answer often needed a correction, which costs a second call |
| `gemini-3.5-flash-lite` | Fast, with short reports. Sometimes too confident                                      |
| `gemma4:e4b` on Ollama  | Enough to try OpsPilot. Sometimes states a guess as a fact                             |

Our structured tests of the last three used an earlier version of the instructions for the AI. We have not tested the models of OpenAI yet.

As an example of the size: one analysis in the demo used about 28,600 input tokens and 10,200 output tokens, and took 67 seconds. Your provider's price list tells you what that costs.

## What is sent

- What you wrote in the report: title, description and effect.
- The collected metrics and log lines, up to the limit of the provider.

Before anything is sent, OpsPilot masks secrets that it recognizes, such as passwords, tokens and the passwords in connection strings. **It cannot recognize every secret or personal data.** Look at a few of your own log lines before you allow a provider outside your company. You can [add your own masking rules](/docs/configuration/#add-your-own-masking-rules).

The tab **Sent to the AI** of an investigation shows the exact text.

## Let the AI ask for more

With **Let the AI ask for more evidence**, the AI may request a few more metrics or logs before it writes. It can choose only from a fixed list, OpsPilot checks every request, and OpsPilot does the reading. This is off by default. It costs up to two more calls and also sends log lines that are not errors.

## Your own model

Any server with an OpenAI-compatible API works, for example Ollama. This keeps the evidence on your own machines.

1. Start Ollama with a large enough context. Otherwise it cuts the evidence without an error:

   ```bash
   OLLAMA_CONTEXT_LENGTH=64000 ollama serve
   ```

2. Allow the address in `.env`, and give a slow computer more time:

   ```bash
   Security__AiEndpoints__AllowedHosts__0=host.docker.internal
   AiLimits__MaximumTimeoutSeconds=600
   BackgroundJobs__AnalysisTimeLimitSeconds=1800
   ```

3. Run the command that you start OpsPilot with again.

4. Add a provider with the service **Your own model server** and the base URL `http://host.docker.internal:11434/v1`. Set its timeout to 600 seconds.

On Linux, Ollama must also listen on the address of the Docker network, which `OLLAMA_HOST` sets, often to `172.17.0.1`. Do not use `0.0.0.0` unless a firewall blocks the port from outside, because Ollama has no sign-in.

Allowing a host opens all its ports to the owners and admins of every workspace. Name only a host for which that is acceptable.

## Stop sending

**Stop sending evidence** on the page of a provider ends the permission at once. Changing its address ends it too. Data that was already sent cannot be taken back.
