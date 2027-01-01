import {
  cpSync,
  existsSync,
  readdirSync,
  readFileSync,
  statSync,
  writeFileSync,
} from "node:fs";
import { extname, join, sep } from "node:path";
import { fileURLToPath } from "node:url";
import type { IncomingMessage, ServerResponse } from "node:http";
import type { AstroIntegration } from "astro";
import { base } from "./settings";

const built = fileURLToPath(new URL("../../opspilot-web/demo/dist", import.meta.url));
const types: Record<string, string> = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript",
  ".css": "text/css",
  ".svg": "image/svg+xml",
  ".woff2": "font/woff2",
};

function fileFor(address: string): string | undefined {
  const path = join(built, address);
  if (path !== built && !path.startsWith(built + sep)) {
    return undefined;
  }

  return [path, join(path, "index.html")].find(
    (file) => existsSync(file) && statSync(file).isFile(),
  );
}

function requireDemo(): void {
  if (!existsSync(built)) {
    throw new Error("The demo is not built. Run: pnpm demo");
  }
}

function answer(
  request: IncomingMessage,
  response: ServerResponse,
  next: () => void,
): void {
  const { pathname } = new URL(request.url ?? "/", "http://localhost");
  const file = fileFor(pathname);
  if (file === undefined) {
    next();
    return;
  }

  response.setHeader("Content-Type", types[extname(file)] ?? "application/octet-stream");
  response.end(readFileSync(file));
}

// Pages link to "/docs/" and the like. This puts the folder of the site in front.
function addFolder(dir: string): void {
  for (const file of readdirSync(dir, { recursive: true, encoding: "utf8" })) {
    if (file.endsWith(".html")) {
      const path = join(dir, file);
      const page = readFileSync(path, "utf8");
      writeFileSync(
        path,
        page.replace(
          /(<[a-z][^<>]*?\s(?:href|src)=")(\/[^"]*)/g,
          (whole, start: string, link: string) =>
            link.startsWith("//") || link.startsWith(base)
              ? whole
              : `${start}${base.slice(0, -1)}${link}`,
        ),
      );
    }
  }
}

type DevServer = Parameters<
  NonNullable<AstroIntegration["hooks"]["astro:server:setup"]>
>[0]["server"];

// Astro refuses an address without a final slash, and the demo uses such addresses, so this comes before Astro.
const configureServer = (server: DevServer) => () => {
  server.middlewares.stack.unshift({ route: "/demo", handle: answer });
};

// The demo is the application itself, built to answer from recordings.
export const demo: AstroIntegration = {
  name: "demo",
  hooks: {
    "astro:config:setup": ({ command, updateConfig }) => {
      if (command === "dev") {
        requireDemo();
        updateConfig({ vite: { plugins: [{ name: "demo", configureServer }] } });
      }
    },
    "astro:build:start": requireDemo,
    "astro:build:done": ({ dir }) => {
      cpSync(built, new URL("demo/", dir), { recursive: true });
      if (base !== "/") {
        addFolder(fileURLToPath(dir));
      }
    },
  },
};
