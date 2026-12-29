// A quote is what a system wrote. Every second part is a quote.
export const splitQuotes = (text: string) => text.split(/("[^"\n]*")/);

export interface Block {
  kind: "label" | "date" | "evidence" | "bullets" | "numbers" | "text";
  lines: string[];
}

const mark = /^(?:- |> |\d+[.)] )/;

function kindOf(line: string, position: number, lines: string[]): Block["kind"] {
  if (line.startsWith("- ")) {
    return "bullets";
  }

  if (line.startsWith("> ")) {
    return "evidence";
  }

  if (mark.test(line)) {
    return "numbers";
  }

  const startsParagraph = position === 0 || lines[position - 1]?.trim() === "";
  if (startsParagraph && /^\d{4}-\d{2}-\d{2}(, .{1,80})?$/.test(line)) {
    return "date";
  }

  return startsParagraph && /^\p{Lu}.{0,100}:$/u.test(line) ? "label" : "text";
}

// The sections are plain text. The page and the export show the same structure in it.
export function blocksOf(text: string): Block[] {
  const blocks: Block[] = [];
  let open = false;
  text.split("\n").forEach((line, position, lines) => {
    if (line.trim() === "") {
      open = false;
      return;
    }

    const kind = kindOf(line, position, lines);
    const content = line.replace(mark, "");
    const last = blocks.at(-1);
    if (open && last?.kind === kind) {
      last.lines.push(content);
    } else {
      blocks.push({ kind, lines: [content] });
    }
    open = true;
  });

  return blocks;
}

export const titleNames = / \[E\d{1,4}(?:, E\d{1,4})*(?: and \d+ more)?\]$/;

export interface EvidenceBlock {
  title: string;
  facts: { label: string; value: string; quote: string | undefined }[];
}

// The server writes "Evidence 1: name [E1]" and then one fact in each line.
export const evidenceOf = ([title = "", ...lines]: string[]): EvidenceBlock => ({
  title,
  facts: lines.map((line) => {
    const [, label = "", value = line] = /^(\p{L}+): (.*)$/u.exec(line) ?? [];

    return { label, value, quote: /^"(.*)"$/.exec(value)?.[1] };
  }),
});
