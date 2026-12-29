import { useEffect, useRef, useState } from "react";
import { Button } from "../../shared/components/Button";
import { clockOf } from "../../shared/components/Time";
import type { Evidence } from "./api";
import { useEvidenceLinks } from "./EvidenceLinks";
import { EvidenceRow, rowLook } from "./EvidenceRow";
import { momentOf } from "./format";

const step = 100;

export function EvidenceList({ items }: { items: Evidence[] }) {
  const { selected, select } = useEvidenceLinks();
  const [limit, setLimit] = useState(step);
  const list = useRef<HTMLUListElement>(null);
  const position = items.findIndex((item) => item.id === selected);
  const shown = Math.max(limit, position + 1);
  useEffect(() => {
    const row = list.current?.children[position];
    const pane = list.current?.closest<HTMLElement>("[data-scroll-pane]");
    if (row === undefined || !pane) {
      return;
    }

    // scrollIntoView would move the page as well, away from the text that the reader is at.
    const [inner, outer] = [row.getBoundingClientRect(), pane.getBoundingClientRect()];
    if (inner.top < outer.top) {
      pane.scrollTop += inner.top - outer.top;
    } else if (inner.bottom > outer.bottom) {
      pane.scrollTop += inner.bottom - outer.bottom;
    }
  }, [position]);

  return (
    <>
      <ul ref={list}>
        {items.slice(0, shown).map((item) => (
          <li key={item.id} className="border-b border-line">
            <button
              type="button"
              aria-pressed={selected === item.id}
              onClick={() => {
                select(item.id);
              }}
              className={rowLook}
            >
              <EvidenceRow items={[item]} time={clockOf(momentOf(item))} />
            </button>
          </li>
        ))}
      </ul>
      {items.length > shown && (
        <div className="p-3.5">
          <Button
            onClick={() => {
              setLimit(shown + step);
            }}
          >
            Show {Math.min(step, items.length - shown)} more
          </Button>
        </div>
      )}
    </>
  );
}
