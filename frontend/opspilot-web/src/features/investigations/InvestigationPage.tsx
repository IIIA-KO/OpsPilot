import { LoaderCircle, PanelLeft, PanelRight } from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import { useCallback, useEffect, useLayoutEffect, useRef } from "react";
import {
  NavLink,
  Outlet,
  useLocation,
  useMatch,
  useOutletContext,
  useParams,
} from "react-router";
import { BackLink } from "../../shared/components/BackLink";
import { ButtonLink } from "../../shared/components/Button";
import { PanelToggle } from "../../shared/components/PanelToggle";
import { QueryView } from "../../shared/components/QueryView";
import { UtcRange } from "../../shared/components/Time";
import { keepSearch, useSearchParam } from "../../shared/useSearchParam";
import { usePanel } from "../../shared/usePanel";
import { usePageTitle } from "../../shared/usePageTitle";
import { useShowCurrent } from "../../shared/useShowCurrent";
import { useAccount } from "../auth/session";
import { RecordingLabel } from "../demo/RecordingLabel";
import { useWorkspace } from "../workspaces/workspace";
import {
  investigationQuery,
  isId,
  rcaQuery,
  resultQuery,
  type Investigation,
} from "./api";
import { EvidenceDetails, type UseGroup } from "./EvidenceDetails";
import { EvidenceLinks } from "./EvidenceLinks";
import { EvidenceList } from "./EvidenceList";
import { withoutCopies } from "./format";
import { InvestigationActions } from "./InvestigationActions";
import type { ListPanel } from "./InvestigationsLayout";
import { InvestigationStatusBadge, statusNames } from "./status";
import { usesInAnalysis, usesInDocument } from "./uses";
import { useInvestigationData } from "./useInvestigationData";

function Page({ investigation }: { investigation: Investigation }) {
  const { id: workspaceId, path, canInvestigate, canManage, demo } = useWorkspace();
  const account = useAccount();
  const location = useLocation();
  const tabs = useShowCurrent(location.pathname);
  const [version] = useSearchParam("version");
  const [chosen, select] = useSearchParam("evidence");
  const selected = chosen !== null && isId(chosen) ? chosen : null;
  const { listOpen, toggleList } = useOutletContext<ListPanel>();
  const root = `${path}/investigations/${investigation.id}`;
  const onEvidencePage =
    useMatch(`/workspaces/:workspaceId/investigations/:id/evidence`) !== null;
  const data = {
    ...useInvestigationData(
      workspaceId,
      investigation,
      version === null ? undefined : Number(version),
    ),
    mayEdit:
      canInvestigate && (canManage || investigation.createdByUserId === account.id),
  };
  usePageTitle(
    data.active
      ? `Running: ${investigation.title}`
      : data.analyzedAgain
        ? `${data.analyzing.length > 0 ? "Analyzing" : "Analyzed"}: ${investigation.title}`
        : data.watched
          ? `${statusNames[investigation.status]}: ${investigation.title}`
          : investigation.title,
  );
  const evidence = data.evidence.data;
  // Names such as E5 differ between versions. The RCA document keeps those of its own version.
  const onContextPage =
    useMatch(`/workspaces/:workspaceId/investigations/:id/ai`) !== null;
  const onRcaPage = useMatch(`/workspaces/:workspaceId/investigations/:id/rca`) !== null;
  const rca = useQuery({
    ...rcaQuery(workspaceId, investigation.id),
    enabled: investigation.status === "completed",
  });
  const rcaVersion = rca.data?.resultVersion;
  const rcaSource = useQuery(
    resultQuery(
      workspaceId,
      investigation.id,
      onRcaPage || selected !== null ? rcaVersion : undefined,
    ),
  );
  const named = onRcaPage && rcaVersion !== undefined ? rcaSource : data.result;
  const names = named.data?.analysis.evidenceNames ?? {};
  const listed = evidence && withoutCopies(evidence, names);
  const search = keepSearch(location.search, [
    "search",
    "status",
    "page",
    "version",
    "evidence",
    "kind",
    "service",
    "source",
    "used",
  ]);
  const besideAnalysis = usePanel("evidence", true);
  const besideText = usePanel("evidence-beside-text", false);
  const [evidenceOpen, toggleEvidence] =
    onRcaPage || onContextPage ? besideText : besideAnalysis;
  const listsEvidence = evidenceOpen && !onEvidencePage;
  const showsPanel = selected !== null || listsEvidence;

  // The text becomes wider or narrower with the panel, but the link that was used stays in its place.
  const opener = useRef<HTMLElement>(null);
  const openerTop = useRef<number>(null);
  const hold = useCallback((element: HTMLElement | null) => {
    opener.current = element;
    openerTop.current = element?.getBoundingClientRect().top ?? null;
  }, []);
  useLayoutEffect(() => {
    if (opener.current?.isConnected === true && openerTop.current !== null) {
      scrollBy(0, opener.current.getBoundingClientRect().top - openerTop.current);
    }
    openerTop.current = null;
  }, [selected, showsPanel]);
  const show = useCallback(
    (id: string, from?: HTMLElement) => {
      hold(from ?? null);
      select(id);
    },
    [select, hold],
  );
  const close = useCallback(() => {
    const from = opener.current?.isConnected === true ? opener.current : null;
    hold(from);
    select(null);
    from?.focus({ preventScroll: true });
  }, [select, hold]);
  useEffect(() => {
    if (selected === null) {
      return;
    }

    const closeWithKey = (event: KeyboardEvent) => {
      const inDialog =
        event.target instanceof Element && event.target.closest("[role=alertdialog]");
      if (event.key === "Escape" && !event.defaultPrevented && !inDialog) {
        close();
      }
    };
    addEventListener("keydown", closeWithKey);

    return () => {
      removeEventListener("keydown", closeWithKey);
    };
  }, [selected, close]);
  const uses: UseGroup[] = [];
  if (selected !== null && named.data !== undefined) {
    const { version: shown, analysis } = named.data;
    const cause = data.results.data?.items.find((item) => item.version === shown);
    const params = new URLSearchParams(search);
    params.set("version", String(shown));
    uses.push({
      title: "Analysis",
      to: `${root}?${params.toString()}`,
      uses: usesInAnalysis(analysis, cause?.likelyCause?.title, selected),
      none: "Not used",
    });
  }
  if (selected !== null && rca.data && rcaSource.data?.version === rcaVersion) {
    uses.push({
      title: "RCA document",
      to: `${root}/rca${search}`,
      uses: usesInDocument(
        rca.data.sections,
        rcaSource.data?.analysis.evidenceNames ?? {},
        selected,
      ),
      // A box for many items names only the first ones.
      none: "Not named",
    });
  }
  const details = selected !== null && (
    <EvidenceDetails
      key={selected}
      investigationId={investigation.id}
      evidenceId={selected}
      uses={uses}
      onClose={close}
    />
  );
  const views = [
    ["", "Analysis"],
    [
      "/evidence",
      listed === undefined ? "Evidence" : `Evidence (${String(listed.length)})`,
    ],
    ["/rca", "RCA document"],
    ["/ai", "Sent to the AI"],
  ] as const;

  return (
    <EvidenceLinks
      report={named.data?.analysis}
      evidence={evidence}
      selected={selected}
      onSelect={show}
    >
      <div
        className={`grid min-h-full content-start xl:content-stretch ${showsPanel ? "xl:grid-cols-[minmax(0,1fr)_21rem]" : ""}`}
      >
        <div className="min-w-0">
          <header className="grid gap-3 border-b border-line px-5 pt-4">
            <BackLink
              to={`${path}/investigations${keepSearch(location.search, ["search", "status", "page"])}`}
            >
              All investigations
            </BackLink>
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div className="grid min-w-0 gap-1">
                <h2 className="text-xl font-semibold text-balance">
                  {investigation.title}
                </h2>
                <p className="flex flex-wrap gap-x-4 gap-y-1 text-[14px] text-mute">
                  <InvestigationStatusBadge status={investigation.status} />
                  {data.analyzing.map((run) => (
                    <span
                      key={run.id}
                      className="inline-flex items-center gap-2 font-medium text-accent"
                    >
                      <LoaderCircle
                        size={16}
                        aria-hidden="true"
                        className="motion-safe:animate-spin"
                      />
                      {run.providerName} is analyzing again
                    </span>
                  ))}
                  <span>
                    <UtcRange {...investigation.timeRange} />
                  </span>
                  <span>{investigation.context?.serviceName ?? "All services"}</span>
                </p>
              </div>
              <div className="flex flex-wrap gap-2">
                <InvestigationActions data={data} />
                {!onRcaPage &&
                  rca.data !== undefined &&
                  (rca.data ?? (data.mayEdit || demo)) && (
                    <ButtonLink to={`${root}/rca${search}`} look="primary">
                      {rca.data === null ? "Write the RCA" : "Open the RCA"}
                    </ButtonLink>
                  )}
              </div>
            </div>
            <RecordingLabel investigationId={investigation.id} />
            <div className="flex min-w-0 items-center gap-2">
              <div className="-ml-2 hidden md:block">
                <PanelToggle
                  name="List of investigations"
                  open={listOpen}
                  onToggle={toggleList}
                  icon={PanelLeft}
                />
              </div>
              <nav
                ref={tabs}
                aria-label="Investigation"
                className="relative -mb-px flex min-w-0 flex-1 gap-5 overflow-x-auto [scrollbar-width:none]"
              >
                {views.map(([to, name]) => (
                  <NavLink
                    key={to}
                    to={`${root}${to}${search}`}
                    end
                    className="border-b-2 border-transparent py-2 whitespace-nowrap text-mute no-underline transition-colors duration-150 hover:text-ink aria-[current=page]:border-accent aria-[current=page]:font-medium aria-[current=page]:text-ink"
                  >
                    {name}
                  </NavLink>
                ))}
              </nav>
              {!onEvidencePage && (
                <div className="-mr-2 hidden xl:block">
                  <PanelToggle
                    name="Evidence by time"
                    open={listsEvidence}
                    onToggle={toggleEvidence}
                    icon={PanelRight}
                  />
                </div>
              )}
            </div>
          </header>
          <div
            className={`@container p-5 ${selected === null ? "" : "max-xl:pb-[60dvh]"}`}
          >
            <Outlet context={data} />
          </div>
        </div>
        {showsPanel && (
          <aside
            aria-label="Evidence"
            className={`border-line bg-panel ${
              selected === null
                ? "hidden xl:block"
                : "fixed inset-x-0 bottom-0 z-10 max-h-[55dvh] overflow-y-auto border-t shadow-[0_-8px_24px_rgb(0_0_0/0.18)] xl:static xl:max-h-none xl:overflow-visible xl:border-t-0 xl:shadow-none"
            } xl:border-l`}
          >
            <div className="xl:sticky xl:top-(--page-top) xl:flex xl:max-h-[calc(100dvh-var(--page-top))] xl:flex-col">
              {selected !== null && (
                <div
                  className={`relative shrink-0 xl:overflow-y-auto ${listsEvidence ? "xl:max-h-[65dvh]" : "xl:max-h-[calc(100dvh-var(--page-top))]"}`}
                >
                  {details}
                </div>
              )}
              {listsEvidence && (
                <div
                  data-scroll-pane
                  // Without "relative", the hidden labels in the list make the page itself longer.
                  className="relative hidden min-h-0 flex-1 overflow-y-auto xl:block"
                >
                  <h3 className="sticky top-0 border-b border-line bg-panel px-3.5 py-2.5 font-semibold">
                    Evidence by time
                    {listed !== undefined && (
                      <span className="font-normal text-mute"> {listed.length}</span>
                    )}
                  </h3>
                  {evidence?.length === 0 ? (
                    <p className="p-3.5 text-mute">
                      {data.active ? "Nothing collected yet." : "There is no evidence."}
                    </p>
                  ) : (
                    <QueryView query={data.evidence} loading="Loading the evidence…">
                      {(items) => <EvidenceList items={withoutCopies(items, names)} />}
                    </QueryView>
                  )}
                </div>
              )}
            </div>
          </aside>
        )}
      </div>
    </EvidenceLinks>
  );
}

export function InvestigationPage() {
  const { investigationId = "" } = useParams();
  const { id: workspaceId } = useWorkspace();
  const investigation = useQuery(investigationQuery(workspaceId, investigationId));

  return (
    <QueryView query={investigation} loading="Loading the investigation…">
      {(data) => <Page key={data.id} investigation={data} />}
    </QueryView>
  );
}
