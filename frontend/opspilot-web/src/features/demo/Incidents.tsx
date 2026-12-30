import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { useNavigate } from "react-router";
import { serverNow } from "../../shared/api/client";
import { ApiError, messageOf } from "../../shared/api/errors";
import { Button, ButtonLink } from "../../shared/components/Button";
import { Notice } from "../../shared/components/Notice";
import { investigationKeys } from "../investigations/api";
import { useWorkspace } from "../workspaces/workspace";
import { demoApi, demoQuery, type Demo, type DemoRun, type Incident } from "./api";

function useServerNow() {
  const [now, setNow] = useState(serverNow);
  useEffect(() => {
    const timer = setInterval(() => {
      setNow(serverNow());
    }, 1_000);

    return () => {
      clearInterval(timer);
    };
  }, []);

  return now;
}

function until(time: string, now: number): string {
  const seconds = Math.ceil((Date.parse(time) - now) / 1_000);

  return seconds > 0
    ? `in ${String(Math.floor(seconds / 60))}:${String(seconds % 60).padStart(2, "0")}`
    : "in a moment";
}

const length = (seconds: number) =>
  seconds % 60 === 0 ? `${String(seconds / 60)} min` : `${String(seconds)} s`;

const startFailure = (error: Error) =>
  error instanceof ApiError && error.has("Demo.IncidentRunning")
    ? "Another visitor started an incident first. This page now shows it."
    : messageOf(error);

function investigateFailure(error: Error): string {
  if (error instanceof ApiError) {
    if (error.has("Demo.DailyLimitReached")) {
      return "No investigations are left for today.";
    }

    if (error.has("Demo.RunNotFound")) {
      return "Another visitor started a new incident, so the earlier one cannot be investigated any more.";
    }

    if (error.has("Demo.NotReady")) {
      return "The telemetry is not ready yet. Wait a moment and try again.";
    }
  }

  return messageOf(error);
}

interface CurrentRunProps {
  run: DemoRun;
  incident: Incident | undefined;
  now: number;
  left: number;
  busy: boolean;
  onInvestigate: () => void;
}

function CurrentRun({ run, incident, now, left, busy, onInvestigate }: CurrentRunProps) {
  const { path } = useWorkspace();
  const name = incident?.name ?? run.incidentId;
  const running = now < Date.parse(run.endsAt);
  const ready = now >= Date.parse(run.readyAt);
  const started = Date.parse(run.startedAt);
  const total = Date.parse(run.endsAt) - started;
  const done = Math.min(Math.max(now - started, 0), total);
  const investigated = run.investigationId !== null;
  let status = "";
  if (investigated) {
    status = "This incident already has an investigation.";
  } else if (ready) {
    status =
      left > 0
        ? "The telemetry is ready. You can investigate now."
        : "The telemetry is ready, but no investigations are left for today.";
  }

  return (
    <div className="grid justify-items-start gap-3">
      <p className="font-medium">
        {name}: {running ? "running" : "ended"}
      </p>
      {running && (
        <progress
          aria-label={`Progress of ${name}`}
          max={total}
          value={done}
          className="h-2 w-full max-w-md appearance-none [&::-moz-progress-bar]:bg-accent [&::-webkit-progress-bar]:bg-soft [&::-webkit-progress-value]:bg-accent"
        />
      )}
      <p className="flex flex-wrap gap-x-5 gap-y-1 text-mute">
        {!ready && !investigated && (
          <span>Can be investigated {until(run.readyAt, now)}</span>
        )}
        {running && <span>Ends {until(run.endsAt, now)}</span>}
        {!running && !investigated && left > 0 && (
          <span>You can still investigate it until the next incident starts.</span>
        )}
      </p>
      <p role="status">{status}</p>
      {run.investigationId !== null ? (
        <ButtonLink to={`${path}/investigations/${run.investigationId}`} look="primary">
          Open the investigation
        </ButtonLink>
      ) : (
        <Button
          look="primary"
          busy={busy}
          disabled={!ready || left <= 0}
          onClick={onInvestigate}
        >
          Investigate
        </Button>
      )}
      {incident !== undefined && (
        <details key={run.id} className="w-full max-w-[68ch]">
          <summary className="font-medium">What really happened</summary>
          <p className="pt-2">{incident.whatHappens}</p>
          <p className="pt-2 text-mute">
            Compare this with the answer of OpsPilot. The AI does not get this text.
          </p>
        </details>
      )}
    </div>
  );
}

interface IncidentsProps {
  demo: Demo;
  telemetry: ReactNode;
}

export function Incidents({ demo, telemetry }: IncidentsProps) {
  const { id: workspaceId, path } = useWorkspace();
  const client = useQueryClient();
  const navigate = useNavigate();
  const now = useServerNow();
  const heading = useRef<HTMLHeadingElement>(null);
  const { queryKey } = demoQuery(workspaceId);
  const refresh = () => client.invalidateQueries({ queryKey });
  const investigate = useMutation({
    mutationFn: (runId: string) => demoApi.investigate(workspaceId, runId),
    onSuccess: async ({ id }) => {
      await client.invalidateQueries({
        queryKey: investigationKeys.all(workspaceId),
      });
      await navigate(`${path}/investigations/${id}`);
    },
    onError: refresh,
  });
  const start = useMutation({
    mutationFn: (incidentId: string) => demoApi.start(workspaceId, incidentId),
    onMutate: () => {
      investigate.reset();
    },
    onSuccess: async (answer) => {
      // A request that is on its way could bring back the state from before the start.
      await client.cancelQueries({ queryKey });
      client.setQueryData(queryKey, answer);
      // The button that was used is disabled now.
      heading.current?.focus();
    },
    onError: refresh,
  });
  const { run, nextStartAt, investigationsLeftToday: left } = demo;
  const nameOf = (id: string) => demo.incidents.find((item) => item.id === id);
  const running = run !== null && now < Date.parse(run.endsAt);
  const showInvestigateFailure =
    investigate.error !== null &&
    (investigate.variables === run?.id ||
      (investigate.error instanceof ApiError &&
        investigate.error.has("Demo.RunNotFound")));

  // "Another visitor was first" is over as soon as an incident can start again.
  const showStartFailure =
    start.error !== null &&
    !(
      nextStartAt === null &&
      start.error instanceof ApiError &&
      start.error.has("Demo.IncidentRunning")
    );

  return (
    <>
      <section aria-labelledby="run-heading" className="grid gap-3">
        <h2
          id="run-heading"
          ref={heading}
          tabIndex={-1}
          className="text-lg font-semibold"
        >
          Current incident
        </h2>
        <div className="grid gap-3 border border-line bg-panel p-3.5">
          {showInvestigateFailure && (
            <Notice tone="bad">{investigateFailure(investigate.error)}</Notice>
          )}
          {run === null ? (
            <p className="text-mute">No incident yet. Start one below.</p>
          ) : (
            <CurrentRun
              run={run}
              incident={nameOf(run.incidentId)}
              now={now}
              left={left}
              busy={investigate.isPending}
              onInvestigate={() => {
                investigate.mutate(run.id);
              }}
            />
          )}
          <p className="text-mute">
            {left > 0
              ? `Investigations left today: ${String(left)}.`
              : "No investigations are left for today. You can still start incidents, watch the telemetry and read earlier investigations. The limit is per day."}
          </p>
        </div>
      </section>
      {run !== null && telemetry}
      <section aria-labelledby="incidents-heading" className="grid gap-3">
        <h2 id="incidents-heading" className="text-lg font-semibold">
          Incidents
        </h2>
        {showStartFailure && <Notice tone="bad">{startFailure(start.error)}</Notice>}
        {nextStartAt !== null && (
          <p id="start-blocked">
            {running
              ? `${nameOf(run.incidentId)?.name ?? "An incident"} is running. After it ends there is a quiet time, so that the telemetry gets back to normal. `
              : "Quiet time, so that the telemetry gets back to normal. "}
            You can start the next incident {until(nextStartAt, now)}.
          </p>
        )}
        <ul className="border border-line bg-panel">
          {demo.incidents.map((incident) => (
            <li
              key={incident.id}
              className="flex flex-wrap items-center justify-between gap-x-6 gap-y-2 border-b border-line px-3.5 py-3 last:border-b-0"
            >
              <div className="grid min-w-0 flex-1 basis-64 gap-0.5">
                <h3 className="font-medium">
                  {incident.name}
                  <span className="font-normal text-mute">
                    {" "}
                    {length(incident.durationSeconds)}
                  </span>
                </h3>
                <p>{incident.summary}</p>
                <p className="text-[14px] text-mute">Symptoms: {incident.symptoms}</p>
              </div>
              <Button
                aria-label={`Start ${incident.name}`}
                aria-describedby={nextStartAt === null ? undefined : "start-blocked"}
                busy={start.isPending && start.variables === incident.id}
                disabled={nextStartAt !== null || start.isPending}
                onClick={() => {
                  start.mutate(incident.id);
                }}
              >
                Start
              </Button>
            </li>
          ))}
        </ul>
      </section>
      {run === null && telemetry}
    </>
  );
}
