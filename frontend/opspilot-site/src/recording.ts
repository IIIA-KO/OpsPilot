import { readFileSync } from "node:fs";
import { z } from "astro/zod";

const recording = z.object({
  tables: z.object({ evidence: z.array(z.unknown()).min(1) }),
});

export const evidenceCount = recording.parse(
  JSON.parse(
    readFileSync(
      "../../src/OpsPilot.Infrastructure/Demo/Recordings/database-timeout.json",
      "utf8",
    ),
  ),
).tables.evidence.length;

const demoAnswers = z.object({
  "/workspaces/sample-shop/demo": z.object({
    incidents: z.array(
      z.object({ id: z.string(), name: z.string(), symptoms: z.string() }),
    ),
  }),
});

const { incidents } = demoAnswers.parse(
  JSON.parse(readFileSync("../opspilot-web/demo/answers/common.json", "utf8")),
)["/workspaces/sample-shop/demo"];

export const otherIncidents = incidents
  .filter(({ id }) => id !== "database-timeout")
  .map(({ id, name, symptoms }) => ({
    name,
    symptoms,
    href: `/demo/workspaces/sample-shop/investigations/${id}/`,
  }));
