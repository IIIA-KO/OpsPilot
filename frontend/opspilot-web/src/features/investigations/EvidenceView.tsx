import { Bookmark } from "lucide-react";
import { useDeferredValue, useState, type ReactNode } from "react";
import { Select } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { Button } from "../../shared/components/Button";
import { messageOf } from "../../shared/api/errors";
import { QueryView } from "../../shared/components/QueryView";
import { useSearchParam } from "../../shared/useSearchParam";
import type { Evidence } from "./api";
import { EvidenceGroups } from "./EvidenceGroups";
import { byImportance, KindIcon } from "./EvidenceKind";
import { useEvidenceLinks } from "./EvidenceLinks";
import { count, groupRepeats, lineOf, partsOf, titleOf, withoutCopies } from "./format";
import { Queries } from "./Queries";
import { useInvestigationPage } from "./useInvestigationData";

const field =
  "min-h-9 rounded-ui border border-field bg-panel px-2.5 py-1.5 text-ink pointer-coarse:min-h-11 pointer-coarse:text-base";

interface ChoiceProps {
  chosen: boolean;
  onChoose: () => void;
  amount: number;
  children: ReactNode;
}

function Choice({ chosen, onChoose, amount, children }: ChoiceProps) {
  return (
    <button
      type="button"
      aria-pressed={chosen}
      onClick={onChoose}
      className="flex min-h-8 items-center gap-1.5 rounded-ui border border-line bg-panel px-2.5 text-[14px] transition-colors duration-150 hover:bg-soft aria-pressed:border-accent aria-pressed:bg-soft pointer-coarse:min-h-11"
    >
      {children} <span className="text-mute tabular-nums">{amount}</span>
    </button>
  );
}

const distinct = (values: (string | undefined)[]) =>
  [...new Set(values)].filter((value) => value !== undefined).toSorted();

function Evidences({ collected }: { collected: Evidence[] }) {
  const { names, namesById, cited } = useEvidenceLinks();
  const [kindParam, setKind] = useSearchParam("kind");
  const [serviceParam, setService] = useSearchParam("service");
  const [sourceParam, setSource] = useSearchParam("source");
  const [usedParam, setUsed] = useSearchParam("used");
  const [text, setText] = useState("");
  const wanted = useDeferredValue(text.trim().toLowerCase());

  const items = withoutCopies(collected, names);
  const all = items.map((item) => ({
    item,
    ...partsOf(item),
    text: `${namesById.get(item.id) ?? ""} ${titleOf(item)} ${item.source} ${lineOf(item)}`.toLowerCase(),
  }));
  const kinds = distinct(all.map(({ kind }) => kind)).toSorted(byImportance);
  const services = distinct(all.map(({ service }) => service));
  const sources = distinct(items.map(({ source }) => source));
  const known = (value: string | null, values: string[]) =>
    value !== null && values.includes(value) ? value : null;
  const kind = known(kindParam, kinds);
  const service = known(serviceParam, services);
  const source = known(sourceParam, sources);
  const anyUsed = items.some((item) => cited.has(item.id));
  const used = anyUsed && usedParam === "true";

  const found = all.filter(
    (entry) =>
      (service === null || entry.service === service) &&
      (source === null || entry.item.source === source) &&
      entry.text.includes(wanted),
  );
  const ofKind = found.filter((entry) => kind === null || entry.kind === kind);
  const ofUse = found.filter((entry) => !used || cited.has(entry.item.id));
  const shown = ofKind
    .filter((entry) => !used || cited.has(entry.item.id))
    .map(({ item }) => item);
  const groups = groupRepeats(shown);

  return (
    <>
      <div className="grid gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <input
            type="search"
            aria-label="Search the evidence"
            placeholder="Search the evidence"
            value={text}
            onChange={(event) => {
              setText(event.target.value);
            }}
            className={`${field} min-w-52 flex-1`}
          />
          {services.length > 1 && (
            <Select
              aria-label="Service"
              value={service ?? ""}
              onChange={(event) => {
                setService(event.target.value);
              }}
              className={field}
            >
              <option value="">All services</option>
              {services.map((name) => (
                <option key={name}>{name}</option>
              ))}
            </Select>
          )}
          {sources.length > 1 && (
            <Select
              aria-label="Source"
              value={source ?? ""}
              onChange={(event) => {
                setSource(event.target.value);
              }}
              className={field}
            >
              <option value="">All sources</option>
              {sources.map((name) => (
                <option key={name}>{name}</option>
              ))}
            </Select>
          )}
        </div>
        <div role="group" aria-label="Kind of evidence" className="flex flex-wrap gap-2">
          <Choice
            chosen={kind === null}
            amount={ofUse.length}
            onChoose={() => {
              setKind(null);
            }}
          >
            Everything
          </Choice>
          {kinds.map((name) => (
            <Choice
              key={name}
              chosen={kind === name}
              amount={ofUse.filter((entry) => entry.kind === name).length}
              onChoose={() => {
                setKind(kind === name ? null : name);
              }}
            >
              <KindIcon kind={name} />
              {name}
            </Choice>
          ))}
          {anyUsed && (
            <Choice
              chosen={used}
              amount={ofKind.filter((entry) => cited.has(entry.item.id)).length}
              onChoose={() => {
                setUsed(used ? null : "true");
              }}
            >
              <Bookmark
                size={14}
                aria-hidden="true"
                className="shrink-0 fill-current text-accent"
              />
              Used in the analysis
            </Choice>
          )}
        </div>
        <p role="status" className="text-[14px] text-mute">
          {count(shown.length, "item")}
          {groups.length < shown.length && `, ${String(groups.length)} different`}
        </p>
      </div>
      {shown.length === 0 ? (
        <div className="grid justify-items-start gap-2">
          <p className="text-mute">Nothing matches.</p>
          <Button
            onClick={() => {
              setText("");
              setKind(null, ["service", "source", "used"]);
            }}
          >
            Show everything
          </Button>
        </div>
      ) : (
        <div className="border-x border-t border-line bg-panel">
          <EvidenceGroups groups={groups} />
        </div>
      )}
    </>
  );
}

export function EvidenceView() {
  const { evidence, collections, active } = useInvestigationPage();
  const { selected } = useEvidenceLinks();
  const failed = collections.data?.items.some((item) => item.outcome === "failed");

  return (
    <div className="grid gap-4">
      {collections.isError && collections.data === undefined && (
        <Notice tone="warn">
          <p>{messageOf(collections.error)} The outcome of the queries is not shown.</p>
          <Button
            busy={collections.isFetching}
            onClick={() => {
              void collections.refetch();
            }}
          >
            Try again
          </Button>
        </Notice>
      )}
      {/* On a wide screen they stand in the free column next to the list. */}
      {collections.data !== undefined && collections.data.items.length > 0 && (
        <div className={selected === null && failed === false ? "xl:hidden" : ""}>
          <Queries items={collections.data.items} />
        </div>
      )}
      <QueryView query={evidence} loading="Loading the evidence…">
        {(items) =>
          items.length === 0 ? (
            <p className="text-mute">
              {active
                ? "Nothing collected yet. New items appear here by themselves."
                : "There is no evidence. The queries found nothing, or it was removed after its storage time."}
            </p>
          ) : (
            <Evidences collected={items} />
          )
        }
      </QueryView>
    </div>
  );
}
