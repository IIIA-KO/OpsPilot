import { ChevronRight } from "lucide-react";
import { useState } from "react";
import { Button } from "../../shared/components/Button";
import { clockOf } from "../../shared/components/Time";
import type { Evidence } from "./api";
import { useEvidenceLinks } from "./EvidenceLinks";
import { EvidenceNames, EvidenceRow, rowLook } from "./EvidenceRow";
import { momentOf, type EvidenceGroup } from "./format";

const step = 100;

function Single({ item }: { item: Evidence }) {
  const { selected, select } = useEvidenceLinks();

  return (
    <button
      type="button"
      aria-pressed={selected === item.id}
      onClick={(event) => {
        select(item.id, event.currentTarget);
      }}
      className={rowLook}
    >
      <EvidenceRow items={[item]} time={clockOf(momentOf(item))} />
    </button>
  );
}

function Repeated({ items }: { items: EvidenceGroup }) {
  const { selected, select } = useEvidenceLinks();
  const [chosen, setChosen] = useState<boolean>();
  const open = chosen ?? items.some((item) => item.id === selected);
  const last = items.at(-1) ?? items[0];

  return (
    <>
      <button
        type="button"
        aria-expanded={open}
        onClick={() => {
          setChosen(!open);
        }}
        className={rowLook}
      >
        <EvidenceRow
          items={items}
          time={clockOf(momentOf(items[0]))}
          note={
            <span className="flex items-center gap-1 text-mute tabular-nums">
              <ChevronRight
                size={14}
                aria-hidden="true"
                className={`shrink-0 transition-transform duration-150 ${open ? "rotate-90" : ""}`}
              />
              <span>
                <strong className="font-semibold text-ink">{items.length} times</strong>,
                last at {clockOf(momentOf(last))}
              </span>
            </span>
          }
        />
      </button>
      {open && (
        <ul className="grid grid-cols-[repeat(auto-fill,minmax(9.5rem,1fr))] gap-1 px-3.5 pt-1 pb-3">
          {items.map((item) => (
            <li key={item.id}>
              <button
                type="button"
                aria-pressed={selected === item.id}
                onClick={(event) => {
                  select(item.id, event.currentTarget);
                }}
                className="flex min-h-7 w-full items-center justify-between gap-2 rounded-ui border border-line px-2 text-[13px] tabular-nums transition-colors duration-150 hover:bg-soft aria-pressed:border-accent aria-pressed:bg-soft pointer-coarse:min-h-11"
              >
                {clockOf(momentOf(item))} <EvidenceNames items={[item]} />
              </button>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}

export function EvidenceGroups({ groups }: { groups: EvidenceGroup[] }) {
  const { selected } = useEvidenceLinks();
  const [limit, setLimit] = useState(step);
  const position = groups.findIndex((group) =>
    group.some((item) => item.id === selected),
  );
  const shown = Math.max(limit, position + 1);

  return (
    <>
      <ul>
        {groups.slice(0, shown).map((group) => (
          <li key={group[0].id} className="border-b border-line">
            {group.length === 1 ? <Single item={group[0]} /> : <Repeated items={group} />}
          </li>
        ))}
      </ul>
      {groups.length > shown && (
        <div className="p-3.5">
          <Button
            onClick={() => {
              setLimit(shown + step);
            }}
          >
            Show {Math.min(step, groups.length - shown)} more
          </Button>
        </div>
      )}
    </>
  );
}
