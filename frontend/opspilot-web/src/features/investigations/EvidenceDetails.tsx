import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router";
import { QueryView } from "../../shared/components/QueryView";
import type { SectionTarget } from "../../shared/components/SectionNav";
import { Clock, UtcRange } from "../../shared/components/Time";
import { useWorkspace } from "../workspaces/workspace";
import {
  evidenceItemQuery,
  type Evidence,
  type LogContent,
  type MetricContent,
} from "./api";
import { useEvidenceLinks } from "./EvidenceLinks";
import { KindIcon } from "./EvidenceKind";
import type { Use } from "./uses";
import { indentJson, logOf, measure, metricOf, partsOf, titleOf } from "./format";

function Row({ name, children }: { name: string; children: ReactNode }) {
  return (
    <div className="grid grid-cols-[6.5rem_minmax(0,1fr)] gap-3 py-0.5">
      <dt className="text-mute">{name}</dt>
      <dd>{children}</dd>
    </div>
  );
}

function Labels({ values }: { values: Record<string, string> }) {
  return Object.entries(values).map(([name, value]) => (
    <Row key={name} name={name}>
      {value}
    </Row>
  ));
}

const otherLabels = ({ attributes, service, severity }: LogContent) =>
  Object.fromEntries(
    Object.entries(attributes).filter(
      ([name, value]) =>
        !(/service/i.test(name) && value === service) &&
        !(
          /level|severity/i.test(name) && value.toLowerCase() === severity?.toLowerCase()
        ),
    ),
  );

function Metric({ content }: { content: MetricContent }) {
  const { unit, calculatedSummary: values } = content;

  return (
    <>
      <Row name="Highest">
        <strong className="font-semibold">{measure(values.maximum, unit)}</strong> at{" "}
        <Clock value={values.maximumAt} />
      </Row>
      <Row name="Lowest">{measure(values.minimum, unit)}</Row>
      <Row name="Average">{measure(values.average, unit)}</Row>
      <Row name="Start to end">
        {measure(values.first, unit)} to {measure(values.last, unit)}
      </Row>
      <Row name="Unit">{unit}</Row>
      <Row name="Period">
        <UtcRange {...content.timeRange} />
      </Row>
      <Row name="Samples">
        {values.sampleCount}, one every {content.stepSeconds} s
      </Row>
      <Labels values={content.labels} />
    </>
  );
}

function Content({ item }: { item: Evidence }) {
  const metric = metricOf(item);
  const log = logOf(item);

  return (
    <>
      {log !== undefined && (
        <p className="max-h-60 overflow-y-auto rounded-ui bg-canvas p-2.5 font-mono text-[13px] whitespace-pre-wrap">
          {indentJson(log.message)}
        </p>
      )}
      <dl className="text-[14px]">
        {metric !== undefined && <Metric content={metric} />}
        {log !== undefined && (
          <>
            <Row name="Time">
              <Clock value={log.timestamp} />
            </Row>
            {log.severity !== undefined && <Row name="Severity">{log.severity}</Row>}
            {log.service !== undefined && <Row name="Service">{log.service}</Row>}
            <Labels values={otherLabels(log)} />
            {log.isMessageCut && (
              <Row name="Note">The message was longer and is cut.</Row>
            )}
          </>
        )}
        <Row name="Source">{item.source}</Row>
      </dl>
    </>
  );
}

export interface UseGroup {
  title: string;
  to: string;
  uses: Use[];
  none: string;
}

function Uses({ groups }: { groups: UseGroup[] }) {
  return (
    <div className="border-t border-line pt-2 text-[14px]">
      <h4 className="font-semibold">Used in</h4>
      <dl>
        {groups.map(({ title, to, uses, none }) => (
          <Row key={title} name={title}>
            {uses.length === 0 ? (
              <span className="text-mute">{none}</span>
            ) : (
              <ul className="grid justify-items-start gap-0.5">
                {uses.map(({ section, name }) => (
                  <li key={name}>
                    <Link to={to} state={{ section } satisfies SectionTarget}>
                      {name}
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </Row>
        ))}
      </dl>
    </div>
  );
}

interface EvidenceDetailsProps {
  investigationId: string;
  evidenceId: string;
  uses: UseGroup[];
  onClose: () => void;
}

export function EvidenceDetails({
  investigationId,
  evidenceId,
  uses,
  onClose,
}: EvidenceDetailsProps) {
  const { id: workspaceId } = useWorkspace();
  const { items, namesById } = useEvidenceLinks();
  const listed = items.get(evidenceId);
  const query = useQuery({
    ...evidenceItemQuery(workspaceId, investigationId, evidenceId),
    ...(listed !== undefined && listed.content !== null ? { initialData: listed } : {}),
  });
  const name = namesById.get(evidenceId);

  return (
    <section
      aria-label="Selected evidence"
      aria-live="polite"
      className="border-b border-line"
    >
      <div className="flex items-start justify-between gap-2 px-3.5 pt-3">
        <h3 className="flex flex-wrap items-center gap-x-1.5 font-semibold">
          {listed && <KindIcon kind={partsOf(listed).kind} type={listed.type} />}
          {name !== undefined && <span className="text-accent">{name} </span>}
          {listed ? titleOf(listed) : "Evidence"}
        </h3>
        <button
          type="button"
          aria-label="Close evidence"
          onClick={onClose}
          className="grid size-7 shrink-0 place-items-center rounded-ui text-mute hover:bg-soft hover:text-ink"
        >
          <X size={16} aria-hidden="true" />
        </button>
      </div>
      <QueryView query={query} loading="Loading the evidence…">
        {(item) => (
          <div className="grid gap-2 px-3.5 pt-2 pb-3.5">
            <Content item={item} />
            {uses.length > 0 && <Uses groups={uses} />}
          </div>
        )}
      </QueryView>
    </section>
  );
}
