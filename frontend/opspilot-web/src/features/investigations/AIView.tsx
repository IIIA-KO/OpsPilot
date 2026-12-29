import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { QueryView } from "../../shared/components/QueryView";
import { Status } from "../../shared/components/Status";
import { Time, UtcRange } from "../../shared/components/Time";
import { labelOf } from "../ai/api";
import { useWorkspace } from "../workspaces/workspace";
import { sentContextQuery, type EvidenceRequest, type SentToAI } from "./api";
import { count, indentJson, requestedSignal } from "./format";
import { useInvestigationPage } from "./useInvestigationData";

const outcomes = {
  collected: "done",
  "no-data": "off",
  failed: "failed",
  rejected: "failed",
} as const;

function Question({ item }: { item: EvidenceRequest }) {
  return (
    <li className="grid gap-1 border-b border-line px-3.5 py-3 last:border-b-0">
      <div className="flex flex-wrap justify-between gap-x-4">
        <h4 className="font-medium">
          {item.signal === null ? "Unknown request" : requestedSignal(item.signal)}
          {item.serviceName !== null && `, ${item.serviceName}`}
        </h4>
        <Status shape={outcomes[item.outcome]}>
          {item.outcome === "collected"
            ? count(item.itemCount, "item")
            : item.outcome === "no-data"
              ? "No data"
              : item.outcome === "rejected"
                ? "Refused"
                : "Failed"}
        </Status>
      </div>
      {item.reason !== null && <p className="max-w-[72ch]">{item.reason}</p>}
      <p className="text-[13px] text-mute">
        Round {item.round}
        {item.from !== null && item.to !== null && (
          <>
            , <UtcRange from={item.from} to={item.to} />
          </>
        )}
        {item.error?.message != null && `. ${item.error.message}`}
      </p>
    </li>
  );
}

function SentItem({
  item,
  investigationId,
}: {
  item: SentToAI;
  investigationId: string;
}) {
  const { id: workspaceId } = useWorkspace();
  const [open, setOpen] = useState(false);
  const context = useQuery(
    sentContextQuery(workspaceId, investigationId, open ? item.id : null),
  );

  return (
    <details
      className="border-b border-line last:border-b-0"
      onToggle={(event) => {
        setOpen(event.currentTarget.open);
      }}
    >
      <summary className="px-3.5 py-3">
        <span className="font-medium">
          {item.purpose === "analysis"
            ? "To write the analysis"
            : "To ask for more evidence"}
        </span>
        <span className="block text-[13px] text-mute">
          {labelOf({
            name: item.model.providerName ?? item.model.provider,
            model: item.model.name,
          })}
          , {count(item.evidenceCount, "item")}, <Time value={item.createdAt} />
        </span>
      </summary>
      {open && (
        <QueryView query={context} loading="Loading what was sent…">
          {({ context: text }) => (
            <pre
              // Long text scrolls, and only a focusable region scrolls by keyboard.
              // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex
              tabIndex={0}
              aria-label="Text sent to the AI"
              className="max-h-[60dvh] overflow-auto border-t border-line bg-canvas p-3.5 font-mono text-[13px] whitespace-pre-wrap"
            >
              {indentJson(text)}
            </pre>
          )}
        </QueryView>
      )}
    </details>
  );
}

export function AIView() {
  const { investigation, requests, sent } = useInvestigationPage();

  return (
    <div className="grid gap-7">
      <section className="grid gap-3">
        <h3 className="text-lg font-semibold">What was sent</h3>
        <p className="max-w-[72ch] text-mute">
          The evidence and details each AI request contained, with line breaks added for
          reading. Secrets were removed before they left OpsPilot.
        </p>
        <QueryView query={sent} loading="Loading the requests…">
          {({ items }) =>
            items.length === 0 ? (
              <p>Nothing was sent to an AI for this investigation.</p>
            ) : (
              <div className="border border-line bg-panel">
                {items.map((item) => (
                  <SentItem
                    key={item.id}
                    item={item}
                    investigationId={investigation.id}
                  />
                ))}
              </div>
            )
          }
        </QueryView>
      </section>
      <section className="grid gap-3">
        <h3 className="text-lg font-semibold">What the AI asked for</h3>
        <p className="max-w-[72ch] text-mute">
          The AI can ask for more metrics and logs from a fixed list. It never reaches
          your systems itself.
        </p>
        <QueryView query={requests} loading="Loading the questions…">
          {({ items }) =>
            items.length === 0 ? (
              <p>It asked for nothing more.</p>
            ) : (
              <ul className="border border-line bg-panel">
                {items.map((item) => (
                  <Question key={item.id} item={item} />
                ))}
              </ul>
            )
          }
        </QueryView>
      </section>
    </div>
  );
}
