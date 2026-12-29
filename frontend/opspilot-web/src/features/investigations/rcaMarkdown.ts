import { clockOf } from "../../shared/components/Time";
import {
  sectionNames,
  sectionOrder,
  type Evidence,
  type Investigation,
  type RcaDocument,
} from "./api";
import { lineOf, momentOf, titleOf } from "./format";
import { blocksOf, evidenceOf, splitQuotes, titleNames, type Block } from "./rcaText";

type Names = Partial<Record<string, string>>;

const time = (value: string) => `${value.slice(0, 10)} ${clockOf(value)} UTC`;
const quoteLength = 200;
const shownSources = 3;

// Log text can contain Markdown or HTML, which must stay text wherever the file is opened.
export const escapeMarkdown = (text: string) =>
  text
    .replace(/[\\`*_[\]<>|~&!]/g, "\\$&")
    .replace(/^(\s*)(#|\d+(?=[.)]))/gm, (_, space: string, mark: string) =>
      mark === "#" ? `${space}\\#` : `${space}${mark}\u200B`,
    )
    .replace(/^(\s*)([+=]|-(?! ))/gm, "$1\\$2")
    .replace(/:\/\//g, ":\u200B//")
    .replace(/www\./gi, (start) => `${start.slice(0, 3)}\u200B.`)
    .replace(/@/g, "@\u200B");

const nameList = "E\\d{1,4}(?:(?:, | and |, and )E\\d{1,4})*";
const linkNames = new RegExp(
  `(?<= UTC) \\[(${nameList})(?: and \\d+ more)?\\]| \\[(${nameList})(?: and \\d+ more)?\\](?=\\))`,
  "g",
);
const bareNames = new RegExp(`\\((${nameList})\\)|\\b(E\\d{1,4})\\b`, "g");

const idsIn = (names: Names, text: string) =>
  (text.match(/E\d{1,4}/g) ?? []).flatMap((name) => names[name] ?? []);

// Names such as E5 mean nothing outside of OpsPilot. Text that people or older versions wrote can still contain them.
function withoutNames(names: Names, evidence: Evidence[]) {
  const items = new Map(evidence.map((item) => [item.id, item]));
  const quoted = new Set<string>();
  const mention = (item: Evidence) => `${titleOf(item)}, ${time(momentOf(item))}`;
  const quote = (item: Evidence) => {
    // An escaped character can hide a secret from the server, and reading the line would uncover it.
    if (quoted.has(item.id) || (item.summary ?? "").includes("\\")) {
      return mention(item);
    }

    quoted.add(item.id);
    const line = lineOf(item).replace(/\s+/g, " ").replace(/"/g, "'").trim();
    const short =
      line.length > quoteLength ? `${line.slice(0, quoteLength).trimEnd()}…` : line;

    return `${mention(item)}: "${short}"`;
  };
  const expand = (text: string) =>
    text.replace(bareNames, (match, aside: string | undefined) => {
      const ids = idsIn(names, match);
      if (ids.length === 0) {
        return match;
      }

      const found = ids.flatMap((id) => items.get(id) ?? []);
      if (found.length === 0) {
        return aside === undefined
          ? "evidence no longer stored"
          : "(evidence no longer stored)";
      }

      if (aside === undefined) {
        return found.map(mention).join("");
      }

      const hidden = found.length - shownSources;

      return `(${found.slice(0, shownSources).map(quote).join("; ")}${hidden > 0 ? `; ${String(hidden)} more sources` : ""})`;
    });

  return (text: string) =>
    splitQuotes(text)
      .map((part, index) =>
        index % 2 === 1
          ? part
          : expand(
              part.replace(linkNames, (match) =>
                idsIn(names, match).length > 0 ? "" : match,
              ),
            ),
      )
      .join("");
}

// Nothing is read as Markdown or HTML between the marks, if the text holds no longer run of them.
function code(text: string): string {
  const longest = Math.max(0, ...(text.match(/`+/g) ?? []).map((run) => run.length));
  const fence = "`".repeat(longest + 1);
  const space = text.startsWith("`") || text.endsWith("`") ? " " : "";

  return `${fence}${space}${text}${space}${fence}`;
}

function writeEvidence(lines: string[], write: (text: string) => string): string {
  const { title, facts } = evidenceOf(lines);

  return [
    `**${escapeMarkdown(title.replace(titleNames, ""))}**`,
    ...facts.map(({ label, value, quote }) => {
      const text = quote === undefined || quote === "" ? write(value) : code(quote);

      return label === "" ? text : `${label}: ${text}`;
    }),
  ]
    .map((line) => `> ${line}`)
    .join("\\\n");
}

function writeBlock({ kind, lines }: Block, write: (text: string) => string): string {
  if (kind === "evidence") {
    return writeEvidence(lines, write);
  }

  const texts = lines.map(write);
  switch (kind) {
    case "label":
      return `**${texts.join(" ")}**`;
    case "date":
      return `### ${texts.join(" ")}`;
    case "bullets":
      return texts.map((text) => `- ${text}`).join("\n");
    case "numbers":
      return texts.map((text, index) => `${String(index + 1)}. ${text}`).join("\n");
    case "text":
      return texts.join("\\\n");
  }
}

export function toMarkdown(
  investigation: Investigation,
  document: RcaDocument,
  names: Names,
  evidence: Evidence[],
): string {
  const readable = withoutNames(names, evidence);
  const write = (text: string) => escapeMarkdown(readable(text));
  const status =
    document.status === "approved" && document.approvedAt !== null
      ? `Approved by ${escapeMarkdown(document.approvedBy ?? "a former member")} on ${time(document.approvedAt)}`
      : "Draft, not approved";
  const { from, to } = investigation.timeRange;

  return [
    `# RCA ${from.slice(0, 10)}: ${escapeMarkdown(investigation.title)}`,
    `**Status:** ${status}\\\n**Examined period:** ${time(from)} to ${time(to)}`,
    ...sectionOrder.flatMap((name) => {
      const blocks = blocksOf(document.sections[name]);

      return blocks.length === 0
        ? []
        : [
            `## ${sectionNames[name]}`,
            ...blocks.map((block) => writeBlock(block, write)),
          ];
    }),
  ]
    .join("\n\n")
    .concat("\n");
}

export function fileName(title: string): string {
  const slug = title
    .toLowerCase()
    .replace(/[^\p{L}\p{N}]+/gu, "-")
    .replace(/^-|-$/g, "")
    .slice(0, 60);

  return `rca-${slug === "" ? "investigation" : slug}.md`;
}
