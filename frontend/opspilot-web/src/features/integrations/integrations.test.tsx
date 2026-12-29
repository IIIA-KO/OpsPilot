import { act, screen, waitFor, within } from "@testing-library/react";
import type { WorkspaceRole } from "../auth/session";
import { fakeApi, problem, type Reply } from "../../test/fakeApi";
import { accountWith, renderApp, workspacePath } from "../../test/renderApp";
import type { Integration } from "./api";

const root = `${workspacePath}/integrations`;

const integration: Integration = {
  id: "i1",
  name: "Production metrics",
  provider: "prometheus",
  status: "pending",
  authenticationConfigured: true,
  lastValidatedAt: null,
  createdAt: "2026-12-29T10:00:00Z",
  configuration: {
    baseUrl: "https://prometheus.example.com",
    timeoutSeconds: 30,
    serviceLabel: "service",
  },
};

const testResult = (failure?: string): Reply => ({
  body: {
    status: failure === undefined ? "successful" : "failed",
    testedAt: "2026-12-29T10:00:00Z",
    durationMs: 42,
    errorCode: failure === undefined ? null : "Integrations.Unavailable",
    message: failure ?? null,
  },
});

function serverWith(items: Integration[], role: WorkspaceRole = "Owner") {
  return fakeApi({
    "GET /auth/me": { body: accountWith(role) },
    [`GET ${root}`]: { body: { items } },
    ...Object.fromEntries(
      items.map((item) => [`GET ${root}/${item.id}`, { body: item }]),
    ),
  });
}

describe("integrations", () => {
  it("saves a data source, tests it and shows a failed test as a failure", async () => {
    const server = serverWith([]);
    const { router, client, user } = renderApp(`${root}/new`);
    await user.selectOptions(await screen.findByLabelText("Type"), "loki");
    await user.type(screen.getByLabelText("Name"), "Logs");
    await user.type(screen.getByLabelText("Base URL"), "https://loki.example.com");
    await user.selectOptions(screen.getByLabelText("Access"), "bearerToken");
    await user.type(screen.getByLabelText("Token"), "secret-token");
    server.routes[`POST ${root}`] = { status: 201, body: integration };
    server.routes[`GET ${root}/i1`] = { body: { ...integration, status: "error" } };
    server.routes[`POST ${root}/i1/test`] = testResult("The server did not answer.");

    await user.click(screen.getByRole("button", { name: "Save and test" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Connection failed. The server did not answer.",
    );
    expect(screen.queryByText(/Connection works/)).not.toBeInTheDocument();
    expect(router.state.location.pathname).toBe(`${root}/i1`);
    expect(server.bodyOf(`POST ${root}`)).toEqual({
      provider: "loki",
      name: "Logs",
      configuration: { baseUrl: "https://loki.example.com" },
      credentials: { type: "bearerToken", value: "secret-token" },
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
    expect(kept + document.body.innerHTML).not.toContain("secret-token");
  });

  it("notices an ended session while saving", async () => {
    const server = serverWith([]);
    server.routes[`POST ${root}`] = { status: 401 };
    const { client, user } = renderApp(`${root}/new`);
    await user.type(await screen.findByLabelText("Name"), "Metrics");
    await user.type(screen.getByLabelText("Base URL"), "https://prometheus.example.com");

    await user.click(screen.getByRole("button", { name: "Save and test" }));

    expect(await screen.findByText(/session has ended/)).toBeInTheDocument();
    expect(client.getQueryCache().findAll({ queryKey: ["workspace"] })).toHaveLength(0);
  });

  it("says why a saved data source was not tested", async () => {
    const server = serverWith([]);
    server.routes[`POST ${root}`] = { status: 201, body: integration };
    server.routes[`GET ${root}/i1`] = { body: integration };
    server.routes[`POST ${root}/i1/test`] = {
      status: 429,
      headers: { "Retry-After": "30" },
    };
    const { user } = renderApp(`${root}/new`);
    await user.type(await screen.findByLabelText("Name"), "Metrics");
    await user.type(screen.getByLabelText("Base URL"), "https://prometheus.example.com");

    await user.click(screen.getByRole("button", { name: "Save and test" }));

    expect(await screen.findByText(/was not tested/)).toHaveTextContent("30 seconds");
  });

  it("checks the input before anything is sent", async () => {
    const server = serverWith([]);
    const { user } = renderApp(`${root}/new`);
    await user.type(await screen.findByLabelText("Base URL"), "ftp://files");
    await user.selectOptions(screen.getByLabelText("Access"), "basic");

    await user.click(screen.getByRole("button", { name: "Save and test" }));

    expect(await screen.findByText("Name the data source.")).toBeInTheDocument();
    expect(screen.getByLabelText("Base URL")).toHaveAccessibleDescription(/http:\/\//);
    expect(screen.getByText("Enter the user name.")).toBeInTheDocument();
    expect(server.count(`POST ${root}`)).toBe(0);
  });

  it("keeps stored credentials unless told otherwise, and asks again for a new address", async () => {
    const server = serverWith([integration]);
    server.routes[`PUT ${root}/i1`] = problem(
      400,
      "Integrations.CredentialsRequired",
      "Send the credentials again.",
    );
    server.routes[`POST ${root}/i1/test`] = testResult();
    const { user } = renderApp(`${root}/i1`);
    await user.click(await screen.findByRole("button", { name: "Edit" }));
    const address = screen.getByLabelText("Base URL");
    await user.clear(address);
    await user.type(address, "https://other.example.com");

    await user.click(screen.getByRole("button", { name: "Save and test" }));

    await waitFor(() => {
      expect(screen.getByLabelText("Access")).toHaveAccessibleDescription(
        "Send the credentials again.",
      );
    });
    expect(server.bodyOf(`PUT ${root}/i1`)).not.toHaveProperty("credentials");

    server.routes[`PUT ${root}/i1`] = { body: integration };
    await user.selectOptions(screen.getByLabelText("Access"), "none");
    await user.click(screen.getByRole("button", { name: "Save and test" }));

    expect(await screen.findByText(/Connection works/)).toHaveTextContent("42 ms");
    expect(server.bodyOf(`PUT ${root}/i1`)).toMatchObject({
      credentials: { type: "none" },
    });
  });

  it("asks before it deletes", async () => {
    const server = serverWith([integration]);
    server.routes[`DELETE ${root}/i1`] = { status: 204 };
    const { router, user } = renderApp(`${root}/i1`);

    await user.click(await screen.findByRole("button", { name: "Delete" }));
    await user.click(
      within(await screen.findByRole("alertdialog")).getByRole("button", {
        name: "Cancel",
      }),
    );
    expect(server.count(`DELETE ${root}/i1`)).toBe(0);

    await user.click(screen.getByRole("button", { name: "Delete" }));
    server.routes[`GET ${root}`] = { body: { items: [] } };
    await user.click(await screen.findByRole("button", { name: "Delete data source" }));

    expect(await screen.findByText(/No data sources yet/)).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(root);
  });

  it("enables a disabled data source and offers no test before that", async () => {
    const disabled: Integration = { ...integration, status: "disabled" };
    const server = serverWith([disabled]);
    const { user } = renderApp(`${root}/i1`);
    expect(await screen.findByRole("button", { name: "Test connection" })).toBeDisabled();
    server.routes[`POST ${root}/i1/enable`] = () => {
      server.routes[`GET ${root}/i1`] = { body: integration };

      return { body: integration };
    };

    await user.click(screen.getByRole("button", { name: "Enable" }));

    await waitFor(() => {
      expect(screen.getByRole("button", { name: "Test connection" })).toBeEnabled();
    });
  });

  it.each(["Member", "Viewer"] as const)("shows a %s the list only", async (role) => {
    const server = serverWith([integration], role);
    const { router } = renderApp(root);

    expect(await screen.findByText("Production metrics")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Add" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /Production/ })).not.toBeInTheDocument();

    await act(() => router.navigate(`${root}/i1`));
    expect(await screen.findByText(/Only an owner or admin/)).toBeInTheDocument();
    expect(server.count(`GET ${root}/i1`)).toBe(0);
  });

  it("explains a missing data source", async () => {
    serverWith([]);
    renderApp(`${root}/gone`);

    expect(await screen.findByRole("alert")).toHaveTextContent("does not exist");
  });
});
