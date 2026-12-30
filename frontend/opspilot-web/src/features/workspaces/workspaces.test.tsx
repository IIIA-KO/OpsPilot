import { screen, waitFor, within } from "@testing-library/react";
import { fakeApi, problem, type Reply } from "../../test/fakeApi";
import { accountWith, renderApp, workspacePath } from "../../test/renderApp";
import type { AuditEvent } from "./api";
import { dayBoundary, describeEvent, linkOf } from "./events";

const alice = accountWith("Owner").id;
const bob = "0193f0a0-0000-7000-8000-000000000102";
const membersPath = `${workspacePath}/members`;
const membersRoute = `GET ${membersPath}?page=1&pageSize=20`;
const member = (userId: string, displayName: string, role: string) => ({
  userId,
  displayName,
  email: `${displayName.toLowerCase()}@example.test`,
  role,
  isActive: true,
  joinedAt: "2026-12-01T10:00:00Z",
});
const page = (...items: unknown[]): Reply => ({
  body: { items, page: 1, pageSize: 20, totalCount: items.length },
});
const invitation = {
  id: "0193f0a0-0000-7000-8000-000000000301",
  email: "nina@example.test",
  role: "Member",
  invitedBy: "Alice",
  createdAt: "2026-12-29T10:00:00Z",
  expiresAt: "2027-01-05T10:00:00Z",
};

function people(role: "Owner" | "Admin" = "Owner") {
  return fakeApi({
    "GET /auth/me": { body: accountWith(role) },
    [membersRoute]: page(member(alice, "Alice", role), member(bob, "Bob", "Member")),
    [`GET ${workspacePath}/invitations`]: { body: { items: [] } },
  });
}

describe("people", () => {
  it("creates an invitation link that is shown once", async () => {
    const server = people();
    server.routes[`POST ${workspacePath}/invitations`] = {
      status: 201,
      body: { invitation, code: "ABCDE-FGHJK" },
    };
    const { client, user } = renderApp(`${workspacePath}/people`);

    await user.click(await screen.findByRole("button", { name: "Invite a person" }));
    await user.type(screen.getByLabelText("Email"), "nina@example.test");
    server.routes[`GET ${workspacePath}/invitations`] = { body: { items: [invitation] } };
    await user.click(screen.getByRole("button", { name: "Create the link" }));

    expect(await screen.findByLabelText("Invitation link")).toHaveValue(
      "http://localhost:3000/invite#ABCDE-FGHJK",
    );
    expect(server.bodyOf(`POST ${workspacePath}/invitations`)).toEqual({
      email: "nina@example.test",
      role: "Member",
    });
    await user.click(screen.getByRole("button", { name: "Copy link" }));
    expect(await navigator.clipboard.readText()).toContain("#ABCDE-FGHJK");
    await user.click(screen.getByRole("button", { name: "Close" }));

    expect(await screen.findByText("nina@example.test")).toBeInTheDocument();
    expect(screen.queryByDisplayValue(/ABCDE/)).not.toBeInTheDocument();
    const cached = client
      .getQueryCache()
      .getAll()
      .map((query) => query.state.data);
    expect(JSON.stringify(cached)).not.toContain("ABCDE");
    await waitFor(() => {
      expect(client.getMutationCache().getAll()).toHaveLength(0);
    });
  });

  it("puts a refusal next to the address", async () => {
    const server = people();
    server.routes[`POST ${workspacePath}/invitations`] = problem(
      409,
      "Workspaces.AlreadyMember",
      "The user is already a member of this workspace.",
    );
    const { user } = renderApp(`${workspacePath}/people`);

    await user.click(await screen.findByRole("button", { name: "Invite a person" }));
    await user.type(screen.getByLabelText("Email"), "bob@example.test");
    await user.click(screen.getByRole("button", { name: "Create the link" }));

    expect(await screen.findByText(/already a member/)).toBeInTheDocument();
    expect(screen.getByLabelText("Email")).toHaveAttribute("aria-invalid", "true");
  });

  it("changes a role only after it is confirmed", async () => {
    const server = people();
    server.routes[`PUT ${membersPath}/${bob}`] = { body: member(bob, "Bob", "Admin") };
    const { user } = renderApp(`${workspacePath}/people`);

    await user.selectOptions(await screen.findByLabelText("Role of Bob"), "Admin");
    expect(server.count(`PUT ${membersPath}/${bob}`)).toBe(0);
    await user.click(screen.getByRole("button", { name: "Cancel" }));
    expect(screen.getByLabelText("Role of Bob")).toHaveValue("Member");

    await user.selectOptions(screen.getByLabelText("Role of Bob"), "Admin");
    await user.click(screen.getByRole("button", { name: "Change role" }));

    await waitFor(() => {
      expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    });
    expect(server.bodyOf(`PUT ${membersPath}/${bob}`)).toEqual({ role: "Admin" });
    expect(server.count(membersRoute)).toBe(2);
  });

  it("shows why the last owner cannot be removed", async () => {
    const server = people();
    server.routes[`DELETE ${membersPath}/${alice}`] = problem(
      409,
      "Accounts.LastOwner",
      "A workspace needs at least one Owner.",
    );
    const { user } = renderApp(`${workspacePath}/people`);

    await user.click(await screen.findByRole("button", { name: "Remove Alice" }));
    await user.click(screen.getByRole("button", { name: "Remove" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("at least one Owner");
  });

  it("does not offer an admin what only an owner may do", async () => {
    const server = people("Admin");
    server.routes[membersRoute] = page(
      member(bob, "Bob", "Owner"),
      member(alice, "Alice", "Admin"),
    );
    renderApp(`${workspacePath}/people`);

    const own = await screen.findByLabelText("Role of Alice");
    expect(within(own).queryByRole("option", { name: "Owner" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Role of Bob")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Remove Bob" })).not.toBeInTheDocument();
  });

  it("is closed to members", async () => {
    const server = fakeApi({ "GET /auth/me": { body: accountWith("Member") } });
    renderApp(`${workspacePath}/people`);

    expect(await screen.findByText(/Only an owner or admin/)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "People" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Events" })).not.toBeInTheDocument();
    expect(server.count(membersRoute)).toBe(0);
  });
});

const event = (values: Partial<AuditEvent>): AuditEvent => ({
  id: "0193f0a0-0000-7000-8000-000000000401",
  action: "Workspace.Renamed",
  outcome: "Success",
  actorType: "User",
  actorUserId: alice,
  actorName: "Alice",
  resourceType: "Workspace",
  resourceId: "0193f0a0-0000-7000-8000-0000000001a1",
  resourceName: null,
  metadata: {},
  createdAt: "2026-12-29T10:00:00Z",
  ...values,
});

describe("events", () => {
  it("lists what happened and keeps the filter in the address", async () => {
    const all = `GET ${workspacePath}/audit-events?page=1&pageSize=50`;
    const filtered = `GET ${workspacePath}/audit-events?category=people&page=1&pageSize=50`;
    fakeApi({
      "GET /auth/me": { body: accountWith("Owner") },
      [`GET ${membersPath}?page=1&pageSize=100`]: page(member(alice, "Alice", "Owner")),
      [all]: page(event({ metadata: { previousName: "Old", name: "New" } })),
      [filtered]: page(),
    });
    const { router, user } = renderApp(`${workspacePath}/events`);

    const list = await screen.findByRole("list", { name: "Events" });
    expect(list).toHaveTextContent("Alice renamed the workspace from “Old” to “New”");
    await user.selectOptions(screen.getByLabelText("About"), "People");

    expect(await screen.findByText("Nothing matches this filter.")).toBeInTheDocument();
    expect(router.state.location.search).toBe("?category=people");
    await user.click(screen.getByRole("button", { name: "Clear" }));
    expect(await screen.findByRole("list", { name: "Events" })).toBeInTheDocument();
    expect(router.state.location.search).toBe("");
  });

  it("groups the events by the day of the reader", async () => {
    const at = (id: string, ...moment: [number, number, number, number, number]) =>
      event({ id, createdAt: new Date(...moment).toISOString() });
    fakeApi({
      "GET /auth/me": { body: accountWith("Owner") },
      [`GET ${membersPath}?page=1&pageSize=100`]: page(member(alice, "Alice", "Owner")),
      [`GET ${workspacePath}/audit-events?page=1&pageSize=50`]: page(
        at("e3", 2026, 11, 30, 23, 30),
        at("e2", 2026, 11, 30, 0, 30),
        at("e1", 2026, 11, 29, 23, 30),
      ),
    });
    renderApp(`${workspacePath}/events`);

    const days = await screen.findAllByRole("heading", { level: 2 });
    expect(days.map((day) => day.textContent)).toEqual([
      expect.stringContaining("30"),
      expect.stringContaining("29"),
    ]);
    expect(days.map((day) => day.parentElement?.querySelectorAll("time").length)).toEqual(
      [2, 1],
    );
  });

  it("describes people, deleted things and unknown actions", () => {
    const membership = { resourceType: "WorkspaceMembership", resourceName: "Bob" };

    expect(
      describeEvent(
        event({
          ...membership,
          action: "WorkspaceMembership.Created",
          actorUserId: bob,
          metadata: { userId: bob, role: "Viewer" },
        }),
      ),
    ).toBe("joined as Viewer");
    expect(
      describeEvent(
        event({
          ...membership,
          action: "WorkspaceMembership.Created",
          actorType: "System",
          actorUserId: null,
          metadata: { userId: bob, role: "Viewer" },
        }),
      ),
    ).toBe("added Bob as Viewer");
    expect(
      describeEvent(
        event({ action: "Integration.Deleted", resourceType: "Integration" }),
      ),
    ).toBe("deleted the integration that no longer exists");
    expect(describeEvent(event({ action: "Something.New" }))).toBe("Something.New");
  });

  it("links only to what still exists", () => {
    const investigation = { resourceType: "Investigation", resourceId: "i1" };

    expect(linkOf(event({ ...investigation, resourceName: "Slow" }), "/w")).toBe(
      "/w/investigations/i1",
    );
    expect(linkOf(event(investigation), "/w")).toBeUndefined();
  });

  it("covers whole days of the reader and ignores nonsense", () => {
    expect(dayBoundary("2026-12-29", "start")).toBe(new Date(2026, 11, 29).toISOString());
    expect(dayBoundary("2026-12-29", "end")).toBe(
      new Date(2026, 11, 29, 23, 59, 59, 999).toISOString(),
    );
    expect(dayBoundary("2026-99-99", "start")).toBe("");
    expect(dayBoundary("yesterday", "start")).toBe("");
  });
});

describe("workspace settings", () => {
  it("renames the workspace everywhere", async () => {
    const details = {
      id: workspacePath.split("/")[2],
      name: "Platform team",
      slug: "platform-team",
      createdAt: "2026-12-01T10:00:00Z",
    };
    const account = accountWith("Owner");
    const server = fakeApi({
      "GET /auth/me": { body: account },
      [`GET ${workspacePath}`]: { body: details },
      [`PUT ${workspacePath}`]: { body: { ...details, name: "Payments" } },
    });
    const { user } = renderApp(`${workspacePath}/settings`);

    const name = await screen.findByLabelText("Name");
    expect(screen.getByRole("button", { name: "Save" })).toBeDisabled();
    server.routes["GET /auth/me"] = {
      body: {
        ...account,
        workspaces: account.workspaces.map((item) => ({ ...item, name: "Payments" })),
      },
    };
    await user.clear(name);
    await user.type(name, "Payments");
    await user.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText("The new name is saved.")).toBeInTheDocument();
    expect(server.bodyOf(`PUT ${workspacePath}`)).toEqual({ name: "Payments" });
    expect((await screen.findAllByText("Payments")).length).toBeGreaterThan(0);
  });
});

describe("workspace switcher", () => {
  it("opens another workspace", async () => {
    const account = accountWith("Viewer");
    const second = {
      id: "0193f0a0-0000-7000-8000-0000000001a2",
      name: "Payments",
      slug: "payments",
      role: "Viewer",
    };
    fakeApi({
      "GET /auth/me": {
        body: { ...account, workspaces: [...account.workspaces, second] },
      },
    });
    const { router, user } = renderApp(workspacePath);

    await user.click(
      await screen.findByRole("button", {
        name: "Platform team Viewer, switch workspace",
      }),
    );
    await user.click(await screen.findByRole("menuitem", { name: /Payments/ }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe(`/workspaces/${second.id}`);
    });
    expect(
      await screen.findByRole("button", { name: "Payments Viewer, switch workspace" }),
    ).toBeInTheDocument();
  });
});
