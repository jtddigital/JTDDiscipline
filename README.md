# Discipline

A workout planner and tracker in C# (ASP.NET Core + Blazor + SQLite), packaged as a **Home Assistant app** (formerly called an add-on). Use it from the HA sidebar on a laptop or from the HA Companion app on a phone.

![Overview](docs/screenshots/overview.png)

**Status:** proposal stage (rev 2). See **[docs/PROPOSAL.md](docs/PROPOSAL.md)** for the plan, HA packaging, data model, milestones and the open questions.

## Mockups

Static HTML mockups live in `docs/mockups/` and render to `docs/screenshots/`. Add `?accent=ember` (or electric, violet, rose, mint, gold, ice) to any mockup URL to preview a theme.

```bash
node docs/mockups/render.js      # needs Playwright + Chromium; renders at 2x
```
