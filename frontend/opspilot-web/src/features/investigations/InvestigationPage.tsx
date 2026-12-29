import { LoaderCircle } from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import { useCallback, useEffect } from "react";
import { NavLink, Outlet, useLocation, useMatch, useParams } from "react-router";
import { BackLink } from "../../shared/components/BackLink";
import { ButtonLink } from "../../shared/components/Button";
import { QueryView } from "../../shared/components/QueryView";
import { UtcRange } from "../../shared/components/Time";
import { keepSearch, useSearchParam } from "../../shared/useSearchParam";
import { usePageTitle } from "../../shared/usePageTitle";
import { useShowCurrent } from "../../shared/useShowCurrent";
import { useAccount } from "../auth/session";
import { useWorkspace } from "../workspaces/workspace";
import {
  investigationQuery,
  isId,
  rcaQuery,
  resultQuery,
  type Investigation,
} from "./api";
import { EvidenceDetails } from "./EvidenceDetails";
import { EvidenceLinks } from "./EvidenceLinks";
import { EvidenceList } from "./EvidenceList";
import { withoutCopies } from "./format";
import { InvestigationActions } from "./InvestigationActions";
import { Queries } from "./Queries";
import { InvestigationStatusBadge, statusNames } from "./status";
import { useInvestigationData } from "./useInvestigationData";

function Page({ investigation }: { investigation: Investigation }) {
  const { id: workspaceId, path, canInvestigate, canManage } = useWorkspace();
  const account = useAccount();
  const location = useLocation();
  const tabs = useShowCurrent(location.pathname);
  const [version] = useSearchParam("version");
  const [chosen, select] = useSearchParam("evidence");
  const selected = chosen !== null && isId(chosen) ? chosen : null;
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
  const collections = data.collections.data?.items ?? [];
  // Names such as E5 differ between versions. The RCA document keeps those of its own version.
  const onRcaPage = useMatch(`/workspaces/:workspaceId/investigations/:id/rca`) !== null;
  const rca = useQuery({
    ...rcaQuery(workspaceId, investigation.id),
    enabled: investigation.status === "completed",
  });
  const rcaVersion = onRcaPage ? rca.data?.resultVersion : undefined;
  const rcaSource = useQuery(resultQuery(workspaceId, investigation.id, rcaVersion));
  const named = rcaVersion === undefined ? data.result : rcaSource;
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
  const show = useCallback(
    (id: string) => {
      select(id);
    },
    [select],
  );
  useEffect(() => {
    if (selected === null) {
      return;
    }

    const close = (event: KeyboardEvent) => {
      const inDialog =
        event.target instanceof Element && event.target.closest("[role=alertdialog]");
      if (event.key === "Escape" && !event.defaultPrevented && !inDialog) {
        select(null);
      }
    };
    addEventListener("keydown", close);

    return () => {
      removeEventListener("keydown", close);
    };
  }, [selected, select]);
  const details = selected !== null && (
    <EvidenceDetails
      key={selected}
      investigationId={investigation.id}
      evidenceId={selected}
      onClose={() => {
        select(null);
      }}
    />
  );
  const views = [
    ["", "Analysis"],
    [
      "/evidence",
      listed === undefined ? "Evidence" : `Evidence (${String(listed.length)})`,
    ],
    ["/rca", "RCA document"],
    ["/ai", "What the AI saw"],
  ] as const;

  return (
    <EvidenceLinks
      report={named.data?.analysis}
      evidence={evidence}
      selected={selected}
      onSelect={show}
    >
      <div className="grid min-h-full content-start xl:grid-cols-[minmax(0,1fr)_21rem] xl:content-stretch">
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
                {!onRcaPage && rca.data !== undefined && (rca.data ?? data.mayEdit) && (
                  <ButtonLink to={`${root}/rca${search}`} look="primary">
                    {rca.data === null ? "Write the RCA" : "Open the RCA"}
                  </ButtonLink>
                )}
              </div>
            </div>
            <nav
              ref={tabs}
              aria-label="Investigation"
              className="relative -mb-px flex gap-5 overflow-x-auto [scrollbar-width:none]"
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
          </header>
          <div
            className={`@container p-5 ${selected === null ? "" : "max-xl:pb-[60dvh]"}`}
          >
            <Outlet context={data} />
          </div>
        </div>
        <aside
          aria-label="Evidence"
          className={`border-line bg-panel ${
            selected === null
              ? "hidden xl:block"
              : "fixed inset-x-0 bottom-0 z-10 max-h-[55dvh] overflow-y-auto border-t shadow-[0_-8px_24px_rgb(0_0_0/0.18)] xl:static xl:max-h-none xl:overflow-visible xl:border-t-0 xl:shadow-none"
          } xl:border-l`}
        >
          <div className="xl:sticky xl:top-0 xl:flex xl:max-h-dvh xl:flex-col">
            {selected !== null && (
              <div className="relative shrink-0 xl:max-h-[50dvh] xl:overflow-y-auto">
                {details}
              </div>
            )}
            {onEvidencePage ? (
              selected === null && (
                <div className="relative grid gap-3.5 p-3.5 xl:overflow-y-auto">
                  <p className="text-mute">Choose an item to see all of it.</p>
                  {collections.length > 0 &&
                    collections.every((item) => item.outcome !== "failed") && (
                      <Queries items={collections} open />
                    )}
                </div>
              )
            ) : (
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
