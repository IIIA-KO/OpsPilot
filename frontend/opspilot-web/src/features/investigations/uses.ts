import type { Report, SectionName, Sections } from "./api";
import { sectionNames, sectionOrder } from "./api";
import { blocksOf, evidenceOf, splitQuotes, titleNames } from "./rcaText";

export interface Use {
  section: string;
  name: string;
}

export const sectionId = (name: SectionName) => `rca-${name}`;

export const othersTitle = (hasCause: boolean) =>
  hasCause ? "Other possible causes" : "Possible causes";

export function usesInAnalysis(
  report: Report,
  causeTitle: string | undefined,
  id: string,
): Use[] {
  const cites = (entries: { evidenceIds: string[] }[]) =>
    entries.some((entry) => entry.evidenceIds.includes(id));
  const cause = report.hypotheses.find((item) => item.title === causeTitle);
  const others = report.hypotheses.filter((item) => item !== cause);
  const uses: [boolean, Use][] = [
    [
      cites(report.causeChain) ||
        cites(report.timeline) ||
        cause?.supportingEvidenceIds.includes(id) === true,
      { section: "cause", name: "Cause chain" },
    ],
    [
      cause?.contradictingEvidenceIds.includes(id) === true,
      { section: "cause", name: "Against the likely cause" },
    ],
    [cites(report.impact), { section: "impact", name: "Impact" }],
    [cites(report.recommendedActions), { section: "fixes", name: "Fixes" }],
    [
      others.some((item) =>
        [...item.supportingEvidenceIds, ...item.contradictingEvidenceIds].includes(id),
      ),
      { section: "other-causes", name: othersTitle(cause !== undefined) },
    ],
    [
      cites(report.findings) || cites(report.correlations),
      { section: "findings", name: "What the evidence shows" },
    ],
  ];

  return uses.flatMap(([used, use]) => (used ? [use] : []));
}

const outsideQuotes = (text: string) =>
  splitQuotes(text)
    .filter((_, position) => position % 2 === 0)
    .join(" ");

// The document names evidence as "E1", or as "Evidence 1" when a box in the investigation shows it.
export function usesInDocument(
  sections: Sections,
  names: Report["evidenceNames"],
  id: string,
): Use[] {
  const wanted = new Set(
    Object.entries(names).flatMap(([name, item]) => (item === id ? [name] : [])),
  );
  for (const { kind, lines } of blocksOf(sections.investigation)) {
    const { title } = evidenceOf(lines);
    const box = /^(Evidence \d{1,3}): /.exec(title)?.[1];
    const links = titleNames.exec(title)?.[0].match(/E\d+/g) ?? [];
    if (kind === "evidence" && box !== undefined && links.some((x) => wanted.has(x))) {
      wanted.add(box);
    }
  }

  return sectionOrder.flatMap((name) =>
    (
      outsideQuotes(sections[name]).match(/\b(?:Evidence \d{1,3}|E\d{1,4})\b/g) ?? []
    ).some((found) => wanted.has(found))
      ? [{ section: sectionId(name), name: sectionNames[name] }]
      : [],
  );
}
