import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import type { WorkspaceRole } from "../auth/session";
import { fakeApi, problem, type Reply } from "../../test/fakeApi";
import {
  investigation,
  logDetails,
  logItem,
  metricItem,
  rcaDocument,
  result,
  root,
  summaryOf,
} from "../../test/investigation";
import { accountWith, renderApp, workspacePath } from "../../test/renderApp";
import type { Evidence, Investigation } from "./api";
import { escapeMarkdown, fileName, toMarkdown } from "./rcaMarkdown";

const one = `${root}/inv1`;
const list = (items: unknown[], totalCount = items.length): Reply => ({
  body: { items, page: 1, pageSize: 20, totalCount },
});
const source = {
  id: "i1",
  name: "Production logs",
  provider: "loki",
  status: "active",
  authenticationConfigured: false,
  lastValidatedAt: null,
  createdAt: "2026-12-29T10:00:00Z",
};
const collection = {
  integrationId: "i1",
  source: "Loki",
  signal: "error-logs",
  outcome: "collected",
  error: null,
  itemCount: 2,
  withheldCount: 0,
  isTruncated: false,
  collectedAt: "2026-12-29T15:00:07Z",
};

const evidenceText = [
  "The pool was full.",
  "",
  "> Evidence 1: inventory error log [E1]",
  "> Source: Loki",
  "> Time: 2026-12-29 14:30:00 UTC",
  '> Message: "no `free` <b>connection</b> E1"',
].join("\n");

function serverWith(
  current: Investigation = investigation,
  role: WorkspaceRole = "Owner",
  versions = 1,
) {
  const results = Array.from({ length: versions }, (_, index) => summaryOf(index + 1));

  return fakeApi({
    "GET /auth/me": { body: accountWith(role) },
    [`GET ${root}?page=1&pageSize=20`]: list([current]),
    [`GET ${one}`]: { body: current },
    [`GET ${one}/evidence-collections`]: { body: { items: [collection] } },
    [`GET ${one}/evidence-requests`]: { body: { items: [] } },
    [`GET ${one}/ai-requests`]: { body: { items: [] } },
    [`GET ${one}/analysis-runs`]: { body: { items: [] } },
    [`GET ${one}/results`]: {
      body: {
        mainVersion: current.status === "completed" ? 1 : null,
        items: current.status === "completed" ? results : [],
      },
    },
    [`GET ${one}/results/1`]: { body: result },
    [`GET ${one}/results/2`]: {
      body: {
        ...result,
        version: 2,
        analysis: { ...result.analysis, summary: "The second opinion." },
      },
    },
    [`GET ${one}/evidence`]: { body: { items: [logItem, metricItem] } },
    [`GET ${one}/evidence/ev-log`]: { body: logDetails },
    [`GET ${one}/rca-document`]: problem(404, "RcaDocuments.NotFound", "None."),
    [`GET ${workspacePath}/integrations`]: { body: { items: [source] } },
    [`GET ${workspacePath}/ai-settings`]: {
      body: {
        analysisEnabled: true,
        defaultProviderId: "p1",
        evidenceRequestsEnabled: true,
      },
    },
    [`GET ${workspacePath}/ai-providers`]: {
      body: {
        items: [
          {
            id: "p1",
            name: "Claude",
            provider: "anthropic",
            model: "claude-sonnet-5-6",
            consented: true,
          },
          {
            id: "p2",
            name: "Not allowed",
            provider: "anthropic",
            model: "other",
            consented: false,
          },
        ],
      },
    },
  });
}

describe("the list of investigations", () => {
  it("keeps the filter in the address when an investigation is opened", async () => {
    const server = serverWith();
    server.routes[`GET ${root}?search=orders&status=completed&page=1&pageSize=20`] = list(
      [investigation],
    );
    server.routes[`GET ${root}?status=completed&page=1&pageSize=20`] = list([
      investigation,
    ]);
    const { router, user } = renderApp(root);

    await user.selectOptions(
      await screen.findByLabelText("Filter by status"),
      "Completed",
    );
    await user.type(screen.getByLabelText("Search by title"), "orders");
    await waitFor(() => {
      expect(router.state.location.search).toBe("?status=completed&search=orders");
    });
    await user.click(await screen.findByRole("link", { name: /Orders fail with 502/ }));

    expect(router.state.location.pathname).toBe(one);
    expect(router.state.location.search).toBe("?search=orders&status=completed");
  });
});

describe("a new investigation", () => {
  it("sends the same request after a lost answer", async () => {
    const server = serverWith();
    server.routes[`POST ${root}`] = problem(500, "General.Failure", "Failed.");
    const { router, user } = renderApp(`${root}/new`);
    const start = await screen.findByRole("button", { name: "Start the investigation" });

    await user.click(start);
    expect(await screen.findByLabelText("What is going wrong?")).toBeInvalid();
    expect(screen.getByLabelText("Title")).toBeInvalid();
    expect(server.count(`POST ${root}`)).toBe(0);

    await user.type(screen.getByLabelText("Title"), "Orders fail with 502");
    await user.type(screen.getByLabelText("What is going wrong?"), "An error page.");
    await user.type(screen.getByLabelText(/What bad effect/), "Customers cannot buy.");
    await user.click(screen.getByLabelText("Last 15 minutes"));
    await user.click(start);
    await screen.findByRole("alert");
    server.routes[`POST ${root}`] = { status: 202, body: { id: "inv1" } };
    await user.click(start);

    await waitFor(() => {
      expect(router.state.location.pathname).toBe(one);
    });
    const [first, second] = server.sent.filter(({ route }) => route === `POST ${root}`);
    expect(first?.idempotencyKey).toMatch(/^[0-9a-f]{32}$/);
    expect(second?.idempotencyKey).toBe(first?.idempotencyKey);
    expect(second?.body).toEqual(first?.body);
    const body = second?.body as { timeRange: { from: string; to: string } };
    expect(body).toMatchObject({
      title: "Orders fail with 502",
      description: "An error page.",
      impact: "Customers cannot buy.",
      integrationIds: ["i1"],
    });
    expect(Date.parse(body.timeRange.to) - Date.parse(body.timeRange.from)).toBe(900_000);
  });

  it("refuses an exact time of more than 24 hours", async () => {
    const server = serverWith();
    const { user } = renderApp(`${root}/new`);
    await user.type(await screen.findByLabelText("Title"), "Slow");
    await user.type(screen.getByLabelText("What is going wrong?"), "Pages load slowly.");
    await user.click(screen.getByLabelText("Exact time"));
    expect(screen.getByLabelText("From")).not.toHaveValue("");
    fireEvent.change(screen.getByLabelText("From"), {
      target: { value: "2026-01-01T10:00" },
    });
    fireEvent.change(screen.getByLabelText("To"), {
      target: { value: "2026-01-02T10:01" },
    });
    await user.click(screen.getByRole("button", { name: "Start the investigation" }));

    expect(await screen.findByText("Choose at most 24 hours.")).toBeVisible();
    expect(server.count(`POST ${root}`)).toBe(0);
  });
});

describe("an investigation", () => {
  it("shows evidence while it runs and the analysis when it ends", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      const server = serverWith({
        ...investigation,
        status: "running",
        completedAt: null,
      });
      server.routes[`GET ${one}/ai-requests`] = {
        body: {
          items: [
            {
              id: "s1",
              purpose: "analysis",
              model: result.model,
              evidenceCount: 2,
              createdAt: investigation.createdAt,
            },
          ],
        },
      };
      renderApp(one);

      expect(await screen.findByText("The AI is working on it")).toBeVisible();
      expect(screen.getByText("Many orders end with an error page.")).toBeVisible();
      expect(
        await screen.findByText(
          "claude-sonnet-5-6 reads 2 items and writes the analysis",
        ),
      ).toBeVisible();
      expect(await screen.findByText("120 ms to 240 ms")).toBeInTheDocument();
      expect(server.count(`GET ${one}/results`)).toBe(0);

      const done = serverWith();
      await vi.advanceTimersByTimeAsync(2_100);

      expect(await screen.findByText("Most likely cause")).toBeVisible();
      const polls = done.count(`GET ${one}`);
      await vi.advanceTimersByTimeAsync(10_000);
      expect(done.count(`GET ${one}`)).toBe(polls);
    } finally {
      vi.useRealTimers();
    }
  });

  it("links every claim to its evidence and shows telemetry as text", async () => {
    serverWith();
    const { router, user } = renderApp(one);
    const summary = await screen.findByText(/Orders fail because the pool is full/);

    expect(summary).toHaveTextContent("E9 is not a name.");
    await user.click(within(summary).getByRole("button", { name: "Show evidence E1" }));

    const details = await screen.findByRole("region", { name: "Selected evidence" });
    expect(
      await within(details).findByText("no connection <b>available</b> after 30 s"),
    ).toBeVisible();
    expect(router.state.location.search).toBe("?evidence=ev-log");
    expect(screen.getByText("E3")).toHaveTextContent("(removed)");
    expect(screen.getByText("High to Medium: Only one source.")).toBeVisible();
    expect(screen.getByText("Read 2 of 3 evidence items")).toBeVisible();
  });

  it("says what happened at a point of the time strip", async () => {
    serverWith();
    const { user } = renderApp(one);
    const strip = await screen.findByRole("region", { name: "Timeline of the evidence" });
    const [mark] = await within(strip).findAllByRole("button", {
      name: /UTC\. .*pool/i,
    });
    const line = within(strip).getAllByRole("button", { hidden: true })[0];
    if (mark === undefined || line === undefined) {
      throw new Error("The strip is empty.");
    }

    await user.hover(line);
    expect(within(strip).getByText("1×")).toBeVisible();
    expect(within(strip).getByText(/UTC, 1 line$/)).toBeVisible();

    await user.unhover(line);
    expect(within(strip).queryByText("1×")).not.toBeInTheDocument();

    act(() => {
      mark.focus();
    });
    expect(await within(strip).findByText(/:\d\d UTC$/)).toBeVisible();
    await user.keyboard("{Escape}");
    expect(within(strip).queryByText(/:\d\d UTC$/)).not.toBeInTheDocument();
  });

  it("leads from the reported problem to the cause, the fixes and what is missing", async () => {
    serverWith();
    const { router, user } = renderApp(`${one}?version=1`);
    const sections = await screen.findByRole("navigation", {
      name: "Sections of the analysis",
    });

    expect(
      within(sections)
        .getAllByRole("link")
        .map((link) => link.textContent),
    ).toEqual([
      "Problem and result",
      "Cause chain",
      "Impact",
      "Fixes 0",
      "What is missing 1",
      "Other possible causes 1",
      "What the evidence shows 1",
    ]);
    for (const link of within(sections).getAllByRole("link")) {
      const target = link.getAttribute("href")?.slice(1) ?? "";
      expect(document.getElementById(target)).toBeInTheDocument();
    }

    expect(screen.getByText("Many orders end with an error page.")).toBeVisible();
    expect(screen.getByText("Customers cannot buy.")).toBeVisible();
    expect(screen.getByText(/The AI proposes no fix/)).toBeVisible();
    expect(screen.getByRole("heading", { name: "Check next" })).toBeVisible();
    await user.click(within(sections).getByRole("link", { name: "Cause chain" }));
    expect(router.state.location.search).toBe("?version=1");
  });

  it("names the cause next to the result and offers the RCA as the next step", async () => {
    serverWith();
    renderApp(one);
    const heading = await screen.findByRole("heading", { name: "Result" });
    const section = heading.closest("section");
    if (section === null) {
      throw new Error("The result has no section.");
    }

    expect(
      within(section).getByText(result.analysis.hypotheses[0]?.title ?? "missing"),
    ).toBeVisible();
    expect(within(section).getByText(/confidence$/)).toBeVisible();
    expect(await screen.findByRole("link", { name: "Write the RCA" })).toHaveAttribute(
      "href",
      `${one}/rca`,
    );
  });

  it("still shows the evidence when the outcome of the queries does not load", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/evidence-collections`] = problem(403, "Denied", "Denied.");
    renderApp(`${one}/evidence`);

    expect(
      await screen.findByText(/The outcome of the queries is not shown/),
    ).toBeVisible();
    expect((await screen.findAllByText("120 ms to 240 ms")).length).toBeGreaterThan(0);
  });

  it("closes the chosen evidence with Escape", async () => {
    serverWith();
    const { router, user } = renderApp(`${one}/evidence?evidence=ev-log`);
    await screen.findByRole("button", { name: /Close/ });
    await user.keyboard("{Escape}");

    expect(router.state.location.search).toBe("");
  });

  describe("the list of evidence", () => {
    const line = (id: string, second: number, summary: string | null): Evidence => ({
      ...logItem,
      id,
      summary,
      timestamp: `2026-12-29T14:30:${String(second).padStart(2, "0")}Z`,
    });
    const pool = "Error from inventory: no connection";
    const order = "Error from orders: inventory answered 503";
    const items = [
      {
        ...line("change", 1, "Information from inventory: pool changed from 50 to 5"),
        signal: "logs",
      },
      line("pool-1", 11, pool),
      line("order-1", 12, order),
      line("pool-2", 26, pool),
      line("order-2", 27, order),
      line("pool-3", 41, pool),
      line("empty-1", 42, null),
      line("empty-2", 43, null),
      metricItem,
      { ...line("order-2-again", 27, order), requestId: "r1", signal: "logs" },
    ];
    const open = (search = "") => {
      const server = serverWith();
      server.routes[`GET ${one}/evidence`] = { body: { items } };
      server.routes[`GET ${one}/evidence/pool-2`] = {
        body: { ...logDetails, id: "pool-2" },
      };
      server.routes[`GET ${one}/results/1`] = {
        body: {
          ...result,
          analysis: {
            ...result.analysis,
            findings: [
              {
                title: "Pool",
                description: "Smaller.",
                importance: "High",
                evidenceIds: ["change", "pool-2"],
              },
            ],
            evidenceNames: { E1: "change", E2: "pool-1", E3: "pool-2", E4: "order-1" },
          },
        },
      };

      return renderApp(`${one}/evidence${search}`);
    };
    const row = (name: RegExp) => screen.findByRole("button", { name });

    it("shows a line that repeats once, also when others come between", async () => {
      const { router, user } = open();
      const repeated = await row(/Error log inventory.*no connection.*3 times/);

      expect(repeated).toHaveTextContent("last at 14:30:41");
      expect(await row(/Error log orders.*2 times/)).toBeVisible();
      expect(screen.getByRole("status")).toHaveTextContent("9 items, 6 different");
      expect(repeated).toHaveAttribute("aria-expanded", "false");

      await user.click(repeated);
      await user.click(await row(/^14:30:26/));

      expect(router.state.location.search).toBe("?evidence=pool-2");
      expect(repeated).toHaveAttribute("aria-expanded", "true");
    });

    it("counts a line that the AI asked for again only once", async () => {
      open();

      expect(await row(/Error log orders.*2 times/)).toBeVisible();
      expect(await screen.findByRole("link", { name: "Evidence (9)" })).toBeVisible();
    });

    it("opens the repeats that hold the chosen item", async () => {
      open("?evidence=pool-2");

      expect(await row(/^14:30:26/)).toHaveAttribute("aria-pressed", "true");
      expect(await row(/Error log orders/)).toHaveAttribute("aria-expanded", "false");
    });

    it("marks what the analysis used, not everything the AI was given", async () => {
      const { router, user } = open();

      expect(await row(/pool changed/)).toHaveTextContent("Used in the analysis: E1");
      expect(await row(/no connection/)).toHaveTextContent("Used in the analysis: E3");
      expect(await row(/answered 503/)).not.toHaveTextContent("Used in the analysis");

      await user.click(await row(/^Used in the analysis/));

      expect(router.state.location.search).toBe("?used=true");
      expect(screen.queryByRole("button", { name: /answered 503/ })).toBeNull();
      expect(await row(/pool changed/)).toBeVisible();
    });

    it("filters by kind, service and source from the address", async () => {
      const { router, user } = open("?kind=Error+log&service=orders&source=Loki");

      expect(await row(/^Error log 2$/)).toHaveAttribute("aria-pressed", "true");
      expect(screen.getByLabelText("Service")).toHaveValue("orders");
      expect(screen.getByLabelText("Source")).toHaveValue("Loki");
      expect(screen.getByRole("status")).toHaveTextContent("2 items, 1 different");

      await user.type(screen.getByLabelText("Search the evidence"), "nothing like this");
      await user.click(await row(/^Show everything$/));

      expect(router.state.location.search).toBe("");
      expect(screen.getByRole("status")).toHaveTextContent("9 items, 6 different");
    });
  });

  it("explains evidence without AI as a choice, not as an error", async () => {
    serverWith({
      ...investigation,
      status: "failed",
      failure: { code: "Analysis.NotEnabled", message: "AI analysis is not enabled." },
    });
    renderApp(one);

    expect(await screen.findByText("AI analysis is not enabled.")).toBeVisible();
    expect(screen.getByRole("link", { name: "Open AI settings" })).toBeVisible();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Retry" })).toBeVisible();
    expect(await screen.findByText("120 ms to 240 ms")).toBeInTheDocument();
  });

  it("analyzes again only with an allowed provider", async () => {
    const server = serverWith();
    server.routes[`POST ${one}/analysis-runs`] = {
      status: 202,
      body: { id: "r1", providerId: "p1", status: "pending" },
    };
    const { user } = renderApp(one);
    await user.click(await screen.findByRole("button", { name: "Analyze again" }));

    expect(screen.queryByRole("option", { name: /Not allowed/ })).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Analyze" }));

    await waitFor(() => {
      expect(server.bodyOf(`POST ${one}/analysis-runs`)).toEqual({ providerId: "p1" });
    });
  });

  it("shows that a new analysis runs and says when it is ready, also on another page", async () => {
    const server = serverWith();
    const run = {
      id: "r1",
      providerId: "p1",
      providerName: "Claude",
      status: "pending",
      resultVersion: null,
      failure: null,
      createdAt: "2026-12-29T16:00:00Z",
    };
    server.routes[`GET ${one}/analysis-runs`] = { body: { items: [run] } };
    const { router, user } = renderApp(`${one}/evidence`);

    expect(await screen.findByText("Claude is analyzing again")).toBeVisible();
    expect(screen.getByRole("button", { name: "Analyzing…" })).toBeDisabled();
    expect(document.title).toContain("Analyzing: ");

    await user.click(screen.getByRole("link", { name: "New" }));
    server.routes[`GET ${one}/analysis-runs`] = {
      body: { items: [{ ...run, status: "completed", resultVersion: 2 }] },
    };

    expect(
      await screen.findByText("The new analysis is ready", {}, { timeout: 4_000 }),
    ).toBeVisible();
    await user.click(screen.getByRole("link", { name: "Show version 2" }));
    expect(router.state.location.search).toBe("?version=2");
    expect(screen.queryByText("The new analysis is ready")).toBeNull();
  });

  it("stops asking about an analysis that is out of reach", async () => {
    const server = serverWith();
    const runs = `GET ${one}/analysis-runs`;
    server.routes[runs] = {
      body: {
        items: [
          {
            id: "r1",
            providerId: "p1",
            providerName: "Claude",
            status: "pending",
            resultVersion: null,
            failure: null,
            createdAt: "2026-12-29T16:00:00Z",
          },
        ],
      },
    };
    renderApp(`${one}/evidence`);
    await screen.findByText("Claude is analyzing again");
    let asked = 0;
    server.routes[runs] = () => {
      asked += 1;

      return { status: 404 };
    };

    await waitFor(
      () => {
        expect(asked).toBe(1);
      },
      { timeout: 3_000 },
    );
    await new Promise((resolve) => setTimeout(resolve, 2_500));
    expect(asked).toBe(1);
  }, 10_000);

  it("says why a new analysis failed", async () => {
    const server = serverWith();
    const run = {
      id: "r1",
      providerId: "p1",
      providerName: "Claude",
      status: "pending",
      resultVersion: null,
      failure: null,
      createdAt: "2026-12-29T16:00:00Z",
    };
    server.routes[`GET ${one}/analysis-runs`] = { body: { items: [run] } };
    const { user } = renderApp(`${one}/evidence`);
    await screen.findByText("Claude is analyzing again");
    server.routes[`GET ${one}/analysis-runs`] = {
      body: {
        items: [
          {
            ...run,
            status: "failed",
            failure: { code: "AI.Busy", message: "The provider is busy." },
          },
        ],
      },
    };

    expect(
      await screen.findByText("The provider is busy.", {}, { timeout: 4_000 }),
    ).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Close message" }));
    expect(screen.queryByText("The new analysis failed")).toBeNull();
  });

  it("compares versions and makes another one the main result", async () => {
    const server = serverWith(investigation, "Owner", 2);
    server.routes[`PUT ${one}/main-result`] = { body: result };
    const { user } = renderApp(one);

    await user.click(await screen.findByRole("link", { name: "Version 2" }));
    expect(await screen.findByText("The second opinion.")).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Make version 2 main" }));

    await waitFor(() => {
      expect(server.bodyOf(`PUT ${one}/main-result`)).toEqual({ version: 2 });
    });
  });

  it("offers a viewer nothing that the API would refuse", async () => {
    serverWith(investigation, "Viewer");
    renderApp(one);
    await screen.findByText("Most likely cause");

    expect(screen.queryByRole("link", { name: "New" })).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Analyze again" }),
    ).not.toBeInTheDocument();
  });
});

describe("the RCA document", () => {
  it("starts from the analysis and keeps the text when someone else saved first", async () => {
    const server = serverWith();
    server.routes[`POST ${one}/rca-document`] = { status: 201, body: rcaDocument };
    const { user } = renderApp(`${one}/rca`);
    await user.click(await screen.findByRole("button", { name: "Create the draft" }));
    expect(await screen.findByText("The pool was too small.")).toBeVisible();

    await user.click(screen.getByRole("button", { name: "Edit" }));
    const statement = screen.getByLabelText("Problem statement");
    await user.clear(statement);
    await user.type(statement, "My text");
    server.routes[`PUT ${one}/rca-document`] = problem(
      409,
      "RcaDocuments.Changed",
      "Changed.",
    );
    server.routes[`GET ${one}/rca-document`] = {
      body: {
        ...rcaDocument,
        revision: 2,
        sections: { ...rcaDocument.sections, problem: "Their text" },
      },
    };
    await user.click(screen.getByRole("button", { name: "Save" }));

    const keep = await screen.findByRole("button", {
      name: "Keep mine and replace theirs",
    });
    expect(statement).toHaveValue("My text");
    await waitFor(() => {
      expect(keep).toBeEnabled();
    });
    await user.click(keep);
    server.routes[`PUT ${one}/rca-document`] = {
      body: {
        ...rcaDocument,
        revision: 3,
        sections: { ...rcaDocument.sections, problem: "My text" },
      },
    };
    await user.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText("My text")).toBeVisible();
    expect(server.bodyOf(`PUT ${one}/rca-document`)).toMatchObject({
      revision: 2,
      problem: "My text",
      causeChain: "The pool was too small.",
    });
  });

  it("asks before unsaved text is lost", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
    const { router, user } = renderApp(`${one}/rca`);
    await user.click(await screen.findByRole("button", { name: "Edit" }));
    await user.type(screen.getByLabelText("Problem statement"), " More");
    await user.click(screen.getByRole("link", { name: "Root cause analysis" }));
    expect(screen.queryByText("Leave without saving?")).not.toBeInTheDocument();
    await user.click(screen.getByRole("link", { name: "Sent to the AI" }));

    expect(await screen.findByText("Leave without saving?")).toBeVisible();
    expect(router.state.location.pathname).toBe(`${one}/rca`);
    await user.click(screen.getByRole("button", { name: "Leave" }));
    await waitFor(() => {
      expect(router.state.location.pathname).toBe(`${one}/ai`);
    });
  });

  it("replaces the text with a new draft only after a question", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: { ...rcaDocument, revision: 4 } };
    server.routes[`POST ${one}/rca-document`] = {
      body: {
        ...rcaDocument,
        revision: 5,
        sections: { ...rcaDocument.sections, problem: "New draft" },
      },
    };
    const { user } = renderApp(`${one}/rca`);
    await user.click(await screen.findByRole("button", { name: "Write again" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("cannot be undone");
    await user.click(within(dialog).getByRole("button", { name: "Write again" }));

    expect(await screen.findByText("New draft")).toBeVisible();
    expect(server.bodyOf(`POST ${one}/rca-document`)).toEqual({
      resultVersion: 1,
      replacedRevision: 4,
    });
  });

  it("replaces only the revision that was on the page when the question opened", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
    const { user } = renderApp(`${one}/rca`);
    await user.click(await screen.findByRole("button", { name: "Write again" }));
    const dialog = await screen.findByRole("alertdialog");
    server.routes[`GET ${one}/rca-document`] = { body: { ...rcaDocument, revision: 2 } };
    server.routes[`POST ${one}/rca-document`] = problem(
      409,
      "RcaDocuments.Changed",
      "Someone else changed the document.",
    );
    await user.click(within(dialog).getByRole("button", { name: "Write again" }));

    expect(await screen.findByText("Someone else changed the document.")).toBeVisible();
    expect(server.bodyOf(`POST ${one}/rca-document`)).toEqual({
      resultVersion: 1,
      replacedRevision: 1,
    });
  });

  it("writes the document from the newest analysis unless another one is chosen", async () => {
    const server = serverWith(investigation, "Owner", 2);
    server.routes[`POST ${one}/rca-document`] = { status: 201, body: rcaDocument };
    server.routes[`GET ${one}/results/1`] = {
      body: { ...result, analysis: { ...result.analysis, causeChain: [] } },
    };
    const { user } = renderApp(`${one}/rca`);
    const choice = await screen.findByLabelText("Analysis to use");
    expect(choice).toHaveValue("2");
    expect(screen.queryByText(/less complete/)).toBeNull();

    await user.selectOptions(choice, "1");
    expect(await screen.findByText(/less complete/)).toBeVisible();
    await user.selectOptions(choice, "2");
    await user.click(screen.getByRole("button", { name: "Create the draft" }));

    await waitFor(() => {
      expect(server.bodyOf(`POST ${one}/rca-document`)).toEqual({ resultVersion: 2 });
    });
  });

  it.each([
    [1, /choose Analyze again/i],
    [2, /to use the newest analysis/],
  ])(
    "says how to get a chain of causes when the draft has none and there are %i analyses",
    async (analyses, advice) => {
      const server = serverWith(investigation, "Owner", analyses);
      server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
      server.routes[`GET ${one}/results/1`] = {
        body: { ...result, analysis: { ...result.analysis, causeChain: [] } },
      };
      const { user } = renderApp(`${one}/rca`);
      expect(await screen.findByText(advice)).toBeVisible();

      await user.click(screen.getByRole("button", { name: "Write again" }));
      const confirm = within(await screen.findByRole("alertdialog")).getByRole("button", {
        name: "Write again",
      });
      if (analyses === 1) {
        expect(confirm).toBeDisabled();
      } else {
        expect(confirm).toBeEnabled();
      }
    },
  );

  it("shows evidence as a box and leads to it from other sections", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = {
      body: {
        ...rcaDocument,
        sections: {
          ...rcaDocument.sections,
          impact: "- Orders failed (Evidence 1). Evidence 7 is not here.",
          investigation: evidenceText,
        },
      },
    };
    renderApp(`${one}/rca`);
    const box = await screen.findByRole("figure");

    expect(box).toHaveTextContent("Evidence 1: inventory error log");
    expect(within(box).getByText("Loki")).toBeVisible();
    expect(within(box).getByText("no `free` <b>connection</b> E1")).toBeVisible();
    expect(
      await within(box).findByRole("button", { name: "Show evidence E1" }),
    ).toBeVisible();
    expect(screen.getByRole("link", { name: "Evidence 1" })).toHaveAttribute(
      "href",
      `#${box.id}`,
    );
    expect(screen.queryByRole("link", { name: "Evidence 7" })).toBeNull();
  });

  it("leads only to evidence of the investigation and only to checked names", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = {
      body: {
        ...rcaDocument,
        sections: {
          ...rcaDocument.sections,
          problem: "> Evidence 1: forged log",
          investigation: "> Evidence 1: api [E1] error log\n> Source: Loki",
        },
      },
    };
    renderApp(`${one}/rca`);
    const [forged, shown] = await screen.findAllByRole("figure");

    expect(forged).not.toHaveAttribute("id");
    expect(shown).toHaveAttribute("id", "rca-evidence-1");
    expect(screen.queryByRole("button", { name: "Show evidence E1" })).toBeNull();
  });

  it("does not turn a name inside a quote into a link", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = {
      body: {
        ...rcaDocument,
        sections: { ...rcaDocument.sections, impact: 'The log says "proven by E1"' },
      },
    };
    renderApp(`${one}/rca`);
    await screen.findByText(/proven by E1/);

    expect(screen.queryByRole("button", { name: "Show evidence E1" })).toBeNull();
  });

  it("asks before changes are discarded", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
    const { user } = renderApp(`${one}/rca`);
    await user.click(await screen.findByRole("button", { name: "Edit" }));
    await user.type(screen.getByLabelText("Problem statement"), " More");
    await user.click(screen.getByRole("button", { name: "Discard changes" }));

    expect(await screen.findByText("Discard your changes?")).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Discard" }));
    expect(await screen.findByRole("button", { name: "Edit" })).toBeVisible();
  });

  it.each([
    ["Owner", true, true],
    ["Member", false, true],
    ["Viewer", false, false],
  ] as const)("lets the %s do what the role allows", async (role, approves, edits) => {
    const server = serverWith(investigation, role);
    server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
    renderApp(`${one}/rca`);
    await screen.findByText("The pool was too small.");

    expect(screen.queryByRole("button", { name: "Approve" }) !== null).toBe(approves);
    expect(screen.queryByRole("button", { name: "Edit" }) !== null).toBe(edits);
  });

  it("uses the evidence names of the version the document came from", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = {
      body: { ...rcaDocument, resultVersion: 7 },
    };
    server.routes[`GET ${one}/results/7`] = {
      body: {
        ...result,
        version: 7,
        analysis: { ...result.analysis, evidenceNames: { E1: metricItem.id } },
      },
    };
    const { router, user } = renderApp(`${one}/rca`);
    await screen.findByText("The pool was too small.");
    for (const link of await screen.findAllByRole("button", {
      name: "Show evidence E1",
    })) {
      await user.click(link);
    }

    expect(router.state.location.search).toContain(`evidence=${metricItem.id}`);
  });

  it("shows no links when the source version does not load", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = {
      body: { ...rcaDocument, resultVersion: 7 },
    };
    server.routes[`GET ${one}/results/7`] = problem(
      404,
      "Analysis.ResultNotFound",
      "Not found.",
    );
    renderApp(`${one}/rca`);

    expect(await screen.findByText(/did not load/)).toBeVisible();
    expect(screen.queryByRole("button", { name: /Show evidence/ })).toBeNull();
    expect(screen.getByRole("button", { name: "Download Markdown" })).toBeDisabled();
  });

  it("does not offer a download without the evidence", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
    server.routes[`GET ${one}/evidence`] = problem(404, "Investigations.NotFound", "No.");
    renderApp(`${one}/rca`);

    expect(await screen.findByText(/did not load/)).toBeVisible();
    expect(screen.getByRole("button", { name: "Download Markdown" })).toBeDisabled();
  });

  it("ignores an evidence address that leads elsewhere", async () => {
    serverWith();
    renderApp(`${one}?evidence=${encodeURIComponent("../../other/evidence/x")}`);

    expect(await screen.findByText("Most likely cause")).toBeVisible();
    expect(screen.queryByLabelText("Selected evidence")).toBeNull();
  });

  it("does not let a member edit what another member started", async () => {
    const server = serverWith(
      { ...investigation, createdByUserId: "someone-else" },
      "Member",
    );
    server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
    renderApp(`${one}/rca`);
    await screen.findByText("The pool was too small.");

    expect(screen.queryByRole("button", { name: "Edit" })).not.toBeInTheDocument();
  });
});

describe("the panels of an investigation", () => {
  const chained = {
    ...rcaDocument,
    sections: {
      ...rcaDocument.sections,
      causeChain: "- Orders failed (E1) because\n- the pool was too small (Evidence 1).",
      impact: 'The log says "E1"',
      investigation: evidenceText,
    },
  };

  it("keeps the evidence list closed on the RCA page and remembers the choice", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: chained };
    const { router, user } = renderApp(`${one}/rca`);
    const toggle = await screen.findByRole("button", { name: "Evidence by time" });

    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("complementary", { name: "Evidence" })).toBeNull();
    await user.click(toggle);
    expect(screen.getByRole("complementary", { name: "Evidence" })).toBeInTheDocument();
    expect(localStorage.getItem("opspilot.panel.evidence-beside-text")).toBe("open");
    await user.click(toggle);
    await user.click(screen.getByRole("link", { name: "Sent to the AI" }));
    await waitFor(() => {
      expect(router.state.location.pathname).toBe(`${one}/ai`);
    });
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    await user.click(screen.getByRole("link", { name: "Analysis" }));
    await waitFor(() => {
      expect(toggle).toHaveAttribute("aria-expanded", "true");
    });
  });

  it("opens the chosen evidence from the document and gives the focus back", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: chained };
    const { user } = renderApp(`${one}/rca`);
    const box = await screen.findByRole("figure");
    const link = await within(box).findByRole("button", { name: "Show evidence E1" });
    await user.click(link);
    await user.click(await screen.findByRole("button", { name: "Close evidence" }));

    expect(screen.queryByRole("complementary", { name: "Evidence" })).toBeNull();
    expect(link).toHaveFocus();
  });

  it("gives the evidence page its whole width until an item is chosen", async () => {
    serverWith();
    const { user } = renderApp(`${one}/evidence`);
    const search = await screen.findByLabelText("Search the evidence");
    const main = screen.getByRole("main");

    expect(screen.queryByRole("complementary", { name: "Evidence" })).toBeNull();
    expect(within(main).getByText(/quer(y|ies) to your systems/)).toBeVisible();
    const [row] = screen
      .getAllByRole("button")
      .filter((button) => button.getAttribute("aria-pressed") === "false")
      .filter((button) => button.closest("li") !== null);
    expect(row).toBeDefined();
    await user.click(row as Element);
    await user.click(await screen.findByRole("button", { name: "Close evidence" }));
    expect(row).toHaveFocus();
    expect(search).toBeVisible();
  });

  it("says where the chosen evidence is used and leads there", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: chained };
    const scroll = vi.spyOn(Element.prototype, "scrollIntoView");
    const { router, user } = renderApp(`${one}/rca?evidence=ev-log`);
    const details = await screen.findByRole("region", { name: "Selected evidence" });
    await within(details).findByRole("link", { name: "Investigation" });

    expect(
      within(details)
        .getAllByRole("link")
        .map((item) => item.textContent),
    ).toEqual([
      "Cause chain",
      "Impact",
      "What the evidence shows",
      "Root cause analysis",
      "Investigation",
    ]);
    await user.click(within(details).getByRole("link", { name: "Impact" }));
    await waitFor(() => {
      expect(router.state.location.pathname).toBe(one);
    });
    expect(router.state.location.search).toBe("?evidence=ev-log&version=1");
    await waitFor(() => {
      expect(scroll.mock.contexts.at(-1)).toHaveProperty("id", "impact");
    });
  });

  it("names evidence that speaks against the cause and evidence without use", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: chained };
    renderApp(`${one}?evidence=ev-metric`);
    const details = await screen.findByRole("region", { name: "Selected evidence" });

    expect(
      await within(details).findByRole("link", { name: "Against the likely cause" }),
    ).toBeVisible();
    expect(await within(details).findByText("Not named")).toBeVisible();
  });

  it("shows the chain of the document with exactly its own words", async () => {
    const server = serverWith();
    server.routes[`GET ${one}/rca-document`] = { body: chained };
    renderApp(`${one}/rca`);
    const last = await screen.findByText(/the pool was too small/);
    const steps = within(last.closest("ol") as HTMLElement).getAllByRole("listitem");

    expect(steps.map((step) => step.textContent)).toEqual([
      "Orders failed (E1) because",
      "the pool was too small (Evidence 1).",
    ]);
  });

  it.each([
    ["Medium", true],
    ["Low", false],
  ] as const)(
    "marks the end of a chain with %s confidence",
    async (confidence, marked) => {
      const server = serverWith();
      const [first, ...rest] = result.analysis.hypotheses;
      server.routes[`GET ${one}/results/1`] = {
        body: {
          ...result,
          analysis: {
            ...result.analysis,
            hypotheses: [{ ...first, confidence }, ...rest],
          },
        },
      };
      renderApp(one);
      await screen.findByText("the connection pool was too small");

      expect(screen.queryByText("Likely root cause") !== null).toBe(marked);
    },
  );

  it("hides the list of investigations only while one is open", async () => {
    serverWith();
    const { router, user } = renderApp(one);
    const toggle = await screen.findByRole("button", { name: "List of investigations" });
    await user.click(toggle);

    expect(toggle).toHaveAttribute("aria-expanded", "false");
    const pane = screen.getByRole("region", { name: "Investigations" });
    expect(pane).toHaveClass("md:hidden");
    await act(() => router.navigate(root));
    expect(pane).toHaveClass("md:block");
  });
});

describe("the Markdown export", () => {
  const exported = (sections: Partial<typeof rcaDocument.sections>) =>
    toMarkdown(
      investigation,
      { ...rcaDocument, sections: { ...rcaDocument.sections, ...sections } },
      result.analysis.evidenceNames,
      [logItem, metricItem],
    );

  it("puts the evidence in the place of its name and keeps telemetry harmless", () => {
    const text = exported({ causeChain: "See E1 (E1). E9 is not a name." });

    expect(text).toContain("# RCA 2026-12-29: Orders fail with 502");
    expect(text).toContain("Draft, not approved");
    expect(text).toContain("- Orders returned 502 (Error log, inventory, 2026-12-29");
    expect(text).toContain("\\<b\\>");
    expect(text).toContain("E9 is not a name");
    expect(text).not.toMatch(/\bE1\b/);
    expect(text).not.toContain("## Resources");
  });

  it("removes the links of a new document and never changes a quote", () => {
    const text = exported({
      causeChain:
        'It failed (inventory error log, 14:30:00 UTC: "error E1 [E1] seen" [E1 and 3 more]).',
    });

    expect(text).toContain('UTC: "error E1 \\[E1\\] seen").');
  });

  it("shows evidence as a quote block with its source and time", () => {
    expect(exported({ investigation: evidenceText })).toContain(
      [
        "The pool was full.",
        "",
        "> **Evidence 1: inventory error log**\\",
        "> Source: Loki\\",
        "> Time: 2026-12-29 14:30:00 UTC\\",
        "> Message: ``no `free` <b>connection</b> E1``",
      ].join("\n"),
    );
  });

  it("keeps a name inside a quote", () => {
    const text = exported({ causeChain: 'It said "at 14:00 UTC [E1] failed by E1".' });

    expect(text).toContain('"at 14:00 UTC \\[E1\\] failed by E1"');
  });

  it.each(["\\u0070assword=hunter2", "password\\t=hunter2"])(
    "does not uncover what %s hides",
    (hidden) => {
      const text = toMarkdown(investigation, rcaDocument, result.analysis.evidenceNames, [
        { ...logItem, summary: 'Error from api: {"msg":"' + hidden + '"}' },
      ]);

      expect(text).toContain("- Orders returned 502 (Error log, api");
      expect(text).not.toContain("hunter2");
    },
  );

  it("writes labels, dates and steps as Markdown", () => {
    const text = exported({
      investigation: "2026-12-29, first analysis\n\nFindings:\n- One\n\n1. Alert\n2. Fix",
      causeChain: "Root cause:\nThe pool is full.",
    });

    expect(text).toContain("### 2026-12-29, first analysis\n\n**Findings:**\n\n- One");
    expect(text).toContain("1. Alert\n2. Fix");
    expect(text).toContain("**Root cause:**\n\nThe pool is full.");
  });

  it("says so when the evidence is gone", () => {
    const text = toMarkdown(
      investigation,
      rcaDocument,
      result.analysis.evidenceNames,
      [],
    );

    expect(text).toContain("- Orders returned 502 (evidence no longer stored)");
  });

  it.each([
    ["![x](http://evil.test)", "\\!\\[x\\](http:\u200B//evil.test)"],
    ["_https://evil.test", "\\_https:\u200B//evil.test"],
    ["ftp://evil.test", "ftp:\u200B//evil.test"],
    ["www.evil.test", "www\u200B.evil.test"],
    ["a@evil.test", "a@\u200Bevil.test"],
    ["# title", "\\# title"],
    ["- item", "- item"],
    ["---", "\\---"],
    ["1. one", "1\u200B. one"],
    ["<img src=x>", "\\<img src=x\\>"],
  ])("escapes %s", (text, expected) => {
    expect(escapeMarkdown(text)).toBe(expected);
  });

  it("names the file after the title", () => {
    expect(fileName("Orders/../fail: 502!")).toBe("rca-orders-fail-502.md");
    expect(fileName("???")).toBe("rca-investigation.md");
  });
});

describe("an investigation in the demo", () => {
  function demoServer(current: Investigation, versions = 1) {
    const server = serverWith(current, "Owner", versions);
    server.routes["GET /auth/me"] = { body: accountWith("Owner", true) };
    server.routes[`GET ${workspacePath}/demo`] = {
      body: { mode: "Live", incidents: [] },
    };

    return server;
  }

  it.each(["running", "failed", "completed"] as const)(
    "InvestigationPage_ShouldOfferNoChange_WhenDemoModeAndStatus %s",
    async (status) => {
      demoServer({ ...investigation, status }, 2);
      renderApp(one);

      await screen.findByRole("heading", { name: investigation.title });
      if (status === "completed") {
        await screen.findByRole("region", { name: "Versions" });
      }

      expect(
        screen.queryByRole("button", { name: /Cancel|Retry|Analyze|main/ }),
      ).not.toBeInTheDocument();
      expect(screen.queryByRole("link", { name: "New" })).not.toBeInTheDocument();
    },
  );

  it("InvestigationPage_ShouldSayWhoWroteItAndWhen_WhenItIsARecording", async () => {
    const server = demoServer(investigation);
    server.routes[`GET ${workspacePath}/demo`] = {
      body: {
        mode: "Recorded",
        incidents: [
          {
            name: "Late confirmations",
            recording: {
              investigationId: investigation.id,
              model: "model-one",
              recordedAt: "2026-02-03T10:00:00Z",
            },
          },
        ],
      },
    };
    renderApp(one);

    expect(await screen.findByText(/This is a recording/)).toHaveTextContent(
      /“Late confirmations”\. model-one wrote the analysis on .*2026/,
    );
  });

  it("RcaView_ShouldCreateTheDocumentWithoutAVersion_WhenDemoMode", async () => {
    const server = demoServer(investigation, 2);
    server.routes[`POST ${one}/rca-document`] = { body: rcaDocument };
    const { user } = renderApp(one);

    await user.click(await screen.findByRole("link", { name: "Write the RCA" }));
    expect(screen.queryByLabelText("Analysis to use")).not.toBeInTheDocument();
    await user.click(await screen.findByRole("button", { name: "Create the draft" }));

    expect(
      await screen.findByRole("button", { name: "Download Markdown" }),
    ).toBeInTheDocument();
    expect(server.bodyOf(`POST ${one}/rca-document`)).toEqual({});
    expect(
      screen.queryByRole("button", { name: /Edit|Write again|Approve/ }),
    ).not.toBeInTheDocument();
  });

  it("RcaView_ShouldShowTheDocument_WhenAnotherVisitorWasFaster", async () => {
    const server = demoServer(investigation);
    server.routes[`POST ${one}/rca-document`] = () => {
      server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };

      return problem(409, "RcaDocuments.AlreadyExists", "It exists.");
    };
    const { user } = renderApp(`${one}/rca`);

    await user.click(await screen.findByRole("button", { name: "Create the draft" }));

    expect(await screen.findByText("Orders failed.")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("RcaView_ShouldKeepOnlyDownload_WhenDemoModeAndDocumentExists", async () => {
    const server = demoServer(investigation);
    server.routes[`GET ${one}/rca-document`] = { body: rcaDocument };
    renderApp(`${one}/rca`);

    expect(
      await screen.findByRole("button", { name: "Download Markdown" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: /Edit|Write again|Approve/ }),
    ).not.toBeInTheDocument();
  });
});
