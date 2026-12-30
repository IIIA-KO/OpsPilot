import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { messageOf } from "../../shared/api/errors";
import { Button } from "../../shared/components/Button";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { usePageTitle } from "../../shared/usePageTitle";
import { useWorkspace } from "../workspaces/workspace";
import { demoQuery } from "./api";
import { HowItWorks } from "./HowItWorks";
import { Incidents } from "./Incidents";
import { Recordings } from "./Recordings";
import { Telemetry } from "./Telemetry";

const steps = [
  ["Start an incident", "Choose one of the six below. It breaks the sample shop."],
  ["Watch the telemetry", "See errors and slow answers appear."],
  ["Let OpsPilot investigate", "It reads the data and explains what likely happened."],
] as const;

export function DemoPage() {
  usePageTitle("Demo");
  const { id } = useWorkspace();
  const demo = useQuery(demoQuery(id));
  // A new attempt without data clears the error, and the page would flicker back to loading.
  const [failure, setFailure] = useState<Error>();
  if (demo.error !== null && demo.error !== failure) {
    setFailure(demo.error);
  }

  return (
    <div className="@container grid max-w-[64rem] grid-cols-[minmax(0,1fr)] gap-8 p-5">
      <div className="grid gap-3">
        <h1 className="text-xl font-semibold">Demo</h1>
        {demo.data?.mode === "Recorded" && (
          <p className="max-w-[68ch]">
            Each incident broke a small sample shop, and OpsPilot investigated it with a
            real AI model. You see the recorded result: the evidence, the analysis and the
            RCA document, exactly as OpsPilot wrote them. Nothing here calls an AI.
          </p>
        )}
        {demo.data?.mode === "Live" && (
          <ol className="grid gap-x-8 gap-y-2 @min-[46rem]:grid-cols-3">
            {steps.map(([title, note], index) => (
              <li key={title} className="border-t-2 border-accent pt-2">
                <p className="font-medium">
                  {index + 1}. {title}
                </p>
                <p className="text-mute">{note}</p>
              </li>
            ))}
          </ol>
        )}
      </div>
      {demo.data === undefined && failure !== undefined ? (
        <div className="grid justify-items-start gap-3">
          <Notice tone="bad">{messageOf(failure)}</Notice>
          <Button
            busy={demo.isFetching}
            onClick={() => {
              void demo.refetch();
            }}
          >
            Try again
          </Button>
        </div>
      ) : (
        <QueryView query={demo} loading="Loading the demo…">
          {(data) => (
            <div className="grid grid-cols-[minmax(0,1fr)] gap-8">
              {data.mode === "Recorded" ? (
                <Recordings incidents={data.incidents} />
              ) : (
                <Incidents
                  demo={data}
                  telemetry={<Telemetry demo={data} readAt={demo.dataUpdatedAt} />}
                />
              )}
            </div>
          )}
        </QueryView>
      )}
      <HowItWorks />
    </div>
  );
}
