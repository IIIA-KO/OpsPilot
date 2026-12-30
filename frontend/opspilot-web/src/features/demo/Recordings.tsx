import { ButtonLink } from "../../shared/components/Button";
import { dayOf } from "../../shared/components/Time";
import { useWorkspace } from "../workspaces/workspace";
import type { Incident } from "./api";

export function Recordings({ incidents }: { incidents: Incident[] }) {
  const { path } = useWorkspace();

  return (
    <section aria-labelledby="incidents-heading" className="grid gap-3">
      <h2 id="incidents-heading" className="text-lg font-semibold">
        Choose an incident
      </h2>
      <ul className="border border-line bg-panel">
        {incidents.map((incident) => (
          <li
            key={incident.id}
            className="grid gap-2 border-b border-line px-3.5 py-3 last:border-b-0"
          >
            <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-2">
              <div className="grid min-w-0 flex-1 basis-64 gap-0.5">
                <h3 className="font-medium">{incident.name}</h3>
                <p>{incident.symptoms}</p>
                {incident.recording !== null && (
                  <p className="text-[14px] text-mute">
                    Recorded on {dayOf(incident.recording.recordedAt)} with{" "}
                    {incident.recording.model}
                  </p>
                )}
              </div>
              {incident.recording !== null && (
                <ButtonLink
                  to={`${path}/investigations/${incident.recording.investigationId}`}
                  aria-label={`Open the investigation of ${incident.name}`}
                >
                  Open the investigation
                </ButtonLink>
              )}
            </div>
            <details className="max-w-[68ch]">
              <summary>What really happened</summary>
              <p className="pt-2">{incident.whatHappens}</p>
              <p className="pt-2 text-mute">
                Compare this with the answer of OpsPilot. The AI did not get this text.
              </p>
            </details>
          </li>
        ))}
      </ul>
    </section>
  );
}
