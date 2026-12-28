# 0019. The customer chooses the AI provider and agrees to the disclosure

- **Status:** Accepted, 2026-12-27. Implemented in Phase 5
- **Related:** AI_DESIGN.md §4; CONFIGURATION.md §9; SECURITY.md §9.0, §11; D-19, D-45; ADR 0023, 0040

## Context

The analysis sends evidence from the customer's systems to an AI model. Customers want to use their own key for a hosted model, or a model on their own server. The people who own the evidence must know that it leaves OpsPilot, and an address that receives evidence is a more attractive target than one that only returns metrics.

## Decision

- **Two adapters.** `OpenAICompatible` covers OpenAI, Gemini, Ollama, vLLM and similar servers through `BaseUrl`. `Anthropic` covers Claude. The operator selects one for the installation. There is no fallback to another provider.
- **No SDK.** Both adapters build JSON and share one guarded HTTP client with a timeout, a size limit and a concurrency limit.
- **Off until two people agree.** The operator sets the provider, and an Owner or Admin of each workspace switches the analysis on. Every change is audited. The switch is read again before every call to the model.
- **Without AI the evidence is kept.** The investigation then fails with a reason, and a retry analyzes the kept evidence.
- **Mistakes stop the Worker.** An unknown provider, a missing key or model, or a wrong address ends the start. No AI settings at all is a valid state.
- **A list of its own for private addresses.** `Security:AiEndpoints` works like `Security:IntegrationEndpoints` (ADR 0023), but neither applies to the other. Plain `http` is accepted only for an address on this list.

## Alternatives considered

- **One allowlist for integrations and AI.** Rejected: whoever allows a private Prometheus has not agreed that evidence may be sent into that network.
- **Provider and key per workspace.** Rejected for now: it needs encrypted keys, a settings page and address checks for every workspace. One provider per installation covers self-hosting.
- **The providers' SDKs.** Rejected: they bring their own HTTP handling, which would have to pass the same address, size and logging rules.

## Consequences

- A model on the same machine needs a name that is not `localhost`, for example `host.docker.internal`, and that name on the list.
- Models differ in how well they keep to the answer format. AI_EVALUATION.md lists the ones that were tested.
