# 0045. A separate static website holds the landing page and the user documentation

- **Status:** Accepted, 2026-12-30. Built in Phase 7.2
- **Related:** IMPLEMENTATION_PLAN.md §10.2; TESTING.md §17; D-48; ADR 0041, 0044

## Context

People who have never seen OpsPilot need a page that explains it and a guide to install and use it. The documents in `docs/` are specifications for building it.

## Decision

- **A project of its own.** `frontend/opspilot-site` is built with Astro and Starlight into plain files. It is not part of the application image.
- **Real content only.** The pictures of the landing page show the recorded demo, and its numbers and the list of outages come from the recordings when it is built. The build fails if they no longer have the expected form.
- **One header.** The landing page, the documentation and the demo show the same header. Its styles are one file, `frontend/opspilot-web/demo/header.css`. Only the page of the demo contains it, so an installed OpsPilot never shows the website's navigation.
- **The demo runs in the browser of the visitor.** `/demo/` is the real application, built from the same source. Only its network calls are replaced: they are answered from files with what the API of the recorded demo (ADR 0044) really returned. It needs no server, account or AI, and it plays nothing back as if it ran now.
- **The demo cannot become outdated unnoticed.** The browser test of the recorded demo compares the files with the answers of the real API and fails when they differ.
- **Links appear when they work.** The addresses of the website and the source code are build settings. An empty one shows no link.
- **No contact with others.** The site has no tracking, and its fonts and search index are part of it.

## Alternatives considered

- **Pages inside the application.** Rejected: the guide has to be readable before OpsPilot is installed.
- **Only Markdown files in the repository.** Rejected: no search, and useless while the repository is private.

- **Link to a hosted recorded demo.** Rejected: it needs a database and an API on the internet to show content that never changes. `docker-compose.demo.yml` stays for local use, and the files are made from it.
- **Imitate the interface with a second set of pages.** Rejected: it would drift away from the application.

## Consequences

- The website build needs the packages of `frontend/opspilot-web` too, and it is larger by the size of the application.
- The files repeat what the recordings hold, about 750 KB. They have to be written again after a change of the API contract or of the recordings.
- The application moves between pages without a final slash in the address. The host of the website has to add it or serve the `index.html` of the folder, otherwise reloading a page of the demo fails.

- There is a second set of frontend packages to keep up to date.
- The guide repeats commands, settings and labels of the application. Nothing checks that automatically, so a change there needs a look at the guide.
- Where the site is hosted is decided with Phase 8. The recorded demo itself no longer needs a server there.
