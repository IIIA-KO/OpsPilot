import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { Link, useLocation } from "react-router";
import { messageOf } from "../../shared/api/errors";
import { Button, ButtonLink } from "../../shared/components/Button";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import type { SectionLink } from "../../shared/components/SectionNav";
import { Clock } from "../../shared/components/Time";
import { WithOutline } from "../../shared/components/WithOutline";
import { settingsQuery, labelOf } from "../ai/api";
import { useWorkspace } from "../workspaces/workspace";
import {
  investigationKeys,
  investigationsApi,
  type Action,
  type Hypothesis,
  type Report,
  type Result,
} from "./api";
import { ChainStep, ChainSteps } from "./ChainSteps";
import { Confidence } from "./Confidence";
import { EvidenceChips, LinkedText } from "./EvidenceLinks";
import { count, duration } from "./format";
import { LiveProgress } from "./LiveProgress";
import { ReportedProblem } from "./ReportedProblem";
import { TimelineStrip } from "./TimelineStrip";
import { othersTitle } from "./uses";
import { useInvestigationPage, type InvestigationData } from "./useInvestigationData";

interface SectionProps {
  id: string;
  title: string;
  children: ReactNode;
}

function Section({ id, title, children }: SectionProps) {
  return (
    <section
      id={id}
      tabIndex={-1}
      className="grid scroll-mt-28 content-start gap-3 outline-none"
    >
      <h3 className="text-lg font-semibold">{title}</h3>
      {children}
    </section>
  );
}

const Prose = ({ children }: { children: string }) => (
  <p className="max-w-[72ch]">
    <LinkedText>{children}</LinkedText>
  </p>
);

function Checks({ title, items }: { title: string; items: string[] }) {
  return items.length === 0 ? null : (
    <div>
      <h5 className="font-medium">{title}</h5>
      <ul className="ml-4.5 list-disc">
        {items.map((item) => (
          <li key={item}>
            <LinkedText>{item}</LinkedText>
          </li>
        ))}
      </ul>
    </div>
  );
}

function CauseBody({ cause }: { cause: Hypothesis }) {
  return (
    <div className="grid gap-3">
      <Prose>{cause.description}</Prose>
      <Prose>{cause.reasoning}</Prose>
      <EvidenceChips ids={cause.supportingEvidenceIds} label="Supported by" />
      <EvidenceChips
        ids={cause.contradictingEvidenceIds}
        label="Contradicted by"
        against
      />
      <div className="grid gap-4 text-[14px] sm:grid-cols-2">
        <Checks title="Would confirm it" items={cause.wouldConfirm} />
        <Checks title="Would rule it out" items={cause.wouldDisprove} />
      </div>
    </div>
  );
}

function Actions({ actions }: { actions: Action[] }) {
  return (
    <ol className="border border-line bg-panel">
      {actions.map((action) => (
        <li
          key={action.title}
          className="border-b border-line px-3.5 py-3 last:border-b-0"
        >
          <div className="grid gap-1">
            <h5 className="flex flex-wrap items-baseline gap-x-3 font-medium">
              {action.title}
              <span className="text-[13px] font-normal text-mute">
                {action.priority} priority
              </span>
            </h5>
            <Prose>{action.description}</Prose>
            <p className="max-w-[72ch] text-[14px] text-mute">
              Done when: <LinkedText>{action.validation}</LinkedText>
            </p>
            <EvidenceChips ids={action.evidenceIds} />
          </div>
        </li>
      ))}
    </ol>
  );
}

const fixGroups = [
  ["Fix it now", ["Mitigation"]],
  ["Prevent it next time", ["Prevention"]],
  ["Check next", ["Investigation", "Diagnostic"]],
] as const;

const isFix = ({ type }: Action) => type === "Mitigation" || type === "Prevention";

function Fixes({ actions }: { actions: Action[] }) {
  return (
    <Section id="fixes" title="Fixes">
      <p className="max-w-[72ch] text-mute">
        {actions.some(isFix)
          ? "Proposed by the AI. OpsPilot changes nothing in your systems."
          : "The AI proposes no fix, because the evidence does not support one yet."}
      </p>
      {fixGroups.map(([title, types]) => {
        const group = actions.filter(({ type }) => types.some((item) => item === type));

        return (
          group.length > 0 && (
            <div
              key={title}
              className="grid gap-x-6 gap-y-2 @min-[54rem]:grid-cols-[11rem_minmax(0,1fr)]"
            >
              <h4 className="text-base font-semibold">{title}</h4>
              <Actions actions={group} />
            </div>
          )
        );
      })}
    </Section>
  );
}

function sectionsOf(report: Report, cause: Hypothesis | undefined): SectionLink[] {
  const others = report.hypotheses.length - (cause === undefined ? 0 : 1);
  const missing = report.missingInformation.length;
  const found = report.findings.length;

  return [
    { id: "answer", name: "Problem and result" },
    { id: "cause", name: "Cause chain" },
    { id: "impact", name: "Impact" },
    { id: "fixes", name: "Fixes", note: report.recommendedActions.filter(isFix).length },
    ...(missing > 0 || report.limitations.length > 0
      ? [{ id: "missing", name: "What is missing", note: missing }]
      : []),
    ...(others > 0
      ? [{ id: "other-causes", name: othersTitle(cause !== undefined), note: others }]
      : []),
    ...(found > 0
      ? [{ id: "findings", name: "What the evidence shows", note: found }]
      : []),
  ];
}

function ReportView({
  report,
  cause,
}: {
  report: Report;
  cause: Hypothesis | undefined;
}) {
  const others = report.hypotheses.filter((item) => item !== cause);
  // The chain belongs to the first hypothesis. Without support for it, its end is not a root cause.
  const rootCause =
    cause !== undefined && cause === report.hypotheses[0] && cause.confidence !== "Low"
      ? cause
      : undefined;

  return (
    <>
      <Section id="cause" title="Cause chain">
        {report.causeChain.length > 0 && (
          <>
            <p className="max-w-[72ch] text-mute">
              From the reported problem back to its cause. Each step is explained by the
              next one.
            </p>
            <ChainSteps>
              {report.causeChain.map((step, index) => (
                <ChainStep key={step.statement}>
                  {rootCause !== undefined && index === report.causeChain.length - 1 && (
                    <p className="flex flex-wrap items-baseline gap-x-4 text-[14px] text-mute">
                      Likely root cause
                      <Confidence value={rootCause.confidence} />
                    </p>
                  )}
                  <h4 className="font-medium">
                    <LinkedText>{step.statement}</LinkedText>
                  </h4>
                  <Prose>{step.explanation}</Prose>
                  <EvidenceChips ids={step.evidenceIds} />
                </ChainStep>
              ))}
            </ChainSteps>
          </>
        )}
        {report.timeline.length > 0 && (
          <>
            <p className="max-w-[72ch] text-mute">
              What happened, in order. The order alone does not prove that one step caused
              the next.
            </p>
            <ol className="grid gap-3">
              {report.timeline.map((item, index) => (
                <li
                  key={`${item.time}${item.description}`}
                  className="grid grid-cols-[1.75rem_4.5rem_minmax(0,1fr)] gap-x-2 gap-y-1 @min-[54rem]:grid-cols-[1.75rem_4.5rem_minmax(0,1fr)_14rem]"
                >
                  <span className="self-start justify-self-start rounded-ui bg-accent px-1.5 text-[13px] font-semibold text-on-accent">
                    {index + 1}
                  </span>
                  <span className="text-mute">
                    <Clock value={item.time} />
                  </span>
                  <Prose>{item.description}</Prose>
                  <div className="col-start-3 @min-[54rem]:col-start-4">
                    <EvidenceChips ids={item.evidenceIds} />
                  </div>
                </li>
              ))}
            </ol>
          </>
        )}
        <div className="grid gap-3 rounded-ui border border-line bg-panel p-4">
          <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
            <h4 className="text-base font-semibold">
              {cause === undefined ? "No cause stands out" : "Most likely cause"}
            </h4>
            {cause !== undefined && <Confidence value={cause.confidence} />}
          </div>
          {cause === undefined ? (
            <p className="max-w-[72ch]">
              The evidence does not support one cause clearly enough. The possible causes
              and the next checks are below.
            </p>
          ) : (
            <>
              <p className="font-medium">{cause.title}</p>
              <CauseBody cause={cause} />
            </>
          )}
        </div>
      </Section>
      <Section id="impact" title="Impact">
        <p className="max-w-[72ch]">
          <strong className="font-semibold">
            {report.severityAssessment.level} severity.
          </strong>{" "}
          <LinkedText>{report.severityAssessment.explanation}</LinkedText>
        </p>
        <ul className="grid gap-3">
          {report.impact.map((item) => (
            <li key={item.description} className="grid gap-1">
              <Prose>{item.description}</Prose>
              <EvidenceChips ids={item.evidenceIds} />
            </li>
          ))}
        </ul>
      </Section>
      <Fixes actions={report.recommendedActions} />
      {(report.missingInformation.length > 0 || report.limitations.length > 0) && (
        <Section id="missing" title="What is missing">
          <div className="grid gap-3 rounded-ui border border-warn bg-panel p-4">
            <ul className="grid gap-2">
              {report.missingInformation.map((item) => (
                <li key={item.description} className="max-w-[72ch]">
                  <span className="font-medium">
                    <LinkedText>{item.description}</LinkedText>
                  </span>{" "}
                  <LinkedText>{item.whyItMatters}</LinkedText>
                  <span className="block text-[14px] text-mute">
                    Look in: {item.suggestedSource}
                  </span>
                </li>
              ))}
            </ul>
            {report.limitations.length > 0 && (
              <details className="text-[14px]">
                <summary className="font-medium">
                  {count(report.limitations.length, "limit")} of this analysis
                </summary>
                <ul className="mt-2 ml-4.5 grid max-w-[72ch] list-disc gap-1">
                  {report.limitations.map((item) => (
                    <li key={item}>
                      <LinkedText>{item}</LinkedText>
                    </li>
                  ))}
                </ul>
              </details>
            )}
          </div>
        </Section>
      )}
      {others.length > 0 && (
        <Section id="other-causes" title={othersTitle(cause !== undefined)}>
          <div className="border border-line bg-panel">
            {others.map((item) => (
              <details
                key={item.id}
                open={cause === undefined}
                className="border-b border-line px-3.5 py-2.5 last:border-b-0"
              >
                <summary className="font-medium">
                  {item.title}
                  <span className="ml-3 font-normal text-mute">
                    <Confidence value={item.confidence} />
                  </span>
                </summary>
                <div className="pt-3">
                  <CauseBody cause={item} />
                </div>
              </details>
            ))}
          </div>
        </Section>
      )}
      {report.findings.length > 0 && (
        <Section id="findings" title="What the evidence shows">
          <ul className="grid gap-x-10 gap-y-4 @min-[54rem]:grid-cols-2">
            {report.findings.map((item) => (
              <li key={item.title} className="grid content-start gap-1">
                <h4 className="font-medium">{item.title}</h4>
                <Prose>{item.description}</Prose>
                <EvidenceChips ids={item.evidenceIds} />
              </li>
            ))}
            {report.correlations.map((item) => (
              <li key={item.title} className="grid content-start gap-1">
                <h4 className="font-medium">{item.title}</h4>
                <Prose>{item.description}</Prose>
                <p className="text-[14px] text-mute">
                  {item.relationship === "TemporalCorrelation"
                    ? "They happened at the same time, which does not prove a link."
                    : "They share an attribute, such as a trace."}
                </p>
                <EvidenceChips ids={item.evidenceIds} />
              </li>
            ))}
          </ul>
        </Section>
      )}
    </>
  );
}

const tokens = new Intl.NumberFormat("en", { notation: "compact" });

function Origin({ result }: { result: Result }) {
  const { model, usage, evidence } = result;

  return (
    <p className="flex flex-wrap gap-x-4 gap-y-1 text-[13px] text-mute">
      <span>
        {labelOf({ name: model.providerName ?? model.provider, model: model.name })}
      </span>
      {evidence !== null && (
        <span>
          Read {evidence.included} of {evidence.total} evidence items
        </span>
      )}
      <span>{duration(usage.durationMs)}</span>
      {usage.inputTokens !== null && usage.outputTokens !== null && (
        <span>
          {tokens.format(usage.inputTokens)} tokens in,{" "}
          {tokens.format(usage.outputTokens)} out
        </span>
      )}
    </p>
  );
}

function Versions({
  data,
  shown,
}: {
  data: InvestigationData;
  shown: number | undefined;
}) {
  const { id: workspaceId, canInvestigate } = useWorkspace();
  const client = useQueryClient();
  const { search } = useLocation();
  const versionLink = (version: number) => {
    const params = new URLSearchParams(search);
    params.set("version", String(version));

    return `?${params.toString()}`;
  };
  const { id } = data.investigation;
  const choose = useMutation({
    mutationFn: (version: number) =>
      investigationsApi.chooseMain(workspaceId, id, version),
    onSettled: () =>
      client.invalidateQueries({ queryKey: investigationKeys.one(workspaceId, id) }),
  });
  const items = data.results.data?.items ?? [];
  const runs = data.runs.data?.items ?? [];
  const waiting = runs.filter((run) => run.status === "pending");
  const [newest] = runs.toSorted((a, b) => b.createdAt.localeCompare(a.createdAt));
  if (items.length < 2 && waiting.length === 0 && newest?.status !== "failed") {
    return null;
  }

  return (
    <div className="grid gap-3">
      {waiting.map((run) => (
        <Notice key={run.id} tone="info">
          {run.providerName} is analyzing the evidence. The result will appear here.
        </Notice>
      ))}
      {newest?.status === "failed" && (
        <Notice tone="warn">
          The last analysis by {newest.providerName} failed. {newest.failure?.message}
        </Notice>
      )}
      {choose.isError && <Notice tone="bad">{messageOf(choose.error)}</Notice>}
      {items.length > 1 && (
        <section aria-label="Versions">
          <ul className="border border-line bg-panel">
            {items.map((item) => (
              <li
                key={item.version}
                className={`flex flex-wrap items-center gap-x-4 gap-y-1 border-b border-line px-3.5 py-2 last:border-b-0 ${item.version === shown ? "bg-soft" : ""}`}
              >
                <Link
                  to={versionLink(item.version)}
                  preventScrollReset
                  aria-current={item.version === shown ? "true" : undefined}
                  className="whitespace-nowrap"
                >
                  Version {item.version}
                </Link>
                <div className="min-w-48 flex-1">
                  <p>{item.likelyCause?.title ?? "No cause stands out"}</p>
                  <p className="flex flex-wrap gap-x-4 text-[13px] text-mute">
                    {item.model.providerName ?? item.model.name}
                    <Confidence value={item.overallConfidence} />
                  </p>
                </div>
                {item.version === data.results.data?.mainVersion ? (
                  <span className="text-mute">Main result</span>
                ) : canInvestigate ? (
                  <Button
                    busy={choose.isPending}
                    onClick={() => {
                      choose.mutate(item.version);
                    }}
                  >
                    Make version {item.version} main
                  </Button>
                ) : null}
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  );
}

const withoutAI = new Set([
  "Analysis.NotEnabled",
  "Analysis.NotConfigured",
  "Analysis.NotConsented",
]);

function WithoutResult({ data }: { data: InvestigationData }) {
  const { path, canManage } = useWorkspace();
  const { failure, status } = data.investigation;
  if (status === "cancelled") {
    return (
      <Notice tone="info">
        This investigation was cancelled. What was collected before that is kept.
      </Notice>
    );
  }

  return failure !== null && withoutAI.has(failure.code) ? (
    <div className="grid justify-items-start gap-3">
      <Notice tone="info">{failure.message}</Notice>
      {canManage && <ButtonLink to={`${path}/ai-settings`}>Open AI settings</ButtonLink>}
    </div>
  ) : (
    <Notice tone="bad">
      {failure?.message ?? "The investigation ended without a result."}
    </Notice>
  );
}

export function AnalysisView() {
  const data = useInvestigationPage();
  const { id: workspaceId } = useWorkspace();
  const settings = useQuery(settingsQuery(workspaceId));
  const { investigation, active, opening, evidence, result, summary } = data;
  const report = result.data?.analysis;
  const strip = evidence.isPending ? (
    <div aria-hidden="true" className="h-36" />
  ) : (
    evidence.data !== undefined &&
    evidence.data.length > 0 && (
      <TimelineStrip
        range={investigation.timeRange}
        evidence={evidence.data}
        events={active ? [] : (report?.timeline ?? [])}
      />
    )
  );

  if (active || opening) {
    return (
      <div className="grid gap-6">
        <ReportedProblem investigation={investigation} />
        <LiveProgress
          investigation={investigation}
          collections={data.collections.data?.items ?? []}
          requests={data.requests.data?.items ?? []}
          sent={data.sent.data?.items ?? []}
          withAI={settings.data?.analysisEnabled === true}
          opening={opening}
        />
        {strip}
      </div>
    );
  }

  return (
    <div className="grid gap-7">
      {investigation.status !== "completed" && <WithoutResult data={data} />}
      <QueryView query={data.results} loading="Loading the analysis…">
        {({ items }) =>
          items.length === 0 ? (
            <>
              <ReportedProblem investigation={investigation} />
              {strip}
            </>
          ) : (
            <QueryView query={result} loading="Loading the analysis…">
              {(shown) => {
                const cause = shown.analysis.hypotheses.find(
                  (item) => item.title === summary?.likelyCause?.title,
                );

                return (
                  <WithOutline
                    label="Sections of the analysis"
                    items={sectionsOf(shown.analysis, cause)}
                  >
                    <div className="grid gap-7">
                      <Versions data={data} shown={summary?.version} />
                      <div
                        id="answer"
                        tabIndex={-1}
                        className="grid scroll-mt-28 gap-x-10 gap-y-7 outline-none @min-[54rem]:grid-cols-[17rem_minmax(0,1fr)]"
                      >
                        <ReportedProblem investigation={investigation} />
                        <Section id="result" title="Result">
                          <p className="flex flex-wrap items-baseline gap-x-5 gap-y-1 font-medium">
                            <span className="text-[17px]">
                              {cause?.title ?? "No cause stands out"}
                            </span>
                            {cause !== undefined && (
                              <Confidence value={cause.confidence} />
                            )}
                            <span>
                              {shown.analysis.severityAssessment.level} severity
                            </span>
                          </p>
                          <p className="max-w-[68ch] text-[17px] leading-relaxed">
                            <LinkedText>{shown.analysis.summary}</LinkedText>
                          </p>
                          <Origin result={shown} />
                        </Section>
                      </div>
                      {strip}
                      {shown.analysis.confidenceChanges.length > 0 && (
                        <Notice tone="warn">
                          <p className="font-medium">
                            OpsPilot lowered the confidence the AI gave.
                          </p>
                          <ul>
                            {shown.analysis.confidenceChanges.map((change) => (
                              <li key={`${change.hypothesisId ?? ""}${change.reason}`}>
                                {change.from} to {change.to}: {change.reason}
                              </li>
                            ))}
                          </ul>
                        </Notice>
                      )}
                      <ReportView report={shown.analysis} cause={cause} />
                    </div>
                  </WithOutline>
                );
              }}
            </QueryView>
          )
        }
      </QueryView>
    </div>
  );
}
