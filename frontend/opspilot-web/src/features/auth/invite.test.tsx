import { screen, waitFor } from "@testing-library/react";
import { fakeApi, problem, type Reply } from "../../test/fakeApi";
import { accountWith, renderApp, workspaceId, workspacePath } from "../../test/renderApp";

const code = "ABCDE-FGHJK";
const preview: Reply = {
  body: {
    workspaceName: "Platform team",
    email: "Alice@example.test",
    role: "Viewer",
    invitedBy: "Olga",
    expiresAt: "2027-01-05T10:00:00Z",
  },
};
const signedOut = { "GET /auth/me": { status: 401 } };

describe("invitation", () => {
  it("creates the account, joins and signs in", async () => {
    const server = fakeApi({
      ...signedOut,
      "POST /auth/invitations/preview": preview,
      "POST /auth/invitations/register": { status: 204 },
      "POST /auth/login": { body: accountWith("Viewer") },
    });
    const { router, user } = renderApp(`/invite#${code}`);

    await user.type(await screen.findByLabelText("Your name"), "Alice");
    expect(router.state.location.hash).toBe("");
    expect(screen.getByText("Olga invited you as Viewer.")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Password"), "a long password");
    await user.click(screen.getByRole("button", { name: "Create the account and join" }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe(workspacePath);
    });
    expect(server.bodyOf("POST /auth/invitations/register")).toEqual({
      code,
      displayName: "Alice",
      password: "a long password",
    });
    expect(server.sent.map(({ route }) => route).join()).not.toContain(code);
    expect(localStorage).toHaveLength(0);
    expect(sessionStorage).toHaveLength(0);
  });

  it("asks an existing account to sign in, and then to join", async () => {
    const server = fakeApi({
      ...signedOut,
      "POST /auth/invitations/preview": preview,
      "POST /auth/invitations/register": problem(
        409,
        "Accounts.EmailTaken",
        "An account with this email exists.",
      ),
      "POST /auth/login": { body: { ...accountWith("Viewer"), workspaces: [] } },
      "POST /auth/invitations/accept": { body: { workspaceId } },
    });
    const { router, user } = renderApp(`/invite#${code}`);

    await user.type(await screen.findByLabelText("Your name"), "Alice");
    await user.type(screen.getByLabelText("Password"), "a long password");
    await user.click(screen.getByRole("button", { name: "Create the account and join" }));
    expect(await screen.findByText(/has an account already/)).toBeInTheDocument();
    await user.type(screen.getByLabelText("Password"), "a long password");
    await user.click(screen.getByRole("button", { name: "Sign in" }));
    server.routes["GET /auth/me"] = { body: accountWith("Viewer") };
    await user.click(await screen.findByRole("button", { name: "Join Platform team" }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe(workspacePath);
    });
    expect(server.bodyOf("POST /auth/invitations/accept")).toEqual({ code });
  });

  it("says that the account is ready when only the sign-in fails", async () => {
    fakeApi({
      ...signedOut,
      "POST /auth/invitations/preview": preview,
      "POST /auth/invitations/register": { status: 204 },
      "POST /auth/login": { status: 429 },
    });
    const { user } = renderApp(`/invite#${code}`);

    await user.type(await screen.findByLabelText("Your name"), "Alice");
    await user.type(screen.getByLabelText("Password"), "a long password");
    await user.click(screen.getByRole("button", { name: "Create the account and join" }));

    expect(await screen.findByText(/Your account is ready/)).toBeInTheDocument();
  });

  it("does not let another account use it", async () => {
    fakeApi({
      "GET /auth/me": {
        body: { ...accountWith("Owner"), email: "bob@example.test" },
      },
      "POST /auth/invitations/preview": preview,
      "POST /auth/logout": { status: 204 },
    });
    const { user } = renderApp(`/invite#${code}`);

    expect(await screen.findByText(/signed in as bob@example.test/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Join/ })).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Sign out and continue" }));

    expect(await screen.findByLabelText("Your name")).toBeInTheDocument();
  });

  it("says that a link does not work", async () => {
    fakeApi({
      ...signedOut,
      "POST /auth/invitations/preview": problem(
        400,
        "Invitations.Invalid",
        "The invitation link is not correct.",
      ),
    });
    renderApp(`/invite#${code}`);

    expect(await screen.findByRole("alert")).toHaveTextContent("is not correct");
  });

  it("explains itself without a link", async () => {
    const server = fakeApi(signedOut);
    renderApp("/invite");

    expect(await screen.findByText(/Open the full link/)).toBeInTheDocument();
    expect(server.count("POST /auth/invitations/preview")).toBe(0);
  });
});
