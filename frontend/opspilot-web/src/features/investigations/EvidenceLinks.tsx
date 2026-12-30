import { createContext, useContext, useMemo, useState, type ReactNode } from "react";
import type { Evidence, Report } from "./api";
import { citedIn, lineOf } from "./format";
import { splitQuotes } from "./rcaText";

interface EvidenceLinksValue {
  names: Partial<Record<string, string>>;
  namesById: Map<string, string>;
  cited: ReadonlySet<string>;
  items: Map<string, Evidence>;
  loaded: boolean;
  selected: string | null;
  select: (id: string, from?: HTMLElement) => void;
}

const EvidenceLinksContext = createContext<EvidenceLinksValue | null>(null);

interface EvidenceLinksProps {
  report: Report | undefined;
  evidence: Evidence[] | undefined;
  selected: string | null;
  onSelect: (id: string, from?: HTMLElement) => void;
  children: ReactNode;
}

export function EvidenceLinks({
  report,
  evidence,
  selected,
  onSelect,
  children,
}: EvidenceLinksProps) {
  const value = useMemo(() => {
    const names = report?.evidenceNames ?? {};

    return {
      names,
      namesById: new Map(
        Object.entries(names).flatMap(([name, id]) =>
          id === undefined ? [] : [[id, name] as const],
        ),
      ),
      cited: report === undefined ? new Set<string>() : citedIn(report),
      items: new Map(evidence?.map((item) => [item.id, item])),
      loaded: evidence !== undefined,
      selected,
      select: onSelect,
    };
  }, [report, evidence, selected, onSelect]);

  return <EvidenceLinksContext value={value}>{children}</EvidenceLinksContext>;
}

export function useEvidenceLinks() {
  const value = useContext(EvidenceLinksContext);
  if (!value) {
    throw new Error("Evidence links need an investigation page");
  }

  return value;
}

function EvidenceChip({ id, against = false }: { id: string; against?: boolean }) {
  const { namesById, items, loaded, selected, select } = useEvidenceLinks();
  const name = namesById.get(id) ?? "Evidence";
  const item = items.get(id);
  if (loaded && item === undefined) {
    return (
      <span
        title="This evidence was removed. The analysis is kept."
        className="px-1 text-[13px] text-mute line-through"
      >
        {name}
        <span className="sr-only"> (removed)</span>
      </span>
    );
  }

  const tone = against ? "bg-bad-soft text-bad" : "bg-soft text-accent";

  return (
    <button
      type="button"
      title={item && lineOf(item)}
      aria-label={`Show evidence ${name}`}
      aria-pressed={selected === id}
      onClick={(event) => {
        select(id, event.currentTarget);
      }}
      className={`rounded-ui px-1.5 text-[13px] font-medium transition-colors duration-150 hover:underline aria-pressed:bg-accent aria-pressed:text-on-accent ${tone}`}
    >
      {name}
    </button>
  );
}

const shownAtFirst = 6;

export function EvidenceChips({
  ids,
  label = "Evidence",
  against = false,
}: {
  ids: string[];
  label?: string;
  against?: boolean;
}) {
  const [all, setAll] = useState(false);
  if (ids.length === 0) {
    return null;
  }

  const shown = all ? ids : ids.slice(0, shownAtFirst);

  return (
    <div className="flex flex-wrap items-center gap-1">
      <span className="mr-1 text-[13px] text-mute">{label}</span>
      {shown.map((id) => (
        <EvidenceChip key={id} id={id} against={against} />
      ))}
      {shown.length < ids.length && (
        <button
          type="button"
          className="px-1 text-[13px] text-accent underline"
          onClick={() => {
            setAll(true);
          }}
        >
          {ids.length - shown.length} more
        </button>
      )}
    </div>
  );
}

// The AI writes names like "E5" inside its sentences. Only names it was given become links.
export function LinkedText({ children }: { children: string }) {
  const { names } = useEvidenceLinks();

  return splitQuotes(children).map((quoteOrText, position) =>
    position % 2 === 1
      ? quoteOrText
      : quoteOrText.split(/\b(E\d{1,4})\b/).map((part, index) => {
          const id = index % 2 === 1 ? names[part] : undefined;

          return id === undefined ? (
            part
          ) : (
            <EvidenceChip key={`${String(position)}-${String(index)}`} id={id} />
          );
        }),
  );
}
