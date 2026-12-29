import { Bookmark } from "lucide-react";
import type { ReactNode } from "react";
import type { Evidence } from "./api";
import { useEvidenceLinks } from "./EvidenceLinks";
import { KindIcon } from "./EvidenceKind";
import { lineOf, partsOf } from "./format";

export const rowLook =
  "grid w-full grid-cols-[4.25rem_minmax(0,1fr)] gap-x-2 px-3.5 py-2 text-left text-[13px] transition-colors duration-150 hover:bg-soft aria-pressed:bg-soft @min-[54rem]:grid-cols-[4.25rem_9rem_11rem_minmax(0,1fr)_auto]";

const namesShown = 3;

export function EvidenceNames({ items }: { items: Evidence[] }) {
  const { namesById, cited } = useEvidenceLinks();
  const used = items.filter((item) => cited.has(item.id));
  const [only] = items;
  const name =
    items.length === 1 && only !== undefined ? namesById.get(only.id) : undefined;

  return used.length === 0 ? (
    <span className="text-mute">{name}</span>
  ) : (
    <span className="flex items-center gap-1 font-medium whitespace-nowrap text-accent">
      <Bookmark size={13} aria-hidden="true" className="shrink-0 fill-current" />
      <span className="sr-only">Used in the analysis: </span>
      {used
        .slice(0, namesShown)
        .map((item) => namesById.get(item.id))
        .join(", ")}
      {used.length > namesShown && ` +${String(used.length - namesShown)}`}
    </span>
  );
}

interface EvidenceRowProps {
  items: [Evidence, ...Evidence[]];
  time: ReactNode;
  note?: ReactNode;
}

export function EvidenceRow({ items, time, note }: EvidenceRowProps) {
  const [item] = items;
  const { kind, service } = partsOf(item);

  return (
    <>
      <span className="text-mute tabular-nums">{time}</span>
      <span className="flex flex-wrap items-center gap-x-2 @min-[54rem]:contents">
        <span className="flex items-center gap-1.5 self-start">
          <KindIcon kind={kind} type={item.type} />
          {kind}
        </span>{" "}
        <span className="font-medium">{service}</span>{" "}
        <span className="ml-auto @min-[54rem]:order-1 @min-[54rem]:ml-0 @min-[54rem]:pl-2">
          <EvidenceNames items={items} />
        </span>
      </span>{" "}
      <span className="col-start-2 grid @min-[54rem]:col-start-auto">
        <span
          className={`line-clamp-2 ${item.type === "log" ? "font-mono" : "tabular-nums"}`}
        >
          {lineOf(item)}
        </span>
        {note}
      </span>
    </>
  );
}
