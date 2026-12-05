# Discipline: working rules

- **Scope lives in `docs/URS.md`.** Read it before starting work. If a request changes scope, update the URS first (requirement row + change log), then the code.
- Reference URS IDs in commit messages and PRs, e.g. `feat(log): rest timer [LOG-03]`. When a requirement's acceptance criteria are met, move its Status forward (Implemented → Verified).
- Design and rationale: `docs/PROPOSAL.md`. Visual reference: `docs/screenshots/` (rendered from `docs/mockups/`).
- Platform: Home Assistant app (formerly "add-on"). Follow the official docs at developers.home-assistant.io `docs/apps/*`, the rules captured in URS §9 (HA-*) and PROPOSAL §4/§7. Never add `host_network`, `privileged`, `full_access` or `docker_api`.
- Fixed product decisions: C#/.NET 10, Blazor Interactive Server, SQLite in `/data`, lb only, single user, dark only with a user-selectable accent color.
