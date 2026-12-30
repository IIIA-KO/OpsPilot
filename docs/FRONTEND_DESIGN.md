
# Frontend Design

## 1. Purpose

This document defines the frontend architecture and implementation guidelines for OpsPilot.

The frontend provides the user interface for:

- Authentication.
- Workspace management.
- Observability integration configuration.
- Investigation creation and monitoring.
- Evidence inspection.
- AI-generated investigation results.
- Investigation history.
- Application settings.

The frontend must remain maintainable, responsive, and independent of backend implementation details.

This document complements:

- `PROJECT_SPEC.md`
- `ARCHITECTURE.md`
- `API_SPECIFICATION.md`
- `AUTHENTICATION_DESIGN.md`
- `DATA_MODEL.md`
- `SECURITY.md`
- `CONFIGURATION.md`
- `DEVELOPMENT_GUIDE.md`
- `TESTING.md`

## 2. Design Principles

### 2.1 Feature-oriented organization

Organize the frontend around application features rather than creating one large collection of unrelated components.

### 2.2 Separation of concerns

Keep UI components, API communication, application state, and domain-specific presentation logic separate.

### 2.3 Backend as the source of truth

The backend owns business rules, authorization, validation, and persistent application state.

The frontend may perform client-side validation for usability, but must never replace server-side enforcement.

### 2.4 Explicit asynchronous states

Every asynchronous operation should communicate its state to the user.

Loading, success, empty, partial, and error states must be handled deliberately.

### 2.5 Simplicity

Prefer React's built-in capabilities and a small set of established libraries.

Do not introduce abstractions or state management infrastructure without a concrete requirement.

### 2.6 Accessibility

Interactive elements should be keyboard-accessible and provide appropriate labels, focus states, and semantic structure.

### 2.7 Responsive design

The interface should work on desktop and tablet-sized screens.

The primary target is desktop usage because investigation workflows involve substantial technical information.

## 3. Technology Stack

Recommended frontend stack:

| Area | Technology |
|---|---|
| Framework | React |
| Language | TypeScript |
| Build tool | Vite |
| Routing | React Router |
| Server state | TanStack Query |
| Forms | React Hook Form |
| Schema validation | Zod |
| HTTP communication | Fetch API or a small shared HTTP client |
| Styling | Tailwind CSS with the tokens of `src/styles/index.css`; Base UI for dialogs and switches |
| Unit testing | Vitest |
| Component testing | React Testing Library |
| End-to-end testing | Playwright |

These are proposed implementation choices. Dependencies should be introduced deliberately and kept consistent across the repository.

### 3.1 Dependency principles

- Use React for UI composition.
- Use TypeScript strict mode.
- Use React Router for application navigation.
- Use TanStack Query for server-state management.
- Use React Hook Form for complex forms.
- Use Zod when runtime schema validation provides meaningful value.
- Avoid adding a global state library unless a real requirement emerges.

Do not use TanStack Query as a replacement for all frontend state.

Do not store server-owned data in multiple competing state systems.

## 4. Application Architecture

The frontend should follow a feature-oriented architecture.

Each feature owns its UI, hooks, API functions, and feature-specific types where practical.

Shared functionality belongs in dedicated shared modules.

### 4.1 Proposed directory structure

```text
frontend/opspilot-web/
├── e2e/                 browser tests with their own containers (run.sh)
├── public/
└── src/
    ├── app/             App, router, query client, session guard, layouts, general pages
    ├── features/
    │   ├── auth/        sign-in, first setup, invitations, your settings
    │   ├── workspaces/  current workspace, selection, role guard, people, events, settings
    │   ├── dashboard/   workspace overview
    │   ├── integrations/
    │   └── ai/          AI providers and analysis settings
    ├── shared/
    │   ├── api/         HTTP client, errors, query keys
    │   ├── components/
    │   └── theme/
    ├── styles/
    └── test/            helpers of the component tests
```

A feature keeps its pages, API functions, hooks and tests in one flat folder. `shared` imports no feature. Only `dashboard` may combine other features; `workspaces` and `auth` import none that build on them.

Create feature folders as their functionality is implemented.

## 5. Application Composition

### 5.1 Root application

`main.tsx` should initialize the React application and register the root providers.

Conceptually:

```tsx
import React from "react";
import ReactDOM from "react-dom/client";
import { App } from "./app/App";
import { AppProviders } from "./app/providers/AppProviders";

ReactDOM.createRoot(
  document.getElementById("root")!
).render(
  <React.StrictMode>
    <AppProviders>
      <App />
    </AppProviders>
  </React.StrictMode>
);
```

The example illustrates the composition approach. Actual imports and provider structure should follow the implemented project.

### 5.2 Global providers

Keep root providers limited to application-wide concerns.

Potential providers:

- React Query.
- Authentication context.
- Router.
- Theme provider, if required.

Do not place every feature-specific context at the application root.

### 5.3 Error boundaries

Use error boundaries to prevent unexpected rendering errors from crashing the entire application.

Provide a meaningful fallback UI.

Report unexpected errors through the application's approved diagnostics mechanism without exposing sensitive data.

## 6. Routing and Navigation

Use React Router.

Routes should reflect the main application areas.

### 6.1 Proposed route structure

| Route | Page | Authentication |
|---|---|---|
| `/login` | Login | Anonymous |
| `/setup` | Create the first owner with a setup code | Anonymous, until a workspace exists |
| `/invite#CODE` | Accept an invitation, with a new or an existing account | Anonymous |
| `/` | Leads to the only workspace, or to the selection | Required |
| `/workspaces` | Workspace selection | Required |
| `/workspaces/:workspaceId` | Workspace overview | Required |
| `/workspaces/:workspaceId/demo` | Incidents of the public demo (§11.10) | Required, only in demo mode |
| `/workspaces/:workspaceId/investigations` | Investigation list | Required |
| `/workspaces/:workspaceId/investigations/new` | Create investigation | Required |
| `/workspaces/:workspaceId/investigations/:investigationId` | Live progress, then the analysis | Required |
| `…/:investigationId/evidence` | All evidence and the queries behind it | Required |
| `…/:investigationId/rca` | RCA document | Required |
| `…/:investigationId/ai` | What was sent to the AI and what it asked for | Required |
| `/workspaces/:workspaceId/integrations` | Integration list | Required |
| `/workspaces/:workspaceId/integrations/new` | Add integration | Owner or Admin |
| `/workspaces/:workspaceId/integrations/:integrationId` | Integration details | Owner or Admin |
| `/workspaces/:workspaceId/ai-settings/analysis` | What the AI may do | Required |
| `/workspaces/:workspaceId/ai-settings/providers/new` | Add an AI provider | Owner or Admin |
| `/workspaces/:workspaceId/ai-settings/providers/:providerId` | AI provider details | Owner or Admin |
| `/workspaces/:workspaceId/people` | Members, roles and invitations | Owner or Admin |
| `/workspaces/:workspaceId/events` | What happened in the workspace | Owner or Admin |
| `/workspaces/:workspaceId/settings` | Name and details of the workspace | Owner or Admin |
| `/settings` | User settings | Required |

The chosen result version and evidence item are in the address (`?version=`, `?evidence=`), so a link shows someone else the same thing. The filters of the events and of the evidence (`?kind=`, `?service=`, `?source=`, `?used=`) are in the address too. The invitation page removes the code from the address at once and keeps it only in memory. There is no registration page: registration is off by default (AUTHENTICATION_DESIGN §6.2).

Routes may be added or adjusted as the product evolves.

### 6.2 Protected routes

Protected routes should require an authenticated application state.

If the user is anonymous, redirect to the login page.

If authentication is still initializing, display an appropriate loading state rather than briefly rendering protected content.

Route protection is a UX mechanism only. The API remains responsible for authorization.

### 6.3 Workspace context

Workspace-specific routes should establish the active workspace context.

The frontend may use the workspace ID from the route to request data.

The backend must independently verify membership and permissions.

Never treat a workspace ID supplied by the frontend as proof of access.

### 6.4 Navigation structure

The main menu is on the left (ADR 0043):

- From 1360 px on it shows icons with names, on smaller screens icons with tooltips, and on a phone it opens from a button.
- The workspace is at the top. With access to several workspaces it is a switcher.
- Overview and Investigations come first, then the configuration: Integrations, AI settings, People, Events and Workspace settings. Members and Viewers do not see the last three.
- Theme, your settings and sign-out are at the bottom.

Avoid excessive navigation nesting.

The user should be able to move between investigations, integrations, and workspace settings without losing context unnecessarily.

## 7. API Communication

The frontend communicates with the backend through the REST API defined in `API_SPECIFICATION.md`.

### 7.1 HTTP client

Create a shared HTTP client.

Responsibilities:

- Base URL configuration.
- Cookie credential handling.
- JSON serialization.
- JSON deserialization.
- Consistent error handling.
- Request cancellation.
- Content-type handling.

Example:

```typescript
const API_BASE_URL =
  import.meta.env.VITE_API_BASE_URL ?? "/api/v1";

export async function apiRequest<T>(
  path: string,
  options: RequestInit = {}
): Promise<T> {
  const response = await fetch(
    `${API_BASE_URL}${path}`,
    {
      ...options,
      credentials: "include",
      headers: {
        "Content-Type": "application/json",
        ...options.headers,
      },
    }
  );

  if (!response.ok) {
    throw await createApiError(response);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return response.json() as Promise<T>;
}
```

This is an illustrative implementation. Production code must handle empty responses, non-JSON responses, antiforgery headers, and cancellation appropriately.

### 7.2 Error handling

Create a consistent frontend error model.

Possible categories:

- Authentication error.
- Authorization error.
- Validation error.
- Not found.
- Conflict.
- Rate limit.
- Server error.
- Network error.
- Timeout.
- Unknown error.

Map backend error responses into a frontend-friendly representation.

Do not expose internal stack traces or raw infrastructure exceptions to users.

### 7.3 Authentication cookies and CSRF

For cookie-based authentication:

- Include credentials in authenticated requests.
- Retrieve and attach antiforgery tokens where required.
- Do not store authentication cookies in JavaScript-accessible storage.
- Handle expired sessions consistently.

See `AUTHENTICATION_DESIGN.md`.

### 7.4 Request cancellation

Support cancellation for requests that may become irrelevant.

Examples:

- User navigates away from an investigation.
- A search query changes.
- A component unmounts.
- A user selects a different workspace.

Use `AbortController` where appropriate.

Avoid allowing obsolete requests to overwrite newer state.

## 8. Server State Management

Use TanStack Query for server-owned data.

### 8.1 Responsibilities

TanStack Query should handle:

- Data fetching.
- Caching.
- Request deduplication.
- Background refetching.
- Mutations.
- Cache invalidation.
- Loading and error states.

Avoid manually maintaining duplicate copies of API responses in global React state.

### 8.2 Query key conventions

Use consistent query keys.

Examples:

```typescript
export const queryKeys = {
  currentUser: ["auth", "me"] as const,

  workspaces: ["workspaces"] as const,

  workspace: (workspaceId: string) =>
    ["workspaces", workspaceId] as const,

  investigations: (
    workspaceId: string,
    filters?: InvestigationFilters
  ) =>
    ["workspaces", workspaceId, "investigations", filters] as const,

  investigation: (
    workspaceId: string,
    investigationId: string
  ) =>
    [
      "workspaces",
      workspaceId,
      "investigations",
      investigationId,
    ] as const,

  integrations: (workspaceId: string) =>
    ["workspaces", workspaceId, "integrations"] as const,
};
```

Query keys must include the relevant workspace and resource context.

### 8.3 Cache invalidation

Invalidate or update affected queries after successful mutations.

Examples:

- Creating an investigation invalidates the investigation list.
- Updating an integration invalidates its details and list.
- Changing workspace settings invalidates workspace information.

Avoid globally invalidating every query after every mutation.

### 8.4 Cache and authentication changes

When a user logs out or changes account:

- Clear authenticated application state.
- Clear or appropriately invalidate user-specific cached data.
- Prevent cached data from appearing under another authenticated session.

When switching workspaces, ensure workspace-specific data is not displayed incorrectly.

### 8.5 Polling

Investigation processing is asynchronous.

The frontend should initially use polling rather than introducing a real-time communication system.

Poll investigation status while it is active.

Reduce or stop polling when:

- The investigation completes.
- The investigation fails.
- The investigation is cancelled.
- The user navigates away.
- The component is no longer active.

Implemented: an active investigation is asked every 2 seconds, together with its collections, evidence requests and AI requests, and a list with an active one every 5 seconds. Both stop when nothing is active or the browser tab is hidden. An analysis started later is followed separately, because the investigation stays completed.

Use an appropriate polling interval and avoid aggressive repeated requests.

SignalR or another push mechanism may be considered later if polling becomes insufficient.

## 9. Client State Management

Not all frontend state belongs in TanStack Query.

Use local React state for short-lived UI state.

Examples:

- Open dialog.
- Selected tab.
- Expanded evidence item.
- Temporary form values.
- Local sorting controls.
- Active filter panel.
- Unsaved UI preferences.

Use Context only when state is genuinely shared across multiple parts of the application.

Do not introduce Redux, Zustand, or another global state library for the MVP without a concrete need.

### 9.1 State ownership

| State | Recommended location |
|---|---|
| Current user | Authentication context or query |
| Workspace data | TanStack Query |
| Investigation data | TanStack Query |
| Integration data | TanStack Query |
| Form input | React Hook Form |
| Modal visibility | Local React state |
| Selected tab | Local React state or URL |
| Search filters | URL parameters or local state |
| Authentication cookie | Browser-managed HTTP-only cookie |

Prefer URL state for filters and navigation state that should survive page refreshes or be shareable.

## 10. Forms and Validation

Use React Hook Form for forms with multiple fields or non-trivial validation.

Use Zod when runtime validation is useful, especially for complex form schemas.

### 10.1 Form responsibilities

Forms should:

- Validate user input.
- Display field-level errors.
- Prevent accidental duplicate submission.
- Show submission progress.
- Display API validation errors.
- Preserve user input when a recoverable error occurs.

### 10.2 Backend validation

Frontend validation is not authoritative.

The backend must validate all incoming data independently.

Do not assume that a disabled button, hidden field, or client-side schema prevents malicious requests.

### 10.3 Sensitive forms

Integration configuration forms require special attention.

- Do not display stored secrets in plaintext.
- Do not include secrets in frontend logs.
- Do not persist secrets in browser storage.
- Clear temporary secret input values after successful submission where appropriate.
- Make it clear when a credential is being replaced.

If the API returns only whether a credential is configured, represent that state without attempting to retrieve the original secret.

## 11. Main Application Screens

The following sections describe the intended user-facing screens.

They define functional responsibilities rather than final visual designs.

### 11.1 Dashboard

Purpose: Provide a quick overview of workspace activity.

Potential content:

- Recent investigations.
- Active investigations.
- Failed investigations.
- Configured integrations.
- Recent activity.
- Shortcuts to create an investigation.

The dashboard should prioritize actionable information over decorative charts.

Do not invent metrics that the backend cannot reliably calculate.

### 11.2 Workspace selection

Purpose: Allow the user to select an accessible workspace.

Display:

- Workspace name.
- Available workspace metadata.
- User's role, where useful.

Only display workspaces returned by the authenticated API.

### 11.3 Investigation list

Purpose: Browse previous and active investigations.

Potential columns:

- Title.
- Status.
- Creation time.
- Last update.
- Duration.
- Initiating user, if applicable.

Support:

- Pagination.
- Filtering.
- Sorting.
- Search, if supported by the API.

Do not load the entire investigation history into browser memory.

### 11.4 Create investigation

Purpose: Define a new investigation.

The form may include:

- Title.
- What is going wrong (required in the form).
- What bad effect it has, and on whom (optional).
- Time range.
- Selected integrations.
- Optional service.

The problem comes before the time range, because the AI looks for the cause of what the person describes.

Only expose configuration options supported by the backend.

Before submission, validate the selected integrations and time range.

After successful creation:

1. Navigate to the investigation details page.
2. Display the current investigation status.
3. Start status polling while the investigation is active.

### 11.5 Investigation details

This is one of the most important screens in OpsPilot.

It should present the investigation as a structured workflow.

Suggested sections:

**Overview**
- Investigation title.
- Current status.
- Created time.
- Processing duration.
- Selected time range.

**Collection status**
- Provider status.
- Query execution outcomes.
- Number of collected records.
- Partial collection warnings.

**AI analysis**
- Analysis status.
- Selected provider and model, where appropriate.
- Processing outcome.
- Validation status.

**Results**, in this order, with a section navigation that stays in view

1. Problem, as reported. Also shown while the investigation runs and after it failed.
2. Result: the most likely cause with its confidence and the severity, then the answer in a few sentences. On a wide screen it stands next to the problem, and both share one link in the navigation.
3. Cause chain: from the reported problem back to its cause, then the events in order, then the most likely cause.
4. Impact.
5. Fixes: fix it now, prevent it next time, check next.
6. What is missing.
7. Other possible causes and what the evidence shows.

The analysis and the RCA document show their sections as an outline beside the text, and as a bar above it where there is no room. "Write again" replaces its text with a new draft after a question. With several analyses the person chooses one, and the newest is preselected. A draft from an analysis without a chain of causes says so and names the next step, and "Write again" is off for such an analysis.

While a stored investigation is analyzed again, its header says so on every tab. When the analysis ends, a message with a link to the new version appears on any page of the workspace and stays until the person closes it.

The list of investigations and the evidence by time can be closed with a button beside the views. The evidence starts open beside the analysis and closed on the RCA page and on "Sent to the AI", where choosing an item opens only its details. The browser remembers these choices. The Evidence page uses the whole width until an item is chosen, and the queries stand folded above its list. The details of an item say where the analysis and the RCA document use it, with links to those sections.

The chain of causes is a line of connected steps. In the RCA document this is only a look: the page shows the same words as the text and the exported file.

In the RCA document, evidence is a box with its source and time, and "Evidence 2" in other sections leads to it. The Markdown file contains no evidence names (ADR 0042).

These parts include:
- Findings.
- Hypotheses.
- Supporting evidence.
- Contradicting evidence.
- Confidence explanations.
- Recommended next steps.
- Missing information and limitations.

**Evidence**
- Collected metrics.
- Log records.
- Other supported telemetry evidence.

### 11.6 Evidence inspection

Evidence should be presented in a way that makes its origin and context clear.

Display relevant metadata:

- Evidence type.
- Source integration.
- Timestamp.
- Collection status.
- Query or operation reference, where safe.
- Relevant structured content.

Implemented: every row shows its kind with an icon and a color (never the color alone), its service and the message. On the evidence page a log line that repeats is one row with its count and first and last time, and opens to its single items; metrics are never put together. A line that the AI asked for again is counted once, by the same rule as for the AI (`InvestigationContextBuilder`). Items that the shown analysis cites are marked and can be shown alone. The list next to the analysis stays flat and in time order.

Evidence may be large.

Use pagination, truncation, expandable sections, or other bounded presentation mechanisms.

Avoid rendering unlimited raw telemetry content in a single component.

### 11.7 Integrations list

Purpose: Manage workspace observability connections.

Display:

- Provider type.
- Integration name.
- Connection status.
- Last validation time.
- Last successful collection, if available.

Actions may include:

- Add integration.
- Validate connection.
- Edit configuration.
- Disable integration.
- Delete integration.

Actions must follow the user's workspace permissions.

### 11.8 Integration configuration

The form should vary according to provider type.

For the initial MVP:

- Prometheus.
- Grafana Loki.

Collect only the configuration required by the integration adapter.

Display clear validation results.

Never expose stored credentials in the form.

### 11.9 Settings

- **Your settings:** name, email, theme and password.
- **Workspace settings:** the name can be changed; short name, ID and creation date are shown.
- **People:** members with their roles, and open invitations. Changing a role and removing a person ask for confirmation.
- **Events:** the audit events as sentences, grouped by the day of the reader, with filters for topic, person and dates.

Only implement settings supported by the current backend API.

### 11.10 Demo

Only in a public demo (`demo` in the workspace of the signed-in user, API_SPECIFICATION §10.7). The sign-in page then has one button and no form. The page `/workspaces/:workspaceId/demo` is the start page: in a recorded demo it lists the recorded incidents with model and date and opens their investigations. In a live demo it lists the six incidents, starts one, shows the live numbers of the sample shop, and opens the investigation (`DEMO_ENVIRONMENT.md` §12). Controls for changes that the server refuses in demo mode are hidden on all pages. While an incident runs, the live numbers stand above the list. Every recorded investigation has a label below its title that says it is a recording and links to what really happened. A recorded demo does not poll.

## 12. UI Components

Prefer reusable components for recurring application patterns.

Potential shared components:

```text
shared/components/
├── Button/
├── Input/
├── Select/
├── Dialog/
├── Dropdown/
├── Table/
├── Pagination/
├── Badge/
├── Spinner/
├── EmptyState/
├── ErrorState/
├── ConfirmDialog/
└── PageHeader/
```

Feature-specific components should remain inside their feature directories.

For example, `InvestigationStatusBadge` belongs to the investigations feature unless it becomes a genuinely shared concept.

### 12.1 Component responsibilities

Shared components should provide reusable UI behavior.

They should not contain feature-specific API calls or business logic.

Avoid creating generic components with excessive configuration options when a simpler component would work.

### 12.2 Design system

Use a consistent visual language.

Define reusable design tokens for:

- Colors.
- Typography.
- Spacing.
- Border radius.
- Shadows.
- Breakpoints.
- Focus states.

The visual style should communicate a professional technical tool.

Avoid excessive gradients, decorative animations, and unnecessary dashboard decoration.

### 12.3 Status visualization

Use consistent status indicators.

Suggested investigation states:

- Pending.
- Queued.
- Running.
- Completed.
- Failed.
- Cancelled.

Use text labels in addition to colors.

Color alone must not communicate an important state.

## 13. Async UX and Error States

Every server-backed feature must define its asynchronous states.

### 13.1 Loading

Use loading indicators or skeletons when data is being retrieved.

Avoid displaying misleading empty states while the initial request is still running.

### 13.2 Empty

Explain why a list is empty and provide an appropriate next action.

Examples:

- No investigations have been created.
- No integrations are configured.
- No matching results were found.

### 13.3 Error

Display a meaningful error message and provide retry where appropriate.

Do not expose raw stack traces or internal infrastructure errors.

### 13.4 Partial success

OpsPilot may collect evidence from multiple providers.

The frontend must be able to display partial collection outcomes.

A failed Loki request must not hide successfully collected Prometheus evidence.

### 13.5 Optimistic updates

Use optimistic updates only when the operation is predictable and easy to roll back.

Avoid optimistic behavior for operations with significant side effects or complex backend validation.

Investigation creation and processing should generally reflect server-confirmed states.

## 14. Accessibility

Follow basic accessibility requirements.

- Use semantic HTML.
- Associate form labels with inputs.
- Support keyboard navigation.
- Provide visible focus indicators.
- Use accessible dialog behavior.
- Provide text alternatives for meaningful icons.
- Maintain sufficient color contrast.
- Avoid relying only on color for status.
- Announce important asynchronous state changes where appropriate.

Accessibility should be considered during component implementation, not added as a final cleanup phase.

## 15. Frontend Security

The frontend is an untrusted client.

Mandatory rules:

- Never store authentication credentials in local storage.
- Never expose integration secrets.
- Never expose AI provider API keys.
- Never trust frontend authorization checks.
- Never assume hidden UI elements prevent API access.
- Handle untrusted telemetry safely.
- Avoid rendering raw HTML from API responses.
- Sanitize or safely render user-controlled content.
- Do not place secrets in Vite environment variables prefixed with `VITE_`.

Any variable exposed through Vite's client-side environment configuration must be treated as public.

### 15.1 Content security

Avoid unsafe HTML rendering.

If rich content is introduced later, use a well-defined rendering and sanitization strategy.

Telemetry and AI-generated text must be treated as untrusted content.

### 15.2 Sensitive data

Do not include sensitive information in:

- Browser console logs.
- Analytics events.
- Error reporting payloads.
- URL query parameters.
- Client-side persistent storage.

## 16. Performance

The frontend should remain responsive when displaying large investigation results.

Recommended practices:

- Paginate large datasets.
- Avoid unnecessary component re-renders.
- Use stable query keys.
- Avoid duplicate network requests.
- Lazy-load routes where useful.
- Avoid rendering unlimited evidence records.
- Use virtualization only when actual data volume requires it.
- Keep bundle size under control.
- The API compresses the files under `/assets`. It never compresses its answers: a compressed answer over HTTPS can leak private data through its size.

Do not introduce performance optimizations without evidence that they are needed.

## 17. Configuration

Frontend configuration should contain only public, non-sensitive values.

Suggested variables:

| Variable | Purpose |
|---|---|
| `VITE_API_BASE_URL` | Backend API base URL |
| `VITE_APP_NAME` | Application display name |

Example:

```env
VITE_API_BASE_URL=/api/v1
VITE_APP_NAME=OpsPilot
```

Never include:

- Database credentials.
- Integration credentials.
- AI provider API keys.
- Cookie protection keys.
- Server-side secrets.

The frontend must work with a same-origin API deployment using a relative API URL.

Follow `CONFIGURATION.md` for the overall application configuration model.

## 18. Testing Strategy

Follow `TESTING.md`.

### 18.1 Unit tests

Use Vitest for:

- Utility functions.
- Data transformations.
- Validation schemas.
- Error mapping.
- Formatting functions.
- Small feature-specific logic.

### 18.2 Component tests

Use React Testing Library for:

- Form behavior.
- Validation messages.
- Loading states.
- Empty states.
- Error states.
- User interactions.
- Conditional rendering.

Prefer testing observable behavior rather than internal component implementation.

### 18.3 API interaction tests

Test:

- Successful responses.
- Authentication failures.
- Authorization failures.
- Validation errors.
- Network failures.
- Request cancellation.
- Cache invalidation.

Use mocked HTTP responses for isolated frontend tests.

### 18.4 End-to-end tests

Use Playwright for important user workflows.

Initial scenarios:

1. User logs in.
2. User selects a workspace.
3. User configures an integration.
4. User validates the integration.
5. User creates an investigation.
6. User observes investigation progress.
7. User inspects the result.
8. User logs out.

Additional scenarios:

- Empty workspace.
- Failed integration validation.
- Failed investigation.
- Partial evidence collection.
- Expired authentication session.
- Viewer attempting a restricted operation.

E2E tests should use isolated test data and must not depend on production customer accounts.

## 19. Implementation Priorities

Implement the frontend incrementally.

### Phase 1: Foundation

- Create React and TypeScript application.
- Configure Vite.
- Enable TypeScript strict mode.
- Configure routing.
- Configure shared API client.
- Configure TanStack Query.
- Add global styles and basic layouts.
- Configure testing tools.

### Phase 2: Authentication

- Implement authentication initialization.
- Implement login page.
- Implement registration page if enabled.
- Implement protected routes.
- Implement logout.
- Handle session expiration.
- Add authentication tests.

### Phase 3: Workspace foundation

- Implement workspace selection.
- Implement workspace context.
- Implement workspace layout.
- Implement workspace navigation.
- Add workspace loading and error states.

### Phase 4: Integrations

- Implement integrations list.
- Implement Prometheus configuration.
- Implement Loki configuration.
- Implement connection validation.
- Implement integration details.
- Add permission-aware actions.

### Phase 5: Investigations

- Implement investigation list.
- Implement investigation creation.
- Implement investigation details.
- Implement status polling.
- Implement cancellation where supported.
- Add investigation filters and pagination.

### Phase 6: Evidence and AI results

- Implement evidence presentation.
- Implement findings and hypotheses.
- Implement evidence references.
- Implement confidence explanations.
- Implement partial collection warnings.
- Implement missing information and limitations.

### Phase 7: Polish and hardening

- Improve responsive layouts.
- Review accessibility.
- Improve loading and error states.
- Optimize large evidence views.
- Add E2E tests.
- Review frontend security.

## 20. MVP Acceptance Criteria

The frontend is considered ready when:

- [ ] The application starts successfully.
- [ ] Routing is configured.
- [ ] Authentication works with the backend.
- [ ] Protected routes handle anonymous users.
- [ ] Workspace selection works.
- [ ] Workspace-specific data is displayed correctly.
- [ ] Integration management is functional.
- [ ] Prometheus and Loki configuration forms work.
- [ ] Investigation creation works.
- [ ] Investigation status updates through polling.
- [ ] Investigation results are displayed.
- [ ] Evidence can be inspected.
- [ ] Loading, empty, error, and partial states are handled.
- [ ] Backend validation errors are displayed appropriately.
- [ ] Authentication and sensitive data are not stored insecurely.
- [ ] Relevant component and E2E tests pass.
- [ ] The application works with the documented deployment configuration.

## 21. Open Questions

The following decisions should be finalized during implementation:

1. **Decided 2026-12-29:** Tailwind CSS.
2. **Decided 2026-12-29:** own components, with Base UI where keyboard and focus handling is hard (dialogs, switches).
3. **Decided 2026-12-29:** yes, light and dark. The choice follows the device until the user changes it, with a button on every page or in the user settings, which can also go back to the device.
4. **Decided 2026-12-29:** recent activity. It shows running and recent investigations, the state of the data sources, the AI provider in use, and the setup steps until they are done. It has no statistics.
5. **Decided 2026-12-29:** a compact panel with steps and the time passed. The evidence appears next to it while it is collected.
6. **Decided 2026-12-29:** in a panel next to the list ("Workbench": narrow navigation, list, details). An investigation adds the evidence as a fourth column on wide screens, which can be closed, and a time strip shows when log lines, metric peaks and events of the analysis happened; pointing at a mark says what it stands for. It has no metric curves, because the samples are not stored.
7. **Decided 2026-12-29:** yes. With one workspace the selection is skipped.
8. **Decided 2026-12-29:** yes, for the list of investigations.
9. Should notifications be limited to in-app messages initially?
10. **Decided 2026-12-29:** Base UI, see 2.

Do not block the initial frontend implementation on decisions that do not affect its core functionality.

## 22. Official References

### React and TypeScript

- React: https://react.dev/
- React TypeScript guide: https://react.dev/learn/typescript
- TypeScript: https://www.typescriptlang.org/docs/

### Vite and Routing

- Vite: https://vite.dev/guide/
- React Router: https://reactrouter.com/

### Data Fetching and Forms

- TanStack Query: https://tanstack.com/query/latest/docs/framework/react/overview
- React Hook Form: https://react-hook-form.com/
- Zod: https://zod.dev/

### Testing

- Vitest: https://vitest.dev/guide/
- React Testing Library: https://testing-library.com/docs/react-testing-library/intro/
- Playwright: https://playwright.dev/docs/intro

### Accessibility and Security

- W3C WAI: https://www.w3.org/WAI/
- OWASP Cross Site Scripting Prevention: https://cheatsheetseries.owasp.org/cheatsheets/Cross_Site_Scripting_Prevention_Cheat_Sheet.html
- OWASP HTML5 Security: https://cheatsheetseries.owasp.org/cheatsheets/HTML5_Security_Cheat_Sheet.html

---

## 23. Document Maintenance

Update this document when:

- Frontend architecture changes.
- New major features are introduced.
- Routing conventions change.
- API communication patterns change.
- Authentication behavior changes.
- State management decisions change.
- Frontend security requirements change.

Keep it consistent with `API_SPECIFICATION.md`, `AUTHENTICATION_DESIGN.md`, `SECURITY.md`, `CONFIGURATION.md`, and `TESTING.md`.
