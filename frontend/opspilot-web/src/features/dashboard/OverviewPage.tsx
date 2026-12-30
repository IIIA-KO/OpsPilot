import { useQuery } from "@tanstack/react-query";
import { useEffect } from "react";
import { Link } from "react-router";
import { ButtonLink } from "../../shared/components/Button";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { SetupSteps } from "../../shared/components/SetupSteps";
import { Time } from "../../shared/components/Time";
import { usePageTitle } from "../../shared/usePageTitle";
import { labelOf, providersQuery, settingsQuery } from "../ai/api";
import { useIncidentNames } from "../demo/api";
import {
  integrationsQuery,
  providerNames,
  type IntegrationSummary,
} from "../integrations/api";
import { IntegrationStatusBadge } from "../integrations/IntegrationStatusBadge";
import {
  investigationsQuery,
  isActive,
  type InvestigationSummary,
} from "../investigations/api";
import { InvestigationStatusBadge } from "../investigations/status";
import { useWorkspace } from "../workspaces/workspace";

function Investigations({
  title,
  items,
}: {
  title: string;
  items: InvestigationSummary[];
}) {
  const { id, path, demo } = useWorkspace();
  const names = useIncidentNames(id, demo);

  return items.length === 0 ? null : (
    <section className="grid gap-2">
      <h2 className="text-lg font-semibold">{title}</h2>
      <ul className="border border-line bg-panel">
        {items.map((item) => (
          <li key={item.id} className="border-b border-line last:border-b-0">
            <Link
              to={`${path}/investigations/${item.id}`}
              className="grid gap-x-4 gap-y-0.5 px-3.5 py-2.5 text-ink no-underline transition-colors duration-150 hover:bg-soft sm:grid-cols-[minmax(0,1fr)_auto_7rem]"
            >
              <span className="font-medium">
                {names?.get(item.id) ?? item.title}
                {item.context && (
                  <span className="font-normal text-mute">
                    {" "}
                    {item.context.serviceName}
                  </span>
                )}
                {item.description !== null && (
                  <span className="line-clamp-1 text-[14px] font-normal text-mute">
                    {item.description}
                  </span>
                )}
              </span>
              <span className="text-[14px] text-mute">
                <Time value={item.createdAt} />
              </span>
              <InvestigationStatusBadge status={item.status} />
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}

function DataSources({ items }: { items: IntegrationSummary[] }) {
  const { path, canManage } = useWorkspace();

  return (
    <section className="grid gap-2">
      <h2 className="text-lg font-semibold">Data sources</h2>
      <ul className="border border-line bg-panel text-[14px]">
        {items.map((item) => {
          const content = (
            <>
              <span className="flex flex-wrap items-center justify-between gap-x-3">
                <span className="font-medium">{item.name}</span>
                <IntegrationStatusBadge status={item.status} />
              </span>
              <span className="text-[13px] text-mute">
                {providerNames[item.provider]}
                {item.lastValidatedAt !== null && (
                  <>
                    , last worked <Time value={item.lastValidatedAt} />
                  </>
                )}
              </span>
            </>
          );

          return (
            <li key={item.id} className="border-b border-line last:border-b-0">
              {canManage ? (
                <Link
                  to={`${path}/integrations/${item.id}`}
                  className="grid gap-0.5 px-3.5 py-2.5 text-ink no-underline transition-colors duration-150 hover:bg-soft"
                >
                  {content}
                </Link>
              ) : (
                <div className="grid gap-0.5 px-3.5 py-2.5">{content}</div>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}

function Setup({ connected, analysis }: { connected: boolean; analysis: boolean }) {
  const { path, canManage } = useWorkspace();

  return (
    <section className="grid justify-items-start gap-4">
      <h2 className="text-lg font-semibold">Finish the setup</h2>
      <SetupSteps
        steps={[
          { title: "Create your account", state: "done" },
          {
            title: "Connect a data source",
            note: connected
              ? "Connected and tested"
              : "At least one tested Prometheus or Loki",
            to: `${path}/integrations`,
            state: connected ? "done" : "now",
          },
          {
            title: "Add an AI provider",
            note: "Optional. Without it, investigations only collect evidence.",
            to: `${path}/ai-settings`,
            state: analysis ? "done" : connected ? "now" : "later",
          },
        ]}
      />
      {!canManage && !connected && (
        <Notice tone="info">
          An owner or admin of this workspace has to finish the setup.
        </Notice>
      )}
      {canManage && (
        <ButtonLink
          to={connected ? `${path}/ai-settings` : `${path}/integrations/new`}
          look={connected ? "plain" : "primary"}
        >
          {connected ? "Set up AI analysis" : "Connect a data source"}
        </ButtonLink>
      )}
    </section>
  );
}

export function OverviewPage() {
  const { id, name, path, canInvestigate, demo } = useWorkspace();
  usePageTitle(name);
  const recorded = useIncidentNames(id, demo) !== undefined;
  const integrations = useQuery(integrationsQuery(id));
  const settings = useQuery(settingsQuery(id));
  const providers = useQuery(providersQuery(id));
  const recent = useQuery(investigationsQuery(id, { pageSize: 8 }));
  const connected = integrations.data?.some((item) => item.status === "active") === true;

  const provider = providers.data?.find(
    (item) => item.id === settings.data?.defaultProviderId && item.consented,
  );
  useEffect(() => {
    void import("../investigations/pages").catch(() => undefined);
  }, []);

  return (
    <div className="grid max-w-[84rem] gap-7 p-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-xl font-semibold">Overview</h1>
        {connected && canInvestigate && (
          <ButtonLink to={`${path}/investigations/new`} look="primary">
            New investigation
          </ButtonLink>
        )}
      </div>
      <div className="grid gap-x-10 gap-y-7 xl:grid-cols-[minmax(0,1fr)_21rem]">
        <div className="grid min-w-0 content-start gap-7">
          <QueryView query={recent} loading="Loading the investigations…">
            {({ items, totalCount }) => (
              <>
                <Investigations
                  title="Running now"
                  items={items.filter((item) => isActive(item.status))}
                />
                <Investigations
                  title="Recent investigations"
                  items={items.filter((item) => !isActive(item.status))}
                />
                {totalCount > items.length && (
                  <Link to={`${path}/investigations`}>
                    All {totalCount} investigations
                  </Link>
                )}
                {totalCount === 0 && demo && (
                  <p className="max-w-[65ch]">
                    No investigations yet. Choose an incident on the{" "}
                    <Link to={`${path}/demo`}>Demo page</Link>.
                  </p>
                )}
                {totalCount === 0 && connected && !demo && (
                  <p className="max-w-[65ch]">
                    Everything is connected. Start an investigation when something breaks,
                    or try it on the last hour to see what OpsPilot finds.
                  </p>
                )}
              </>
            )}
          </QueryView>
          {!demo && (
            <QueryView query={integrations} loading="Loading the setup…">
              {() => (
                <QueryView query={settings} loading="Loading the setup…">
                  {({ analysisEnabled, defaultProviderId }) => (
                    <QueryView query={providers} loading="Loading the setup…">
                      {(available) => {
                        const analysis =
                          analysisEnabled &&
                          available.some(
                            (item) => item.id === defaultProviderId && item.consented,
                          );

                        return connected && analysis ? null : (
                          <Setup connected={connected} analysis={analysis} />
                        );
                      }}
                    </QueryView>
                  )}
                </QueryView>
              )}
            </QueryView>
          )}
        </div>
        <div className="grid content-start gap-7">
          {!recorded &&
            integrations.data !== undefined &&
            integrations.data.length > 0 && <DataSources items={integrations.data} />}
          {settings.data?.analysisEnabled === true && provider !== undefined && (
            <section className="grid gap-1">
              <h2 className="text-lg font-semibold">AI analysis</h2>
              <p>{labelOf(provider)}</p>
            </section>
          )}
        </div>
      </div>
    </div>
  );
}
