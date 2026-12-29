import { screen, waitFor, within } from "@testing-library/react";
import { fakeApi, problem } from "../../test/fakeApi";
import { accountWith, renderApp, workspacePath } from "../../test/renderApp";
import type { WorkspaceRole } from "../auth/session";
import type { AISettings, Provider } from "./api";

const settingsRoute = `${workspacePath}/ai-settings`;
const providersRoute = `${workspacePath}/ai-providers`;
const page = `${workspacePath}/ai-settings`;

const provider: Provider = {
  id: "p1",
  name: "Claude",
  provider: "anthropic",
  model: "claude-model",
  baseUrl: "https://api.anthropic.com",
  timeoutSeconds: 240,
  maximumInputTokens: 32000,
  maximumOutputTokens: 32000,
  apiKeyConfigured: true,
  consentedAt: null,
  lastValidatedAt: null,
  createdAt: "2026-12-29T10:00:00Z",
};

const off: AISettings = {
  analysisEnabled: false,
  defaultProviderId: null,
  evidenceRequestsEnabled: false,
};

function serverWith(
  current: Provider | null,
  settings = off,
  role: WorkspaceRole = "Owner",
) {
  const server = fakeApi({
    "GET /auth/me": { body: accountWith(role) },
    [`GET ${settingsRoute}`]: { body: settings },
  });
  const show = (value: Provider | null) => {
    server.routes[`GET ${providersRoute}`] = {
      body: { items: value ? [{ ...value, consented: value.consentedAt !== null }] : [] },
    };
    server.routes[`GET ${providersRoute}/p1`] = value ? { body: value } : { status: 404 };
  };
  show(current);

  return { ...server, show };
}

describe("AI providers", () => {
  it("fills in the address of a known service and never shows the key again", async () => {
    const server = serverWith(null);
    server.routes[`POST ${providersRoute}`] = () => {
      server.show(provider);

      return { status: 201, body: provider };
    };
    server.routes[`POST ${providersRoute}/p1/test`] = {
      body: {
        status: "successful",
        testedAt: "2026-12-29T10:00:00Z",
        durationMs: 900,
        errorCode: null,
        message: null,
      },
    };
    const { client, user } = renderApp(`${page}/providers/new`);
    await user.selectOptions(await screen.findByLabelText("Service"), "gemini");
    expect(screen.getByLabelText("Base URL")).toHaveValue(
      "https://generativelanguage.googleapis.com/v1beta/openai",
    );
    await user.type(screen.getByLabelText("Model"), "gemini-model");
    await user.type(screen.getByLabelText("API key"), "secret-key");

    await user.click(screen.getByRole("button", { name: "Save and test" }));

    expect(await screen.findByText(/Connection works/)).toBeInTheDocument();
    expect(server.bodyOf(`POST ${providersRoute}`)).toEqual({
      provider: "openai-compatible",
      name: "Gemini",
      model: "gemini-model",
      baseUrl: "https://generativelanguage.googleapis.com/v1beta/openai",
      apiKey: "secret-key",
    });
    const kept = JSON.stringify([
      client
        .getQueryCache()
        .getAll()
        .map((query) => query.state),
      client
        .getMutationCache()
        .getAll()
        .map((mutation) => mutation.state),
      Object.entries(localStorage),
      Object.entries(sessionStorage),
    ]);
    expect(kept + document.body.innerHTML).not.toContain("secret-key");
  });

  it("sends evidence only after a person agreed to the address they saw", async () => {
    const server = serverWith(provider);
    const consent = `PUT ${providersRoute}/p1/consent`;
    server.routes[consent] = problem(
      409,
      "AiProviders.AddressChanged",
      "The address changed.",
    );
    const { user } = renderApp(`${page}/providers/p1`);
    await user.click(await screen.findByRole("button", { name: "Allow evidence…" }));
    const dialog = within(await screen.findByRole("alertdialog"));
    expect(dialog.getByText("https://api.anthropic.com")).toBeInTheDocument();
    expect(server.count(consent)).toBe(0);

    await user.click(dialog.getByRole("button", { name: "Allow evidence" }));
    expect(await dialog.findByRole("alert")).toHaveTextContent("The address changed.");

    server.routes[consent] = () => {
      const allowed = { ...provider, consentedAt: "2026-12-29T11:00:00Z" };
      server.show(allowed);

      return { body: allowed };
    };
    await user.click(dialog.getByRole("button", { name: "Allow evidence" }));

    expect(
      await screen.findByRole("heading", { name: "Allowed to receive evidence" }),
    ).toBeInTheDocument();
    expect(server.bodyOf(consent)).toEqual({ allowed: true, baseUrl: provider.baseUrl });

    server.routes[`PUT ${settingsRoute}`] = () => {
      const on = { ...off, analysisEnabled: true, defaultProviderId: "p1" };
      server.routes[`GET ${settingsRoute}`] = { body: on };

      return { body: on };
    };
    await user.click(screen.getByRole("button", { name: "Use for the analysis" }));

    expect(
      await screen.findByRole("heading", { name: "Used for the analysis" }),
    ).toBeInTheDocument();
  });

  it("does not guess whether a provider is in use when the settings are missing", async () => {
    const server = serverWith({ ...provider, consentedAt: "2026-12-29T11:00:00Z" });
    server.routes[`GET ${settingsRoute}`] = { status: 403 };
    renderApp(`${page}/providers/p1`);

    expect(await screen.findByRole("button", { name: "Try again" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Delete" })).not.toBeInTheDocument();
  });

  it("keeps the stored key when the field stays empty", async () => {
    const server = serverWith(provider);
    server.routes[`PUT ${providersRoute}/p1`] = { body: provider };
    const { user } = renderApp(`${page}/providers/p1`);
    await user.click(await screen.findByRole("button", { name: "Edit" }));

    await user.click(screen.getByRole("button", { name: "Save and test" }));

    expect(await screen.findByRole("button", { name: "Edit" })).toBeInTheDocument();
    expect(server.bodyOf(`PUT ${providersRoute}/p1`)).toEqual({
      name: "Claude",
      model: "claude-model",
      baseUrl: provider.baseUrl,
      timeoutSeconds: 240,
      maximumInputTokens: 32000,
      maximumOutputTokens: 32000,
    });
  });
});

describe("analysis settings", () => {
  it("changes one setting at a time and says what is missing", async () => {
    const server = serverWith(provider);
    server.routes[`PUT ${settingsRoute}`] = {
      body: { ...off, analysisEnabled: true, defaultProviderId: "p1" },
    };
    const { user } = renderApp(`${page}/analysis`);

    await user.click(
      await screen.findByRole("switch", { name: "Analyze investigations with AI" }),
    );

    expect(await screen.findByText(/may not receive evidence yet/)).toBeInTheDocument();
    expect(screen.getByText("Saved.")).toBeInTheDocument();
    expect(server.bodyOf(`PUT ${settingsRoute}`)).toEqual({ analysisEnabled: true });
  });

  it("keeps the old state when the change is refused", async () => {
    const server = serverWith(provider);
    server.routes[`PUT ${settingsRoute}`] = { status: 403 };
    const { user } = renderApp(`${page}/analysis`);
    const toggle = await screen.findByRole("switch", {
      name: "Let the AI ask for more evidence",
    });

    await user.click(toggle);

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    await waitFor(() => {
      expect(toggle).not.toBeChecked();
    });
  });

  it("is read-only for a member", async () => {
    serverWith(provider, off, "Member");
    renderApp(`${page}/analysis`);

    expect(await screen.findByLabelText("Provider for the analysis")).toBeDisabled();
    for (const toggle of screen.getAllByRole("switch")) {
      expect(toggle).toHaveAttribute("aria-disabled", "true");
    }
    expect(screen.queryByRole("link", { name: "Add provider" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /Claude/ })).not.toBeInTheDocument();
  });
});
