---
paths:
  - "frontend/**"
---

# Frontend (React + TypeScript)

Sources: `docs/FRONTEND_DESIGN.md` (structure), `API_SPECIFICATION.md` (contracts), `AUTHENTICATION_DESIGN.md` §8. Contract mismatches between these are listed in `OPEN_DECISIONS.md` (D-26, D-32, D-36); do not invent fields the API does not define.

- Stack: React, TypeScript `strict`, Vite, React Router, TanStack Query, React Hook Form + Zod. No Redux or Zustand. Styling: Tailwind CSS with the tokens in `src/styles/index.css`, Base UI for dialogs and switches (FE §21). Ask before adding another component library.
- All HTTP goes through one shared client in the shared API layer, same-origin with `credentials: "include"`. Feature code calls typed API functions, never `fetch` directly.
- Query keys include workspace and resource IDs. Clear the query cache on logout and on workspace switch.
- Handle every state of async data: loading, running, completed, failed, cancelled, empty, and partial collection. Never render a failure as an empty success.
- Poll investigation status only while it is active (FE §8.5).
- Keep list filters in the URL.
- Security: no tokens or credentials in localStorage, sessionStorage or code; `VITE_*` values are public. Route guards are UX only; the backend enforces authorization. Render telemetry and AI text as plain text (no `dangerouslySetInnerHTML`).
- Client validation is for usability; the server remains authoritative. Never trust IDs or permissions held in client state.
- Tests: Vitest + React Testing Library for components (`src/test/fakeApi.ts` answers the requests; its answers must match the real API); Playwright for end-to-end with `e2e/run.sh`. Test behaviour, not implementation details.
