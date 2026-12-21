# opspilot-web

OpsPilot frontend: React, TypeScript (strict), Vite, React Router.
Node 26 (`.nvmrc`) and pnpm (`packageManager` in `package.json`).

```sh
pnpm install --frozen-lockfile
pnpm dev            # http://localhost:5173, proxies /api and /health to http://localhost:8080
pnpm typecheck
pnpm lint
pnpm format:check   # pnpm format to fix
pnpm test
pnpm build
```

Configuration: copy `.env.example` to `.env` if you need to override it. Only public values may use the `VITE_` prefix.
