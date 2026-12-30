import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, Pencil, RefreshCw } from "lucide-react";
import { useEffect, useState, type ReactNode } from "react";
import { useForm } from "react-hook-form";
import { useBlocker } from "react-router";
import { ApiError, messageOf } from "../../shared/api/errors";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { ConfirmDialog } from "../../shared/components/ConfirmDialog";
import { SelectField, TextAreaField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { WithOutline } from "../../shared/components/WithOutline";
import { Status } from "../../shared/components/Status";
import { Time } from "../../shared/components/Time";
import { useWorkspace } from "../workspaces/workspace";
import {
  investigationsApi,
  rcaQuery,
  resultQuery,
  sectionNames,
  sectionOrder,
  type RcaDocument,
  type Report,
  type SectionName,
  type Sections,
} from "./api";
import { ChainStep, ChainSteps } from "./ChainSteps";
import { LinkedText } from "./EvidenceLinks";
import { fileName, toMarkdown } from "./rcaMarkdown";
import { blocksOf, evidenceOf, splitQuotes, titleNames } from "./rcaText";
import { sectionId } from "./uses";
import { useInvestigationPage, type InvestigationData } from "./useInvestigationData";

const maximumLength = 10_000;

const hints: Record<SectionName, string> = {
  problem: "Who is affected, what fails and what people see. No cause here.",
  resources: "Links to tickets, dashboards and documents, one per line.",
  causeChain:
    'The problem first, then what caused it, one step per line. Each line ends with "because", and the last one is the root cause.',
  impact: "How far it reaches: affected services, since when, and whether it repeats.",
  actions: "What was already done to limit the damage, with dates. These are temporary.",
  remediations: "The permanent fixes, in the order in which they should go live.",
  investigation:
    "What was found, newest entry first. Describe each piece of evidence in a few sentences that lead to the next one.",
  openQuestions: "What is still unknown, and where the answer could be found.",
};

function WithSections({
  sections,
  children,
}: {
  sections: Sections;
  children: ReactNode;
}) {
  return (
    <WithOutline
      label="Sections of the document"
      items={sectionOrder.map((name) => ({
        id: sectionId(name),
        name: sectionNames[name],
        note: sections[name] === "" ? "(empty)" : undefined,
      }))}
    >
      {children}
    </WithOutline>
  );
}

// Only the look changes. The page shows the same words as the text and the exported file.
const isChain = (lines: string[]) =>
  lines.length > 1 && lines.slice(0, -1).every((line) => line.endsWith(" because"));

const evidenceId = (name: string) => `rca-${name.toLowerCase().replace(" ", "-")}`;

// "Evidence 2" leads to the place where the document shows it.
function Text({ children, shown }: { children: string; shown: ReadonlySet<string> }) {
  return splitQuotes(children).map((quoteOrText, position) =>
    position % 2 === 1
      ? quoteOrText
      : quoteOrText.split(/\b(Evidence \d{1,3})\b/).map((part, index) =>
          index % 2 === 1 && shown.has(part) ? (
            <a
              key={`${String(position)}-${String(index)}`}
              href={`#${evidenceId(part)}`}
              onClick={(event) => {
                const target = window.document.getElementById(evidenceId(part));
                if (target !== null && !event.metaKey && !event.ctrlKey) {
                  event.preventDefault();
                  target.scrollIntoView();
                  target.focus({ preventScroll: true });
                }
              }}
            >
              {part}
            </a>
          ) : (
            <LinkedText key={`${String(position)}-${String(index)}`}>{part}</LinkedText>
          ),
        ),
  );
}

function EvidenceBox({ lines, isSource }: { lines: string[]; isSource: boolean }) {
  const { title, facts } = evidenceOf(lines);
  const name = isSource ? /^Evidence \d{1,3}(?=: )/.exec(title)?.[0] : undefined;
  // A service can have a name that looks like a link, so only the last brackets are links.
  const links = titleNames.exec(title)?.[0] ?? "";

  return (
    <figure
      id={name && evidenceId(name)}
      tabIndex={-1}
      className="grid scroll-mt-28 gap-2 rounded-ui border border-line bg-panel p-3.5"
    >
      <figcaption className="font-semibold">
        {title.slice(0, title.length - links.length)}
        <LinkedText>{links}</LinkedText>
      </figcaption>
      <dl className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-4 gap-y-1 text-[14px]">
        {facts.map(({ label, value, quote }, index) => (
          <div key={index} className="col-span-2 grid grid-cols-subgrid">
            <dt className="text-mute">{label}</dt>
            <dd
              className={
                quote === undefined
                  ? ""
                  : "rounded-ui bg-canvas px-2.5 py-1.5 font-mono text-[13px] break-words"
              }
            >
              {quote ?? value}
            </dd>
          </div>
        ))}
      </dl>
    </figure>
  );
}

function PlainText({
  text,
  shown,
  isSource,
}: {
  text: string;
  shown: ReadonlySet<string>;
  isSource: boolean;
}) {
  return blocksOf(text).map(({ kind, lines }, index) => {
    if (kind === "evidence") {
      return <EvidenceBox key={index} lines={lines} isSource={isSource} />;
    }

    if (kind === "bullets" && isChain(lines)) {
      return (
        <ChainSteps key={index}>
          {lines.map((line, position) => (
            <ChainStep key={position}>
              <p className={position === lines.length - 1 ? "font-medium" : ""}>
                <Text shown={shown}>{line}</Text>
              </p>
            </ChainStep>
          ))}
        </ChainSteps>
      );
    }

    if (kind === "bullets" || kind === "numbers") {
      const List = kind === "bullets" ? "ul" : "ol";

      return (
        <List
          key={index}
          className={`ml-4.5 grid gap-1.5 ${kind === "bullets" ? "list-disc" : "list-decimal"}`}
        >
          {lines.map((line, position) => (
            <li key={position}>
              <Text shown={shown}>{line}</Text>
            </li>
          ))}
        </List>
      );
    }

    return kind === "text" ? (
      <p key={index} className="whitespace-pre-line">
        <Text shown={shown}>{lines.join("\n")}</Text>
      </p>
    ) : (
      <h4 key={index} className="mt-1 -mb-1.5 font-semibold">
        {lines.join(" ")}
      </h4>
    );
  });
}

// Without a likely cause an empty chain is a correct answer, so a new analysis would not help.
const lacksChain = ({ causeChain, hypotheses }: Report) =>
  causeChain.length === 0 && hypotheses.length > 0;

function VersionField({
  data,
  value,
  onChange,
}: {
  data: InvestigationData;
  value: number;
  onChange: (version: number) => void;
}) {
  const { id: workspaceId } = useWorkspace();
  const chosen = useQuery(resultQuery(workspaceId, data.investigation.id, value));
  const items = data.results.data?.items ?? [];
  const isOlder =
    chosen.isSuccess && !chosen.isPlaceholderData && lacksChain(chosen.data.analysis);

  return (
    <div className="grid gap-3">
      {items.length > 1 && (
        <SelectField
          label="Analysis to use"
          value={value}
          onChange={(event) => {
            onChange(Number(event.target.value));
          }}
        >
          {items.toReversed().map((item) => (
            <option key={item.version} value={item.version}>
              {`Version ${String(item.version)}, ${item.model.providerName ?? item.model.name}${item.version === data.results.data?.mainVersion ? " (main result)" : ""}`}
            </option>
          ))}
        </SelectField>
      )}
      {isOlder && (
        <Notice tone="warn">
          This analysis has no chain of causes, so the document will be less complete. For
          the full document, run Analyze again first.
        </Notice>
      )}
    </div>
  );
}

interface EditorProps {
  document: RcaDocument;
  onSaved: (document: RcaDocument) => void;
  onClose: () => void;
}

function Editor({ document, onSaved, onClose }: EditorProps) {
  const { id: workspaceId } = useWorkspace();
  const client = useQueryClient();
  const [revision, setRevision] = useState(document.revision);
  const [discarding, setDiscarding] = useState(false);
  const form = useForm<Sections>({ defaultValues: document.sections });
  const { errors, isDirty } = form.formState;
  const save = useMutation({
    mutationFn: (sections: Sections) =>
      investigationsApi.saveRca(
        workspaceId,
        document.investigationId,
        revision,
        sections,
      ),
    onSuccess: (saved) => {
      form.reset(saved.sections);
      onSaved(saved);
    },
    onError: async (error) => {
      if (error instanceof ApiError && error.has("RcaDocuments.Changed")) {
        await client.invalidateQueries({
          queryKey: rcaQuery(workspaceId, document.investigationId).queryKey,
        });
      } else {
        showServerErrors(error, form.setError, {});
      }
    },
  });
  const conflict =
    save.error instanceof ApiError && save.error.has("RcaDocuments.Changed");
  const unsaved = isDirty && !save.isSuccess;
  const blocker = useBlocker(
    ({ currentLocation, nextLocation }) =>
      unsaved && currentLocation.pathname !== nextLocation.pathname,
  );
  useEffect(() => {
    if (!unsaved) {
      return;
    }

    const warn = (event: BeforeUnloadEvent) => {
      event.preventDefault();
    };
    addEventListener("beforeunload", warn);

    return () => {
      removeEventListener("beforeunload", warn);
    };
  }, [unsaved]);

  return (
    <form
      noValidate
      onSubmit={(event) => {
        void form.handleSubmit((sections) => {
          save.mutate(sections);
        })(event);
      }}
    >
      <WithSections sections={document.sections}>
        <div className="grid gap-5">
          {document.status === "approved" && (
            <Notice tone="warn">Saving a change removes the approval.</Notice>
          )}
          {sectionOrder.map((name) => (
            <div key={name} id={sectionId(name)} className="max-w-3xl scroll-mt-28">
              <TextAreaField
                label={sectionNames[name]}
                hint={hints[name]}
                error={errors[name]?.message}
                {...form.register(name, {
                  maxLength: {
                    value: maximumLength,
                    message: "Use at most 10,000 characters.",
                  },
                })}
              />
            </div>
          ))}
          <div className="sticky bottom-0 -mx-5 grid gap-3 border-t border-line bg-canvas px-5 py-3">
            {errors.root?.server?.message !== undefined && (
              <Notice tone="bad">{errors.root.server.message}</Notice>
            )}
            {conflict && (
              <Notice tone="bad">
                <p className="mb-2">
                  Someone else saved this document while you were writing. Your text is
                  still here.
                </p>
                <div className="flex flex-wrap gap-2">
                  <Button
                    disabled={document.revision === revision}
                    onClick={() => {
                      form.reset(document.sections);
                      setRevision(document.revision);
                      save.reset();
                    }}
                  >
                    Load their version
                  </Button>
                  <Button
                    look="danger"
                    disabled={document.revision === revision}
                    onClick={() => {
                      setRevision(document.revision);
                      save.reset();
                    }}
                  >
                    Keep mine and replace theirs
                  </Button>
                </div>
              </Notice>
            )}
            <div className="flex flex-wrap gap-2">
              <Button
                type="submit"
                look="primary"
                busy={save.isPending}
                disabled={conflict}
              >
                Save
              </Button>
              <Button
                disabled={save.isPending}
                onClick={() => {
                  if (isDirty) {
                    setDiscarding(true);
                  } else {
                    onClose();
                  }
                }}
              >
                {isDirty ? "Discard changes" : "Close"}
              </Button>
            </div>
          </div>
        </div>
      </WithSections>
      <ConfirmDialog
        open={blocker.state === "blocked"}
        title="Leave without saving?"
        confirmLabel="Leave"
        danger
        busy={false}
        onConfirm={() => {
          blocker.proceed?.();
        }}
        onClose={() => {
          blocker.reset?.();
        }}
      >
        <p>Your changes to the RCA document are not saved yet.</p>
      </ConfirmDialog>
      <ConfirmDialog
        open={discarding}
        title="Discard your changes?"
        confirmLabel="Discard"
        danger
        busy={false}
        onConfirm={onClose}
        onClose={() => {
          setDiscarding(false);
        }}
      >
        <p>The document goes back to the last saved version.</p>
      </ConfirmDialog>
    </form>
  );
}

function Reader({
  document,
  data,
  onEdit,
}: {
  document: RcaDocument;
  data: InvestigationData;
  onEdit: () => void;
}) {
  const { id: workspaceId, canManage } = useWorkspace();
  const client = useQueryClient();
  const source = useQuery(
    resultQuery(workspaceId, document.investigationId, document.resultVersion),
  );
  const { investigation } = data;
  const query = rcaQuery(workspaceId, investigation.id);
  const approve = useMutation({
    mutationFn: () =>
      investigationsApi.approveRca(workspaceId, investigation.id, document.revision),
    onSuccess: (approved) => {
      client.setQueryData(query.queryKey, approved);
    },
    onError: () => client.invalidateQueries({ queryKey: query.queryKey }),
  });
  const [replacing, setReplacing] = useState<number | null>(null);
  const newest = data.results.data?.items.at(-1)?.version ?? document.resultVersion;
  const [chosen, setChosen] = useState<number>();
  const version = chosen ?? newest;
  const replacement = useQuery(resultQuery(workspaceId, investigation.id, version));
  const cannotReplace =
    replacement.isSuccess &&
    !replacement.isPlaceholderData &&
    lacksChain(replacement.data.analysis);
  const startAgain = useMutation({
    mutationFn: (revision: number) =>
      investigationsApi.createRca(workspaceId, investigation.id, version, revision),
    onSuccess: (replaced) => {
      client.setQueryData(query.queryKey, replaced);
    },
    onError: () => client.invalidateQueries({ queryKey: query.queryKey }),
    onSettled: () => {
      setReplacing(null);
    },
  });
  const failed = [source, data.collections, data.requests, data.evidence].filter(
    (item) => item.isError,
  );
  const shown = new Set(
    Array.from(
      document.sections.investigation.matchAll(/^> (Evidence \d{1,3}): /gm),
      ([, name = ""]) => name,
    ),
  );
  const download = () => {
    const names = source.data?.analysis.evidenceNames ?? {};
    const url = URL.createObjectURL(
      new Blob([toMarkdown(investigation, document, names, data.evidence.data ?? [])], {
        type: "text/markdown",
      }),
    );
    const link = window.document.createElement("a");
    link.href = url;
    link.download = fileName(investigation.title);
    link.click();
    URL.revokeObjectURL(url);
  };

  return (
    <article>
      <WithSections sections={document.sections}>
        <div className="grid gap-6">
          <div className="grid gap-1.5 border-b border-line pb-4">
            <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
              <div className="flex flex-wrap items-center gap-x-2.5 text-[14px] text-mute">
                <Status shape={document.status === "approved" ? "done" : "waiting"}>
                  {document.status === "approved" ? "Approved" : "Draft"}
                </Status>
                <p>
                  {document.status === "approved" && document.approvedAt !== null ? (
                    <>
                      By {document.approvedBy ?? "a former member"},{" "}
                      <Time value={document.approvedAt} />
                    </>
                  ) : (
                    <>
                      Last changed by {document.updatedBy ?? "a former member"},{" "}
                      <Time value={document.updatedAt} />
                    </>
                  )}
                </p>
              </div>
              <div className="-ml-3.5 flex flex-wrap items-center">
                {data.mayEdit && (
                  <Button look="quiet" onClick={onEdit}>
                    <Pencil aria-hidden="true" size={16} />
                    Edit
                  </Button>
                )}
                {data.mayEdit && (
                  <Button
                    look="quiet"
                    onClick={() => {
                      setReplacing(document.revision);
                    }}
                  >
                    <RefreshCw aria-hidden="true" size={16} />
                    Write again
                  </Button>
                )}
                <Button
                  look="quiet"
                  aria-label="Download Markdown"
                  onClick={download}
                  disabled={
                    !source.isSuccess ||
                    source.isPlaceholderData ||
                    !data.evidence.isSuccess
                  }
                >
                  <Download aria-hidden="true" size={16} />
                  Download
                </Button>
                {canManage && document.status === "draft" && (
                  <Button
                    look="primary"
                    busy={approve.isPending}
                    onClick={() => {
                      approve.mutate();
                    }}
                  >
                    Approve
                  </Button>
                )}
              </div>
            </div>
            <p className="text-[13px] text-mute">
              The document quotes logs and metrics. Read it before you share it outside
              your team.
            </p>
          </div>
          <div className="grid min-w-0 content-start gap-6">
            {failed.length > 0 && (
              <Notice tone="warn">
                <p>
                  The analysis or the evidence behind this document did not load, so the
                  download is off and evidence names may not be links.
                </p>
                <Button
                  busy={failed.some((item) => item.isFetching)}
                  onClick={() => {
                    failed.forEach((item) => void item.refetch());
                  }}
                >
                  Try again
                </Button>
              </Notice>
            )}
            {data.mayEdit &&
              document.status === "draft" &&
              source.isSuccess &&
              !source.isPlaceholderData &&
              lacksChain(source.data.analysis) && (
                <Notice tone="warn">
                  This draft comes from an older analysis that has no chain of causes.{" "}
                  {newest === document.resultVersion
                    ? "Choose Analyze again. When it is finished, choose Write again."
                    : "Choose Write again to use the newest analysis."}
                </Notice>
              )}
            {approve.isError && <Notice tone="bad">{messageOf(approve.error)}</Notice>}
            {startAgain.isError && (
              <Notice tone="bad">{messageOf(startAgain.error)}</Notice>
            )}
            {sectionOrder.map((name) => (
              <section
                key={name}
                id={sectionId(name)}
                tabIndex={-1}
                className="grid scroll-mt-28 gap-2 outline-none"
              >
                <h3 className="text-lg font-semibold">{sectionNames[name]}</h3>
                <div className="grid max-w-[72ch] gap-3">
                  {document.sections[name] === "" ? (
                    <p className="text-mute">Nothing written yet. {hints[name]}</p>
                  ) : (
                    <PlainText
                      text={document.sections[name]}
                      shown={shown}
                      isSource={name === "investigation"}
                    />
                  )}
                </div>
              </section>
            ))}
          </div>
        </div>
      </WithSections>
      <ConfirmDialog
        open={replacing !== null}
        title="Write the document again?"
        confirmLabel="Write again"
        danger
        disabled={cannotReplace}
        busy={startAgain.isPending}
        onConfirm={() => {
          if (replacing !== null) {
            startAgain.mutate(replacing);
          }
        }}
        onClose={() => {
          setReplacing(null);
        }}
      >
        <p>
          OpsPilot writes a new draft from the analysis. It replaces all eight sections,
          including everything your team wrote, and this cannot be undone.
          {document.status === "approved" && " The approval is removed."}
        </p>
        <VersionField data={data} value={version} onChange={setChosen} />
      </ConfirmDialog>
    </article>
  );
}

function Start({ data }: { data: InvestigationData }) {
  const { id: workspaceId, demo } = useWorkspace();
  const client = useQueryClient();
  const { investigation, mayEdit } = data;
  const query = rcaQuery(workspaceId, investigation.id);
  const newest = data.results.data?.items.at(-1)?.version;
  const [chosen, setChosen] = useState<number>();
  const version = chosen ?? newest;
  const create = useMutation({
    mutationFn: (from: number | undefined) =>
      investigationsApi.createRca(workspaceId, investigation.id, from),
    onSuccess: (created) => {
      client.setQueryData(query.queryKey, created);
    },
    onError: (error) =>
      error instanceof ApiError && error.has("RcaDocuments.AlreadyExists")
        ? client.invalidateQueries({ queryKey: query.queryKey })
        : undefined,
  });

  return (
    <div className="grid max-w-[65ch] justify-items-start gap-3">
      <h3 className="text-lg font-semibold">No RCA document yet</h3>
      <p>
        {version === undefined
          ? "The document starts from an analysis, and this investigation has none."
          : `OpsPilot turns the analysis into a first draft: problem, cause chain, impact, fixes, the investigation so far and what is missing. ${
              demo
                ? "In your own installation, your team then corrects it."
                : "Then your team corrects it, and an owner or admin approves it."
            }`}
      </p>
      {create.isError && <Notice tone="bad">{messageOf(create.error)}</Notice>}
      {version !== undefined &&
        // The demo takes no version: the server chooses, and only the first document.
        (mayEdit || demo ? (
          <>
            {!demo && <VersionField data={data} value={version} onChange={setChosen} />}
            <Button
              look="primary"
              busy={create.isPending}
              onClick={() => {
                create.mutate(demo ? undefined : version);
              }}
            >
              Create the draft
            </Button>
          </>
        ) : (
          <p className="text-mute">
            The person who started the investigation, an owner or an admin can create it.
          </p>
        ))}
    </div>
  );
}

function Document({
  document,
  data,
}: {
  document: RcaDocument;
  data: InvestigationData;
}) {
  const { id: workspaceId } = useWorkspace();
  const client = useQueryClient();
  const [editing, setEditing] = useState(false);
  return editing ? (
    <Editor
      document={document}
      onSaved={(saved) => {
        client.setQueryData(
          rcaQuery(workspaceId, document.investigationId).queryKey,
          saved,
        );
        setEditing(false);
      }}
      onClose={() => {
        setEditing(false);
      }}
    />
  ) : (
    <Reader
      document={document}
      data={data}
      onEdit={() => {
        setEditing(true);
      }}
    />
  );
}

export function RcaView() {
  const data = useInvestigationPage();
  const { id: workspaceId } = useWorkspace();
  const document = useQuery(rcaQuery(workspaceId, data.investigation.id));

  return (
    <QueryView query={document} loading="Loading the document…">
      {(loaded) =>
        loaded === null ? (
          <QueryView query={data.results} loading="Loading the analysis…">
            {() => <Start data={data} />}
          </QueryView>
        ) : (
          <Document document={loaded} data={data} />
        )
      }
    </QueryView>
  );
}
