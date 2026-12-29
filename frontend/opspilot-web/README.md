# opspilot-web

OpsPilot frontend: React, TypeScript (strict), Vite, React Router, TanStack Query, Tailwind CSS.
Node 26 (`.nvmrc`) and pnpm (`packageManager` in `package.json`).

```sh
pnpm install --frozen-lockfile
pnpm dev            # http://localhost:5173, proxies /api and /health to http://localhost:8080
pnpm typecheck
pnpm lint
pnpm format:check   # pnpm format to fix
pnpm test
pnpm build
./e2e/run.sh        # browser tests; needs Docker, Google Chrome and the free ports 18080 and 18099
```

`e2e/run.sh` starts its own copy of OpsPilot with sample data and a fake AI, and removes it at the end. It does not touch a normal installation or read `.env`.

Configuration: copy `.env.example` to `.env` if you need to override it. Only public values may use the `VITE_` prefix.
