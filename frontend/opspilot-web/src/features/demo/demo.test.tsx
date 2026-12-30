import { act, screen, within } from "@testing-library/react";
import { fakeApi, problem, type Reply } from "../../test/fakeApi";
import { accountWith, renderApp, workspacePath } from "../../test/renderApp";
import type { Demo, DemoRun } from "./api";

const demoPath = `${workspacePath}/demo`;
const get = `GET ${demoPath}`;
const serverTime = new Date("2026-03-01T12:00:00Z");

const run: DemoRun = {
  id: "run1",
  incidentId: "database-timeout",
  startedAt: "2026-03-01T11:58:00Z",
  readyAt: "2026-03-01T12:01:00Z",
  endsAt: "2026-03-01T12:03:00Z",
  investigationId: null,
};

const state: Demo = {
  mode: "Live",
  incidents: [
    {
      id: "latency-spike",
      name: "Latency spike",
      service: "api-gateway",
      summary: "Requests become slow.",
      symptoms: "Pages take long to load.",
      whatHappens: "A slow dependency.",
      durationSeconds: 300,
      recording: null,
    },
    {
      id: "database-timeout",
      name: "Database timeout",
      service: "inventory-service",
      summary: "Orders fail.",
      symptoms: "Customers see an error at checkout.",
      whatHappens: "The connection pool is used up.",
      durationSeconds: 300,
      recording: null,
    },
  ],
  run: null,
  nextStartAt: null,
  services: [
    {
      name: "api-gateway",
      requestsPerMinute: 120,
      errorPercent: 0,
      p95Milliseconds: 180,
    },
  ],
  errorLogs: [
    { time: "2026-03-01T11:59:00Z", service: "inventory-service", message: "<b>x</b>" },
  ],
  investigationsLeftToday: 5,
};

const running: Demo = { ...state, run, nextStartAt: "2026-03-01T12:11:00Z" };

// The clock of the visitor is wrong on purpose: only the Date header tells the time.
const answer = (body: Demo): Reply => ({
  body,
  headers: { Date: serverTime.toUTCString() },
});

const visitor = { "GET /auth/me": { body: accountWith("Member", true) } };

describe("demo sign-in", () => {
  const signedOut = {
    "GET /auth/me": { status: 401 },
    "GET /auth/setup": { body: { available: true, demo: true } },
  };

  it("LoginPage_ShouldSignInWithOneButton_WhenDemoMode", async () => {
    const server = fakeApi({
      ...signedOut,
      "POST /auth/demo": { body: accountWith("Member", true) },
      [get]: answer(state),
    });
    const { router, user } = renderApp("/");

    await user.click(await screen.findByRole("button", { name: "Try the demo" }));

    expect(await screen.findByRole("heading", { name: "Demo" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(demoPath);
    expect(server.count("POST /auth/demo")).toBe(1);
  });

  it("LoginPage_ShouldHidePasswordForm_WhenDemoMode", async () => {
    fakeApi(signedOut);
    renderApp("/login");

    expect(await screen.findByText(/made-up data only/)).toBeInTheDocument();
    expect(screen.queryByLabelText("Password")).not.toBeInTheDocument();
  });

  it.each([
    [problem(409, "Demo.NotPrepared", "Not prepared."), /not ready yet/],
    [{ status: 429 }, /Too many requests/],
  ])("LoginPage_ShouldExplain_WhenDemoSignInIsRefused %#", async (reply, text) => {
    fakeApi({ ...signedOut, "POST /auth/demo": reply });
    const { user } = renderApp("/login");

    await user.click(await screen.findByRole("button", { name: "Try the demo" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(text);
  });

  it("InvitePage_ShouldGoToSignInWithoutAsking_WhenDemoMode", async () => {
    const server = fakeApi(signedOut);
    renderApp("/invite#code=abc");

    expect(
      await screen.findByRole("button", { name: "Try the demo" }),
    ).toBeInTheDocument();
    expect(server.count("POST /auth/invitations/preview")).toBe(0);
  });

  it("SetupPage_ShouldGoToSignIn_WhenDemoMode", async () => {
    fakeApi(signedOut);
    renderApp("/setup");

    expect(
      await screen.findByRole("button", { name: "Try the demo" }),
    ).toBeInTheDocument();
  });
});

describe("demo page", () => {
  it("DemoRoute_ShouldShowNotFound_WhenNotDemoMode", async () => {
    const server = fakeApi({ "GET /auth/me": { body: accountWith("Owner") } });
    renderApp(demoPath);

    expect(
      await screen.findByRole("heading", { name: "Page not found" }),
    ).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Demo" })).not.toBeInTheDocument();
    expect(screen.queryByText("Demo: made-up data")).not.toBeInTheDocument();
    expect(server.count(get)).toBe(0);
  });

  it("DemoPage_ShouldShowLabelMenuAndTelemetry_WhenDemoMode", async () => {
    fakeApi({ ...visitor, [get]: answer(state) });
    renderApp(demoPath);

    expect(
      await screen.findByRole("rowheader", { name: "api-gateway" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Demo: made-up data")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Demo" })).toBeInTheDocument();
    expect(screen.getByText("<b>x</b>")).toBeInTheDocument();
    expect(screen.getByText("No incident yet. Start one below.")).toBeInTheDocument();
  });

  it("DemoPage_ShouldStartIncidentAndMoveFocus_WhenStartIsUsed", async () => {
    const server = fakeApi({
      ...visitor,
      [get]: answer(state),
      [`POST ${demoPath}/incidents/database-timeout/start`]: answer(running),
    });
    const { user } = renderApp(demoPath);
    server.routes[get] = answer(state);

    await user.click(
      await screen.findByRole("button", { name: "Start Database timeout" }),
    );

    expect(
      await screen.findByText(/You can start the next incident in/),
    ).toHaveTextContent("Database timeout is running.");
    expect(screen.getByRole("button", { name: "Start Latency spike" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Investigate" })).toBeDisabled();
    expect(screen.getByRole("heading", { name: "Current incident" })).toHaveFocus();
  });

  it("DemoPage_ShouldAnnounceReadyByServerTime_WhenReadyAtPasses", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    fakeApi({ ...visitor, [get]: answer(running) });
    renderApp(demoPath);
    expect(await screen.findByText("Can be investigated in 1:00")).toBeInTheDocument();

    fakeApi({
      ...visitor,
      [get]: {
        body: running,
        headers: { Date: new Date("2026-03-01T12:01:05Z").toUTCString() },
      },
    });
    await act(() => vi.advanceTimersByTimeAsync(6_000));

    expect(await screen.findByText(/The telemetry is ready/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Investigate" })).toBeEnabled();
    vi.useRealTimers();
  });

  it("DemoPage_ShouldStayReady_WhenTheServerTimeMovesByLessThanAHeaderStep", async () => {
    const at = (time: string): Reply => ({
      body: { ...running, run: { ...run, readyAt: "2026-03-01T12:00:00Z" } },
      headers: { Date: new Date(time).toUTCString() },
    });
    const server = fakeApi({ ...visitor, [get]: at("2026-03-01T12:00:00Z") });
    const { client } = renderApp(demoPath);
    expect(await screen.findByText(/You can investigate now/)).toBeInTheDocument();
    server.routes[get] = at("2026-03-01T11:59:59Z");

    await act(() => client.invalidateQueries({ queryKey: ["workspace"] }));
    await act(() => new Promise((done) => setTimeout(done, 1_100)));

    expect(screen.getByRole("button", { name: "Investigate" })).toBeEnabled();
  });

  const ready: Demo = {
    ...running,
    run: { ...run, readyAt: "2026-03-01T11:59:00Z" },
  };

  it("DemoPage_ShouldGoToInvestigation_WhenInvestigateIsUsed", async () => {
    const server = fakeApi({
      ...visitor,
      [get]: answer(ready),
      [`POST ${demoPath}/runs/run1/investigate`]: { status: 202, body: { id: "inv1" } },
    });
    const { router, user } = renderApp(demoPath);

    await user.click(await screen.findByRole("button", { name: "Investigate" }));

    await vi.waitFor(() => {
      expect(router.state.location.pathname).toBe(`${workspacePath}/investigations/inv1`);
    });
    expect(server.count(`POST ${demoPath}/runs/run1/investigate`)).toBe(1);
  });

  it("DemoPage_ShouldOfferTheInvestigation_WhenRunEndedAndHasOne", async () => {
    fakeApi({
      ...visitor,
      [get]: answer({
        ...state,
        investigationsLeftToday: 0,
        run: { ...run, endsAt: "2026-03-01T11:59:30Z", investigationId: "inv1" },
      }),
    });
    renderApp(demoPath);

    expect(
      await screen.findByRole("link", { name: "Open the investigation" }),
    ).toHaveAttribute("href", `${workspacePath}/investigations/inv1`);
    expect(screen.queryByText(/You can still investigate/)).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Investigate" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Start Latency spike" })).toBeEnabled();
  });

  it("DemoPage_ShouldBlockOnlyInvestigate_WhenNoneLeftToday", async () => {
    fakeApi({
      ...visitor,
      [get]: answer({ ...ready, nextStartAt: null, investigationsLeftToday: 0 }),
    });
    renderApp(demoPath);

    expect(
      await screen.findByText(/No investigations are left for today\. You can/),
    ).toBeInTheDocument();
    expect(screen.queryByText(/You can investigate now/)).not.toBeInTheDocument();
    expect(screen.getByText(/ready, but no investigations are left/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Investigate" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Start Latency spike" })).toBeEnabled();
  });

  it.each([
    [problem(429, "Demo.DailyLimitReached", "Limit."), /left for today/],
    [problem(404, "Demo.RunNotFound", "Gone."), /started a new incident/],
    [problem(409, "Demo.NotReady", "Early."), /not ready yet/],
    [{ status: 429, headers: { "Retry-After": "30" } }, /again in 30 seconds/],
  ])("DemoPage_ShouldExplain_WhenInvestigateIsRefused %#", async (reply, text) => {
    fakeApi({
      ...visitor,
      [get]: answer(ready),
      [`POST ${demoPath}/runs/run1/investigate`]: reply,
    });
    const { user } = renderApp(demoPath);

    await user.click(await screen.findByRole("button", { name: "Investigate" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(text);
  });

  it("DemoPage_ShouldRefreshAndExplain_WhenAnotherVisitorWasFirst", async () => {
    const server = fakeApi({ ...visitor, [get]: answer(state) });
    server.routes[`POST ${demoPath}/incidents/latency-spike/start`] = () => {
      server.routes[get] = answer(running);

      return problem(409, "Demo.IncidentRunning", "Running.");
    };
    const { user } = renderApp(demoPath);

    await user.click(await screen.findByRole("button", { name: "Start Latency spike" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Another visitor started an incident first.",
    );
    expect(await screen.findByText("Database timeout: running")).toBeInTheDocument();
  });

  it("DemoPage_ShouldSayShopUnreachable_WhenFirstLoadFails", async () => {
    const server = fakeApi({
      ...visitor,
      [get]: problem(503, "Demo.Unavailable", "Internal detail."),
    });
    const { user } = renderApp(demoPath);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The sample shop cannot be reached",
    );
    server.routes[get] = answer(state);
    await user.click(screen.getByRole("button", { name: "Try again" }));

    expect(await screen.findByRole("table")).toBeInTheDocument();
  });

  it("DemoPage_ShouldRecoverByItself_WhenFirstLoadFails", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const server = fakeApi({
      ...visitor,
      [get]: problem(503, "Demo.Unavailable", "Internal detail."),
    });
    renderApp(demoPath);
    const alert = await screen.findByRole("alert");

    await act(() => vi.advanceTimersByTimeAsync(16_000));
    expect(server.count(get)).toBe(2);
    expect(screen.getByRole("alert")).toBe(alert);

    server.routes[get] = answer(state);
    await act(() => vi.advanceTimersByTimeAsync(16_000));

    expect(await screen.findByRole("table")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    vi.useRealTimers();
  });

  it("DemoPage_ShouldKeepDataAndMarkIt_WhenALaterReadFails", async () => {
    const server = fakeApi({ ...visitor, [get]: answer(state) });
    const { client } = renderApp(demoPath);
    await screen.findByRole("table");
    server.routes[get] = problem(503, "Demo.Unavailable", "Internal detail.");

    await act(() => client.invalidateQueries({ queryKey: ["workspace"] }));

    expect(await screen.findByText(/This may be out of date/)).toHaveTextContent(
      "The sample shop cannot be reached",
    );
    expect(screen.getByRole("table")).toBeInTheDocument();
  });

  it("DemoPage_ShouldMarkOnlyLargeChanges_WhenReadingsChange", async () => {
    const server = fakeApi({ ...visitor, [get]: answer(state) });
    const { client } = renderApp(demoPath);
    await screen.findByRole("table");
    server.routes[get] = answer({
      ...state,
      services: [
        {
          name: "api-gateway",
          requestsPerMinute: 122,
          errorPercent: 12,
          p95Milliseconds: 180,
        },
      ],
    });

    await act(() => client.invalidateQueries({ queryKey: ["workspace"] }));

    const row = screen.getByRole("row", { name: /api-gateway/ });
    expect(await within(row).findByText(", went up")).toBeInTheDocument();
    expect(within(row).getAllByText(/went (up|down)/)).toHaveLength(1);
  });
});

describe("recorded demo", () => {
  const recorded: Demo = {
    ...state,
    mode: "Recorded",
    services: [],
    errorLogs: [],
    investigationsLeftToday: 0,
    incidents: state.incidents.map((incident, index) => ({
      ...incident,
      recording: {
        investigationId: `inv${String(index + 1)}`,
        model: "model-one",
        recordedAt: "2026-02-03T10:00:00Z",
      },
    })),
  };

  it("DemoPage_ShouldOpenEachRecording_WithItsModelAndDate", async () => {
    fakeApi({ ...visitor, [get]: answer(recorded) });
    renderApp(demoPath);

    expect(
      await screen.findByRole("link", {
        name: "Open the investigation of Database timeout",
      }),
    ).toHaveAttribute("href", `${workspacePath}/investigations/inv2`);
    expect(screen.getByText(/exactly as OpsPilot wrote them/)).toBeInTheDocument();
    expect(screen.getAllByText(/Recorded on .*2026 with model-one/)).toHaveLength(2);
    expect(screen.queryByRole("button", { name: /Start|Investigate/ })).toBeNull();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.queryByText(/left today/)).not.toBeInTheDocument();
  });

  it.each(["/investigations", ""])(
    "Page%s_ShouldNameTheIncident_WhenTitlesHoldOnlyATime",
    async (page) => {
      const item = {
        title: "Problem reported at 12:35 UTC",
        description: null,
        status: "completed",
        createdAt: "2026-02-03T10:00:00Z",
        context: null,
      };
      const list = {
        body: {
          items: [
            { ...item, id: "inv1" },
            { ...item, id: "inv2" },
          ],
          totalCount: 2,
        },
      };
      fakeApi({
        ...visitor,
        [get]: answer(recorded),
        [`GET ${workspacePath}/investigations?page=1&pageSize=20`]: list,
        [`GET ${workspacePath}/investigations?pageSize=8`]: list,
        [`GET ${workspacePath}/integrations`]: { body: [] },
        [`GET ${workspacePath}/ai-settings`]: {
          body: { analysisEnabled: false, defaultProviderId: null },
        },
        [`GET ${workspacePath}/ai-providers`]: { body: [] },
      });
      renderApp(`${workspacePath}${page}`);

      expect(await screen.findByText("Latency spike")).toBeInTheDocument();
      expect(screen.getByText("Database timeout")).toBeInTheDocument();
      expect(screen.queryByText(item.title)).not.toBeInTheDocument();
      expect(screen.queryByLabelText("Search by title")).not.toBeInTheDocument();
    },
  );

  it("DemoPage_ShouldNotAskAgain_WhenItShowsRecordings", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const server = fakeApi({ ...visitor, [get]: answer(recorded) });
    renderApp(demoPath);
    await screen.findByRole("heading", { name: "Choose an incident" });

    await act(() => vi.advanceTimersByTimeAsync(30_000));

    expect(server.count(get)).toBe(1);
    vi.useRealTimers();
  });
});

describe("demo mode leaves no action that the API refuses", () => {
  const data = {
    [`GET ${workspacePath}/investigations?pageSize=8`]: {
      body: { items: [], page: 1, pageSize: 8, totalCount: 0 },
    },
    [`GET ${workspacePath}/investigations?page=1&pageSize=20`]: {
      body: { items: [], page: 1, pageSize: 20, totalCount: 0 },
    },
    [`GET ${workspacePath}/integrations`]: { body: { items: [] } },
    [`GET ${workspacePath}/ai-providers`]: { body: { items: [] } },
    [`GET ${workspacePath}/ai-settings`]: {
      body: {
        analysisEnabled: true,
        defaultProviderId: null,
        evidenceRequestsEnabled: false,
      },
    },
  };
  const owner = {
    "GET /auth/me": { body: accountWith("Owner", true) },
    [get]: answer(state),
    ...data,
  };

  it("Overview_ShouldPointToTheDemoPage_WhenDemoModeEvenForAnOwner", async () => {
    fakeApi(owner);
    renderApp(workspacePath);

    expect(await screen.findByRole("link", { name: "Demo page" })).toBeInTheDocument();
    expect(screen.queryByText("Finish the setup")).not.toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "New investigation" }),
    ).not.toBeInTheDocument();
    for (const name of ["People", "Events", "Workspace settings"]) {
      expect(screen.queryByRole("link", { name })).not.toBeInTheDocument();
    }
  });

  it.each([
    ["integrations", "No data sources yet.", "Add"],
    [
      "ai-settings",
      "The demo only reads. These settings cannot be changed.",
      "Add provider",
    ],
    ["investigations/new", /investigations start from the/, "New"],
    ["people", "This page is not part of the demo.", "Add"],
  ])("Page_ShouldOfferNoChange_WhenDemoMode %s", async (path, text, action) => {
    fakeApi(owner);
    renderApp(`${workspacePath}/${path}`);

    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: action })).not.toBeInTheDocument();
  });

  it("AnalysisPage_ShouldExplainTheMissingAI_WhenTheDemoShowsRecordings", async () => {
    fakeApi({ ...owner, [get]: answer({ ...state, mode: "Recorded" }) });
    renderApp(`${workspacePath}/ai-settings`);

    expect(
      await screen.findByText(/shows recordings, so no AI is connected/),
    ).toBeInTheDocument();
  });

  it("UserSettingsPage_ShouldHidePasswordChange_WhenDemoMode", async () => {
    fakeApi(owner);
    renderApp("/settings");

    expect(await screen.findByLabelText("Appearance")).toBeInTheDocument();
    expect(screen.queryByText("Change password")).not.toBeInTheDocument();
  });
});
