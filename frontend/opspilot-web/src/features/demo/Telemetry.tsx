import { useState } from "react";
import { Clock } from "../../shared/components/Time";
import type { Demo, ServiceReading } from "./api";

// Readings move a little all the time. Only a change that means something is marked.
const columns = [
  {
    key: "requestsPerMinute",
    name: "Requests per minute",
    changed: (before: number, now: number) => Math.abs(now - before) >= before * 0.1,
  },
  {
    key: "errorPercent",
    name: "Errors (%)",
    changed: (before: number, now: number) => Math.abs(now - before) >= 0.5,
  },
  {
    key: "p95Milliseconds",
    name: "p95 (ms)",
    changed: (before: number, now: number) => Math.abs(now - before) >= before * 0.1,
  },
] as const;

interface ReadingProps {
  value: number;
  before: number | undefined;
  changed: (before: number, now: number) => boolean;
}

function Reading({ value, before, changed }: ReadingProps) {
  const moved = before !== undefined && before !== value && changed(before, value);

  return (
    <td className={`px-3 py-1.5 text-right ${moved ? "bg-soft font-semibold" : ""}`}>
      {moved && <span aria-hidden="true">{value > before ? "▲ " : "▼ "}</span>}
      {value}
      {moved && (
        <span className="sr-only">{value > before ? ", went up" : ", went down"}</span>
      )}
    </td>
  );
}

interface TelemetryProps {
  demo: Demo;
  readAt: number;
}

export function Telemetry({ demo, readAt }: TelemetryProps) {
  const [readings, setReadings] = useState<{
    at: number;
    now: ServiceReading[];
    before: ServiceReading[];
  }>({ at: readAt, now: demo.services, before: [] });
  if (readings.at !== readAt) {
    setReadings({ at: readAt, now: demo.services, before: readings.now });
  }

  return (
    <section aria-labelledby="telemetry-heading" className="grid gap-3">
      <div>
        <h2 id="telemetry-heading" className="text-lg font-semibold">
          Live telemetry
        </h2>
        <p className="text-mute">
          The last minute of the sample shop. An arrow marks a value that changed a lot
          since the reading before.
        </p>
      </div>
      <div className="overflow-x-auto border border-line bg-panel">
        <table className="w-full text-[14px]">
          <thead>
            <tr className="border-b border-line text-mute">
              <th scope="col" className="px-3 py-1.5 text-left font-medium">
                Service
              </th>
              {columns.map(({ key, name }) => (
                <th key={key} scope="col" className="px-3 py-1.5 text-right font-medium">
                  {name}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {demo.services.map((service) => {
              const before = readings.before.find((item) => item.name === service.name);

              return (
                <tr key={service.name} className="border-b border-line last:border-b-0">
                  <th scope="row" className="px-3 py-1.5 text-left font-medium">
                    {service.name}
                  </th>
                  {columns.map(({ key, changed }) => (
                    <Reading
                      key={key}
                      value={service[key]}
                      before={before?.[key]}
                      changed={changed}
                    />
                  ))}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <h3 className="font-semibold">Newest error lines (UTC)</h3>
      {demo.errorLogs.length === 0 ? (
        <p className="text-mute">No error lines right now.</p>
      ) : (
        <ul className="border border-line bg-panel font-mono text-[13px]">
          {demo.errorLogs.map((line, index) => (
            <li
              key={`${line.time}-${String(index)}`}
              className="flex flex-wrap gap-x-3 border-b border-line px-3 py-1.5 last:border-b-0"
            >
              <Clock value={line.time} />
              <span className="font-medium">{line.service}</span>
              <span className="min-w-0">{line.message}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
