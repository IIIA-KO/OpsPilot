# Contributing to OpsPilot

Bug reports, questions and pull requests are welcome. OpsPilot is a beta that one person maintains, so an answer can take some time.

## Report a bug or suggest something

Open an issue and use the form. Remove passwords, keys, internal addresses and customer data from logs and pictures first, because issues are public.

Do not open an issue for a security problem. [SECURITY.md](SECURITY.md) explains how to report it privately.

## Change the code

1. For anything larger than a small fix, open an issue first, so that we agree on the approach before you spend time on it. Some things are decided on purpose, for example that OpsPilot never changes the systems it observes. See [the decisions](docs/adr/) and [the open questions](docs/OPEN_DECISIONS.md).
2. Create a branch from `main` with a name such as `feature/...`, `fix/...` or `docs/...`.
3. Follow [Local development](docs/LOCAL_DEVELOPMENT.md) to build and run it, and the [development guide](docs/DEVELOPMENT_GUIDE.md) for the code style. Most code needs no comments.
4. Add or change tests for what you changed. The tests never call a paid AI.
5. Run the checks. For the frontend, only those of the folders that you changed:

   ```bash
   dotnet build OpsPilot.slnx && dotnet test OpsPilot.slnx     # needs Docker
   (cd frontend/opspilot-web && pnpm lint && pnpm typecheck && pnpm test && pnpm build)
   (cd frontend/opspilot-site && pnpm typecheck && pnpm format:check && pnpm build && pnpm e2e)
   ```

   If you change a command, a setting or a label, change the user guide in `frontend/opspilot-site` too.
6. Write commit messages such as `fix: handle expired worker leases`, and open a pull request.

Never commit a `.env` file, the `secrets` folder, or real logs and metrics. Tests and examples use made-up data only.

## License

OpsPilot is licensed under the [AGPL-3.0](LICENSE). By contributing, you agree that your contribution is under the same license.
