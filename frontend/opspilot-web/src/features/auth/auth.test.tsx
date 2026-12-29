import { setTheme } from "../../shared/theme/theme";
import { act, screen, waitFor, within } from "@testing-library/react";
import { fakeApi, problem, problems } from "../../test/fakeApi";
import { accountWith, renderApp, workspacePath } from "../../test/renderApp";

const overview = {
  [`GET ${workspacePath}/investigations?pageSize=8`]: {
    body: { items: [], page: 1, pageSize: 8, totalCount: 0 },
  },
  [`GET ${workspacePath}/integrations`]: { body: { items: [] } },
  [`GET ${workspacePath}/ai-providers`]: { body: { items: [] } },
  [`GET ${workspacePath}/ai-settings`]: {
    body: {
      analysisEnabled: false,
      defaultProviderId: null,
      evidenceRequestsEnabled: false,
    },
  },
};

const signedOut = { "GET /auth/me": { status: 401 } };

async function signIn(
  user: ReturnType<typeof renderApp>["user"],
  password = "a long password",
) {
  await user.type(await screen.findByLabelText("Email"), "alice@example.test");
  await user.type(screen.getByLabelText("Password"), password);
  await user.click(screen.getByRole("button", { name: "Sign in" }));
}

describe("sign-in", () => {
  it("leads an anonymous visitor to the page they asked for", async () => {
    const server = fakeApi({
      ...signedOut,
      ...overview,
      "POST /auth/login": { body: accountWith("Owner") },
    });
    const { router, user } = renderApp(`${workspacePath}/integrations`);

    await signIn(user);

    expect(await screen.findByText(/No data sources yet/)).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(`${workspacePath}/integrations`);
    expect(server.bodyOf("POST /auth/login")).toEqual({
      email: "alice@example.test",
      password: "a long password",
    });
  });

  it("shows a refusal and clears the password", async () => {
    fakeApi({
      ...signedOut,
      "POST /auth/login": problem(
        401,
        "Accounts.InvalidCredentials",
        "The email or password is not correct.",
      ),
    });
    const { user } = renderApp("/login");

    await user.click(await screen.findByRole("button", { name: "Show Password" }));
    expect(screen.getByLabelText("Password")).toHaveAttribute("type", "text");
    await signIn(user, "wrong");

    expect(await screen.findByRole("alert")).toHaveTextContent("not correct");
    expect(screen.getByLabelText("Password")).toHaveValue("");
    expect(screen.getByLabelText("Password")).toHaveAttribute("type", "password");
    expect(screen.getByLabelText("Email")).toHaveValue("alice@example.test");
    expect(screen.queryByText(/session has ended/)).not.toBeInTheDocument();
  });

  it("does not treat an unreachable server as signed out", async () => {
    fakeApi({ "GET /auth/me": { status: 503 } });
    const { router } = renderApp("/");

    expect(await screen.findByRole("button", { name: "Try again" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/");
  });

  it("asks to sign in again when the session ends, and forgets the data", async () => {
    const server = fakeApi({
      "GET /auth/me": { body: accountWith("Owner") },
      ...overview,
    });
    const { client } = renderApp(workspacePath);
    await screen.findByRole("heading", { name: "Overview" });
    server.routes[`GET ${workspacePath}/integrations`] = { status: 401 };

    await client.invalidateQueries({ queryKey: ["workspace"] });

    expect(await screen.findByText(/session has ended/)).toBeInTheDocument();
    expect(client.getQueryCache().findAll({ queryKey: ["workspace"] })).toHaveLength(0);
  });

  it("signs out and forgets the data", async () => {
    const server = fakeApi({
      "GET /auth/me": { body: accountWith("Owner") },
      ...overview,
      "POST /auth/logout": { status: 204 },
    });
    const { client, user } = renderApp(workspacePath);
    await screen.findByRole("heading", { name: "Overview" });

    await user.click(screen.getByRole("button", { name: "Sign out" }));

    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
    expect(server.count("POST /auth/logout")).toBe(1);
    expect(client.getQueryCache().findAll({ queryKey: ["workspace"] })).toHaveLength(0);
  });

  it("says so when signing out did not work", async () => {
    fakeApi({
      "GET /auth/me": { body: accountWith("Owner") },
      ...overview,
      "POST /auth/logout": { status: 500 },
    });
    const { user } = renderApp(workspacePath);

    await user.click(await screen.findByRole("button", { name: "Sign out" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "You are still signed in.",
    );
  });
});

describe("first setup", () => {
  async function fill(user: ReturnType<typeof renderApp>["user"]) {
    await user.type(
      await screen.findByLabelText("Setup code"),
      "ABCDE-FGHJK-MNPQR-STUVW",
    );
    await user.type(screen.getByLabelText("Your name"), "Alice");
    await user.type(screen.getByLabelText("Email"), "alice@example.test");
    await user.type(screen.getByLabelText("Password"), "a long password");
    await user.type(screen.getByLabelText("Workspace name"), "Platform team");
    await user.click(screen.getByRole("button", { name: "Save and continue" }));
  }

  it("creates the owner, signs in and shows what comes next", async () => {
    const server = fakeApi({
      ...signedOut,
      ...overview,
      "GET /auth/setup": { body: { available: true } },
      "POST /auth/setup": { status: 204 },
      "POST /auth/login": { body: accountWith("Owner") },
    });
    const { router, user } = renderApp("/");

    await fill(user);

    expect(
      await screen.findByText("At least one tested Prometheus or Loki"),
    ).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(workspacePath);
    expect(server.bodyOf("POST /auth/setup")).toEqual({
      code: "ABCDE-FGHJK-MNPQR-STUVW",
      displayName: "Alice",
      email: "alice@example.test",
      password: "a long password",
      workspaceName: "Platform team",
    });
    expect(
      JSON.stringify([Object.entries(localStorage), Object.entries(sessionStorage)]),
    ).not.toContain("password");
  });

  it("puts each refusal next to its field and keeps the input", async () => {
    fakeApi({
      ...signedOut,
      "GET /auth/setup": { body: { available: true } },
      "POST /auth/setup": problems(
        {
          code: "Accounts.InvalidSetupCode",
          description: "The setup code is not correct.",
        },
        { code: "Accounts.PasswordTooShort", description: "Use at least 20 characters." },
      ),
    });
    const { user } = renderApp("/setup");

    await fill(user);

    await waitFor(() => {
      expect(screen.getByLabelText("Setup code")).toHaveAccessibleDescription(
        /The setup code is not correct/,
      );
    });
    expect(screen.getByLabelText("Password")).toHaveAccessibleDescription(/at least 20/);
    expect(screen.getByLabelText("Your name")).toHaveValue("Alice");
  });

  it("asks for a short name when the workspace name has no Latin letters", async () => {
    const server = fakeApi({
      ...signedOut,
      ...overview,
      "GET /auth/setup": { body: { available: true } },
      "POST /auth/setup": ({ body }) =>
        (body as { workspaceSlug?: string }).workspaceSlug === undefined
          ? problem(400, "Workspaces.InvalidSlug", "Give a slug explicitly.")
          : { status: 204 },
      "POST /auth/login": { body: accountWith("Owner") },
    });
    const { user } = renderApp("/setup");
    await fill(user);

    await user.type(await screen.findByLabelText("Short name"), "my-team");
    await user.click(screen.getByRole("button", { name: "Save and continue" }));

    expect(
      await screen.findByText("At least one tested Prometheus or Loki"),
    ).toBeInTheDocument();
    expect(server.bodyOf("POST /auth/setup")).toMatchObject({ workspaceSlug: "my-team" });
  });

  it("is closed when there is an owner already", async () => {
    fakeApi(signedOut);
    renderApp("/setup");

    expect(
      await screen.findByRole("heading", { name: "Setup is finished" }),
    ).toBeInTheDocument();
    expect(screen.queryByLabelText("Setup code")).not.toBeInTheDocument();
  });
});

describe("your settings", () => {
  it("changes the password and empties the form", async () => {
    const server = fakeApi({
      "GET /auth/me": { body: accountWith("Viewer") },
      "POST /auth/change-password": problem(
        400,
        "Accounts.InvalidCurrentPassword",
        "The current password is not correct.",
      ),
    });
    const { client, user } = renderApp("/settings");
    const current = await screen.findByLabelText("Current password");
    await user.type(current, "old password");
    await user.type(screen.getByLabelText("New password"), "another password");
    await user.type(screen.getByLabelText("Repeat the new password"), "something else");
    const save = screen.getByRole("button", { name: "Change password" });

    await user.click(save);
    expect(
      await screen.findByText("The two new passwords are different."),
    ).toBeInTheDocument();
    expect(server.count("POST /auth/change-password")).toBe(0);

    await user.clear(screen.getByLabelText("Repeat the new password"));
    await user.type(screen.getByLabelText("Repeat the new password"), "another password");
    await user.click(save);
    expect(
      await screen.findByText("The current password is not correct."),
    ).toBeInTheDocument();

    server.routes["POST /auth/change-password"] = { status: 204 };
    await user.click(save);
    expect(await screen.findByText("Your password is changed.")).toBeInTheDocument();
    expect(current).toHaveValue("");
    expect(server.bodyOf("POST /auth/change-password")).toEqual({
      currentPassword: "old password",
      newPassword: "another password",
    });
    await waitFor(() => {
      expect(client.getMutationCache().getAll()).toHaveLength(0);
    });
  });

  it("remembers the appearance", async () => {
    fakeApi({ "GET /auth/me": { body: accountWith("Viewer") } });
    vi.stubGlobal("matchMedia", () => ({ matches: false }));
    const { user } = renderApp("/settings");

    await user.selectOptions(await screen.findByLabelText("Appearance"), "dark");

    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    expect(localStorage.getItem("opspilot.theme")).toBe("dark");
  });

  it("changes the theme from every page", async () => {
    fakeApi({ "GET /auth/me": { body: accountWith("Viewer") }, ...overview });
    setTheme("light");
    const { user } = renderApp(workspacePath);

    await user.click(await screen.findByRole("button", { name: "Use the dark theme" }));
    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    await user.click(screen.getByRole("button", { name: "Use the light theme" }));
    expect(document.documentElement).toHaveAttribute("data-theme", "light");
  });
});

describe("workspaces", () => {
  it("lets a person with several workspaces choose, and refuses the rest", async () => {
    const account = accountWith("Owner");
    account.workspaces.push({
      id: "other",
      name: "Second",
      slug: "second",
      role: "Viewer",
    });
    fakeApi({ "GET /auth/me": { body: account }, ...overview });
    const { client, router, user } = renderApp("/");

    const main = await screen.findByRole("main");
    expect(await within(main).findByRole("link", { name: /Second/ })).toBeInTheDocument();
    client.setQueryData(["workspace", "other", "ai-settings"], {});
    await user.click(within(main).getByRole("link", { name: /Platform team/ }));
    expect(router.state.location.pathname).toBe(workspacePath);
    expect(
      client.getQueryCache().findAll({ queryKey: ["workspace", "other"] }),
    ).toHaveLength(0);

    await act(() => router.navigate("/workspaces/unknown"));
    expect(
      await screen.findByRole("heading", { name: "Page not found" }),
    ).toBeInTheDocument();
  });
});
