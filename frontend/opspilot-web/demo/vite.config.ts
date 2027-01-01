import { readdirSync } from "node:fs";
import { fileURLToPath } from "node:url";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig, type Plugin } from "vite";
import { workspaceName } from "./names.ts";

// The folder of the website, for example /project/ on GitHub Pages.
const folder = new URL(process.env.SITE_URL ?? "https://localhost").pathname.replace(
  /\/$/,
  "",
);
const local = (path: string) => fileURLToPath(new URL(path, import.meta.url));

const incidents = readdirSync(local("answers"))
  .map((file) => file.replace(".json", ""))
  .filter((name) => name !== "common");
const workspace = `workspaces/${workspaceName}/`;
const pages = [
  "",
  "login/",
  "settings/",
  "workspaces/",
  workspace,
  ...["demo/", "investigations/", "investigations/new/", "integrations/"].map(
    (page) => workspace + page,
  ),
  ...["ai-settings/", "ai-settings/analysis/"].map((page) => workspace + page),
  ...incidents.flatMap((incident) =>
    ["", "evidence/", "rca/", "ai/"].map(
      (view) => `${workspace}investigations/${incident}/${view}`,
    ),
  ),
];

// A static host knows only files, so every address of the app gets its own copy of the page.
const pageForEveryAddress: Plugin = {
  name: "page-for-every-address",
  enforce: "post",
  generateBundle(_, bundle) {
    const page = bundle["demo/index.html"];
    if (page?.type !== "asset") {
      this.error("The page of the demo was not built.");
    }

    for (const address of pages) {
      this.emitFile({
        type: "asset",
        fileName: `${address}index.html`,
        source: page.source,
      });
    }

    delete bundle["demo/index.html"];
  },
};

export default defineConfig({
  root: local(".."),
  base: `${folder}/demo/`,
  appType: "mpa",
  plugins: [react(), tailwindcss(), pageForEveryAddress],
  build: {
    outDir: local("dist"),
    assetsInlineLimit: 0,
    chunkSizeWarningLimit: 700,
    rolldownOptions: { input: local("index.html") },
  },
});
