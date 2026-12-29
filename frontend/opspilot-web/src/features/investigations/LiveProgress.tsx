import { useEffect, useState } from "react";
import { SetupSteps, type SetupStep } from "../../shared/components/SetupSteps";
import type { EvidenceCollection, EvidenceRequest, Investigation, SentToAI } from "./api";
import { count, duration } from "./format";

function Elapsed({ since }: { since: string }) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => {
      setNow(Date.now());
    }, 1000);

    return () => {
      clearInterval(timer);
    };
  }, []);

  return <span className="tabular-nums">{duration(now - Date.parse(since))}</span>;
}

interface LiveProgressProps {
  investigation: Investigation;
  collections: EvidenceCollection[];
  requests: EvidenceRequest[];
  sent: SentToAI[];
  withAI: boolean;
  opening: boolean;
}

export function LiveProgress({
  investigation,
  collections,
  requests,
  sent,
  withAI,
  opening,
}: LiveProgressProps) {
  const last = sent.at(-1);
  const collected =
    collections.reduce((sum, item) => sum + item.itemCount, 0) +
    requests.reduce((sum, item) => sum + item.itemCount, 0);
  const failed = collections.filter((item) => item.outcome === "failed").length;
  const collectionNote =
    collections.length === 0
      ? "Reading metrics and logs"
      : `${count(collected, "item")} from ${count(collections.length, "query", "queries")}${failed > 0 ? `, ${String(failed)} failed` : ""}`;
  const asking = last?.purpose === "evidence-requests";
  const analysisNote =
    last === undefined
      ? undefined
      : asking
        ? undefined
        : `${last.model.name} reads ${count(last.evidenceCount, "item")} and writes the analysis`;

  const steps: SetupStep[] = [
    {
      title: "Collect evidence",
      note:
        investigation.startedAt === null ? "Waiting for a free worker" : collectionNote,
      state: last === undefined ? "busy" : "done",
    },
    ...(asking || requests.length > 0
      ? [
          {
            title: "Look closer",
            note:
              requests.length > 0
                ? `The AI asked ${count(requests.length, "more question")}`
                : `${last?.model.name ?? "The AI"} checks whether it needs more evidence`,
            state: asking ? ("busy" as const) : ("done" as const),
          },
        ]
      : []),
    ...(withAI
      ? [
          {
            title: "Explain it",
            ...(analysisNote === undefined ? {} : { note: analysisNote }),
            state: last === undefined || asking ? ("later" as const) : ("busy" as const),
          },
        ]
      : []),
  ];

  return (
    <section
      aria-label="Progress"
      className="grid gap-4 rounded-ui border border-line bg-panel p-4"
    >
      <p className="flex justify-between gap-4 font-medium">
        <span role="status">
          {investigation.cancellationRequested
            ? "Cancelling"
            : opening
              ? "Opening the analysis"
              : last === undefined
                ? "Collecting evidence"
                : "The AI is working on it"}
        </span>
        <Elapsed since={investigation.startedAt ?? investigation.createdAt} />
      </p>
      <SetupSteps steps={steps} />
      <p className="text-[14px] text-mute">
        You can already read the evidence. This page updates itself, and you can leave it.
      </p>
    </section>
  );
}
