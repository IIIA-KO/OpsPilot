import { useQuery, useQueryClient } from "@tanstack/react-query";
import { X } from "lucide-react";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useState,
  type ReactNode,
} from "react";
import { Link } from "react-router";
import { useWorkspace } from "../workspaces/workspace";
import { investigationKeys, runsQuery, type AnalysisRun } from "./api";

interface Watched {
  id: string;
  title: string;
  runIds: string[];
}

type Watch = (investigation: { id: string; title: string }, runIds: string[]) => void;

const AnalysisWatchContext = createContext<Watch | null>(null);

export function useAnalysisWatch() {
  const watch = useContext(AnalysisWatchContext);
  if (!watch) {
    throw new Error("Watching an analysis needs a workspace");
  }

  return watch;
}

function Message({
  investigation,
  run,
  onClose,
}: {
  investigation: Watched;
  run: AnalysisRun;
  onClose: () => void;
}) {
  const { path } = useWorkspace();
  const version = run.resultVersion;

  return (
    <div
      className={`flex items-start gap-3 rounded-ui border bg-panel p-3.5 shadow-[0_8px_24px_rgb(0_0_0/0.18)] ${run.status === "failed" ? "border-warn" : "border-good"}`}
    >
      <div className="grid min-w-0 flex-1 gap-1">
        <p className="font-medium">
          {run.status === "failed"
            ? "The new analysis failed"
            : "The new analysis is ready"}
        </p>
        <p className="break-words text-mute">{investigation.title}</p>
        {run.failure !== null && <p>{run.failure.message}</p>}
        {version !== null && (
          <Link
            to={`${path}/investigations/${investigation.id}?version=${String(version)}`}
            onClick={onClose}
            className="justify-self-start"
          >
            Show version {version}
          </Link>
        )}
      </div>
      <button
        type="button"
        aria-label="Close message"
        onClick={onClose}
        className="rounded-ui p-1 text-mute hover:bg-soft hover:text-ink pointer-coarse:p-2.5"
      >
        <X size={18} aria-hidden="true" />
      </button>
    </div>
  );
}

function Messages({
  investigation,
  onClose,
}: {
  investigation: Watched;
  onClose: (runId: string) => void;
}) {
  const { id: workspaceId } = useWorkspace();
  const client = useQueryClient();
  const { id, runIds } = investigation;
  const runs = useQuery(runsQuery(workspaceId, id));
  const finished =
    runs.data?.items.filter(
      (run) => run.status !== "pending" && runIds.includes(run.id),
    ) ?? [];
  const newest = finished
    .map((run) => run.id)
    .toSorted()
    .join(" ");
  useEffect(() => {
    if (newest !== "") {
      void client.invalidateQueries({ queryKey: investigationKeys.one(workspaceId, id) });
    }
  }, [client, workspaceId, id, newest]);

  return finished.map((run) => (
    <Message
      key={run.id}
      investigation={investigation}
      run={run}
      onClose={() => {
        onClose(run.id);
      }}
    />
  ));
}

// Lives above the pages, so the message also reaches a person who went on to something else.
export function AnalysisWatch({ children }: { children: ReactNode }) {
  const [watched, setWatched] = useState<Watched[]>([]);
  const watch = useCallback<Watch>(({ id, title }, runIds) => {
    setWatched((current) => {
      const known = current.find((item) => item.id === id);
      const added = runIds.filter((runId) => known?.runIds.includes(runId) !== true);

      return added.length === 0
        ? current
        : [
            ...current.filter((item) => item !== known),
            { id, title, runIds: [...(known?.runIds ?? []), ...added] },
          ];
    });
  }, []);

  return (
    <AnalysisWatchContext value={watch}>
      {children}
      <div
        aria-live="polite"
        className="fixed right-4 bottom-4 z-20 grid w-[min(22rem,calc(100vw-2rem))] gap-2"
      >
        {watched.map((item) => (
          <Messages
            key={item.id}
            investigation={item}
            onClose={(runId) => {
              setWatched((current) =>
                current.flatMap((other) => {
                  const runIds =
                    other.id === item.id
                      ? other.runIds.filter((value) => value !== runId)
                      : other.runIds;

                  return runIds.length === 0 ? [] : [{ ...other, runIds }];
                }),
              );
            }}
          />
        ))}
      </div>
    </AnalysisWatchContext>
  );
}
