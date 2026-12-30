import { useState, type KeyboardEvent, type ReactNode } from "react";
import { clockOf } from "../../shared/components/Time";
import type { Evidence, Report } from "./api";
import { useEvidenceLinks } from "./EvidenceLinks";
import {
  count,
  lineOf,
  measure,
  metricOf,
  momentOf,
  titleOf,
  withoutCopies,
} from "./format";

const buckets = 60;

const maximumRows = 4;

interface Row {
  label: string;
  text: string;
}

interface Tip {
  heading: string;
  rows: Row[];
}

interface Mark {
  at: number;
  time: string;
  label: string;
  rows: Row[];
  evidenceId: string | undefined;
}

const first = (range: string) => range.split(" to ")[0] ?? range;

// Events of one incident often happen seconds apart, so marks that would overlap become one.
function merge(marks: Mark[]): Mark[] {
  const merged: Mark[] = [];
  for (const mark of marks.toSorted((a, b) => a.at - b.at)) {
    const last = merged.at(-1);
    if (last !== undefined && mark.at - last.at < 6) {
      last.rows = [...last.rows, ...mark.rows];
      last.time =
        first(last.time) === mark.time
          ? mark.time
          : `${first(last.time)} to ${mark.time}`;
      last.label =
        mark.label === "" ? "" : `${last.label.split("–")[0] ?? ""}–${mark.label}`;
      last.evidenceId ??= mark.evidenceId;
    } else {
      merged.push({ ...mark });
    }
  }

  return merged;
}

function linesOf(items: Evidence[]): Row[] {
  const lines = new Map<string, number>();
  for (const item of items) {
    const [title = "", source = title] = titleOf(item).split(", ");
    const line = `${source}: ${lineOf(item)}`;
    lines.set(line, (lines.get(line) ?? 0) + 1);
  }

  return [...lines]
    .toSorted(([, a], [, b]) => b - a)
    .map(([text, times]) => ({ label: `${String(times)}×`, text }));
}

interface HintProps {
  at: number;
  tip: Tip;
  side: string;
}

function Hint({ at, tip: { heading, rows }, side }: HintProps) {
  const more = rows.length - maximumRows;

  return (
    <div
      aria-hidden="true"
      // Moving it by its own share keeps it inside the strip at both ends.
      style={{ left: `${String(at)}%`, transform: `translateX(-${String(at)}%)` }}
      className={`${side} pointer-events-none absolute z-20 my-1.5 grid w-max max-w-[min(26rem,100%)] gap-1 rounded-ui border border-mute bg-panel px-3 py-2 text-[13px] text-ink`}
    >
      <p className="font-semibold tabular-nums">{heading}</p>
      {rows.slice(0, maximumRows).map((row, index) => (
        <p key={index} className="flex gap-2">
          {row.label !== "" && (
            <span className="shrink-0 text-mute tabular-nums">{row.label}</span>
          )}
          <span className="line-clamp-3 min-w-0 wrap-anywhere">{row.text}</span>
        </p>
      ))}
      {more > 0 && <p className="text-mute">and {more} more</p>}
    </div>
  );
}

type Show = (
  at: number,
  tip: Tip,
) => {
  onPointerEnter: () => void;
  onPointerLeave: () => void;
  onFocus: () => void;
  onBlur: () => void;
  onKeyDown: (event: KeyboardEvent) => void;
};

interface TrackProps {
  name: string;
  hint: "bottom-full" | "top-full";
  children: (show: Show) => ReactNode;
}

function Track({ name, hint, children }: TrackProps) {
  const [shown, setShown] = useState<{ at: number; tip: Tip }>();
  const hide = () => {
    setShown(undefined);
  };
  const show: Show = (at, tip) => {
    const open = () => {
      setShown({ at, tip });
    };

    return {
      onPointerEnter: open,
      onPointerLeave: hide,
      onFocus: open,
      onBlur: hide,
      onKeyDown: (event) => {
        if (event.key === "Escape") {
          hide();
        }
      },
    };
  };

  return (
    <div className="grid grid-cols-[5.5rem_minmax(0,1fr)] items-center gap-2 sm:grid-cols-[7.5rem_minmax(0,1fr)]">
      <span className="text-[13px] text-mute">{name}</span>
      <div className="relative h-7 border-b border-line">
        {children(show)}
        {shown && <Hint {...shown} side={hint} />}
      </div>
    </div>
  );
}

interface TimelineStripProps {
  range: { from: string; to: string };
  evidence: Evidence[];
  events: Report["timeline"];
}

export function TimelineStrip({ range, evidence, events }: TimelineStripProps) {
  const { names, select } = useEvidenceLinks();
  const start = Date.parse(range.from);
  const length = Date.parse(range.to) - start;
  const place = (time: string) => ((Date.parse(time) - start) / length) * 100;
  const inside = (at: number) => at >= 0 && at <= 100;

  const clockAt = (part: number) =>
    clockOf(new Date(start + part * length).toISOString());

  const bars = (name: string, items: Evidence[], color: string) => {
    const groups = new Map<number, Evidence[]>();
    for (const item of items) {
      const at = place(momentOf(item));
      if (inside(at)) {
        const bucket = Math.min(buckets - 1, Math.floor((at / 100) * buckets));
        groups.set(bucket, [...(groups.get(bucket) ?? []), item]);
      }
    }

    const highest = Math.max(1, ...[...groups.values()].map((group) => group.length));

    return groups.size === 0 ? null : (
      <Track name={name} hint="bottom-full">
        {(show) =>
          [...groups].map(([bucket, group]) => (
            <button
              key={bucket}
              type="button"
              // The evidence list below offers the same items to the keyboard.
              tabIndex={-1}
              aria-hidden="true"
              {...show(((bucket + 0.5) / buckets) * 100, {
                heading: `${clockAt(bucket / buckets)} to ${clockAt((bucket + 1) / buckets)} UTC, ${count(group.length, "line")}`,
                rows: linesOf(group),
              })}
              onClick={(event) => {
                const [item] = group;
                if (item !== undefined) {
                  select(item.id, event.currentTarget);
                }
              }}
              className="group absolute inset-y-0 flex items-end px-px"
              style={{
                left: `${String((bucket / buckets) * 100)}%`,
                width: `${String(100 / buckets)}%`,
              }}
            >
              <span
                className={`w-full rounded-t-[2px] group-hover:opacity-70 ${color}`}
                style={{ height: `${String(20 + (group.length / highest) * 80)}%` }}
              />
            </button>
          ))
        }
      </Track>
    );
  };

  const marks = (name: string, items: Mark[], look: string) => {
    const shown = merge(items.filter(({ at }) => inside(at)));

    return shown.length === 0 ? null : (
      <Track name={name} hint="top-full">
        {(show) =>
          shown.map((mark) => (
            <button
              key={mark.at}
              type="button"
              aria-disabled={mark.evidenceId === undefined}
              {...show(mark.at, { heading: `${mark.time} UTC`, rows: mark.rows })}
              onClick={(event) => {
                if (mark.evidenceId !== undefined) {
                  select(mark.evidenceId, event.currentTarget);
                }
              }}
              className="absolute top-0.5 grid h-6 min-w-6 -translate-x-1/2 place-items-center transition-opacity hover:opacity-70 aria-disabled:cursor-default"
              style={{ left: `${String(Math.min(98, Math.max(2, mark.at)))}%` }}
            >
              <span className={look}>{mark.label}</span>
              <span className="sr-only">
                {[`${mark.time} UTC`, ...mark.rows.map((row) => row.text)].join(". ")}
              </span>
            </button>
          ))
        }
      </Track>
    );
  };

  const items = withoutCopies(evidence, names);
  const logs = items.filter((item) => item.type === "log");
  const peaks = items.flatMap((item) => {
    const metric = metricOf(item);
    if (metric === undefined) {
      return [];
    }

    const values = metric.calculatedSummary;

    return values.minimum === values.maximum
      ? []
      : [
          {
            at: place(values.maximumAt),
            label: "",
            time: clockOf(values.maximumAt),
            rows: [
              {
                label: "",
                text: `${titleOf(item)}: highest at ${measure(values.maximum, metric.unit)}, lowest was ${measure(values.minimum, metric.unit)}`,
              },
            ],
            evidenceId: item.id,
          },
        ];
  });

  return (
    <section aria-label="Timeline of the evidence" className="grid gap-1">
      {bars(
        "Error logs",
        logs.filter((item) => item.signal === "error-logs"),
        "bg-bad",
      )}
      {bars(
        "Other logs",
        logs.filter((item) => item.signal !== "error-logs"),
        "bg-mute",
      )}
      {marks("Metric peaks", peaks, "size-3 rotate-45 border-2 border-accent bg-panel")}
      {marks(
        "In the analysis",
        events.map((event, index) => ({
          at: place(event.time),
          label: String(index + 1),
          time: clockOf(event.time),
          rows: [{ label: String(index + 1), text: event.description }],
          evidenceId: event.evidenceIds[0],
        })),
        "rounded-ui bg-accent px-1.5 text-[13px] font-semibold whitespace-nowrap text-on-accent",
      )}
      <div className="grid grid-cols-[5.5rem_minmax(0,1fr)] gap-2 text-[13px] text-mute sm:grid-cols-[7.5rem_minmax(0,1fr)]">
        <span>UTC</span>
        <span className="flex justify-between tabular-nums">
          {[0, 0.5, 1].map((part) => (
            <span key={part}>{clockAt(part).slice(0, 5)}</span>
          ))}
        </span>
      </div>
    </section>
  );
}
