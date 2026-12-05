# Discipline

A workout planner and tracker in C# (ASP.NET Core + Blazor + SQLite), packaged as a **Home Assistant app** (formerly called an add-on). Use it from the HA sidebar on a laptop or from the HA Companion app on a phone.

![Overview](docs/screenshots/overview.png)

**Status:** v1.0.0. See the [URS](docs/URS.md) for what is verified.

- **[docs/URS.md](docs/URS.md)**: user requirements, the source of truth for scope
- **[docs/PROPOSAL.md](docs/PROPOSAL.md)**: design, HA packaging (checked against the official HA docs), data model
- **[discipline/DOCS.md](discipline/DOCS.md)**: user documentation, sensors and events

## Install in Home Assistant

1. In Home Assistant, go to **Settings → Apps**, open the app store, choose **⋮ → Repositories** and add `https://github.com/jtddigital/JTDDiscipline`.
2. Install **Discipline**, start it and turn on **Show in sidebar**.

Runs on `aarch64` (Raspberry Pi 4/5, HA Green, HA Yellow) and `amd64`.

## Layout

```
repository.yaml               HA app repository
discipline/                   HA app: config.yaml, docs, icon, logo, translations
Dockerfile                    multi-arch image (built by .github/workflows/build.yaml)
src/Discipline.Core           progression engine, plate math, theme contrast (pure C#)
src/Discipline.Web            Blazor Interactive Server app, EF Core + SQLite, HA bridge
tests/                        xUnit: Core (engine) and Web (ingress, seeding, programs, exports)
docs/                         URS, proposal, mockups, screenshots
```

## Develop

Needs the .NET 10 SDK.

```bash
dotnet test Discipline.slnx
cd src/Discipline.Web
ASPNETCORE_ENVIRONMENT=Development dotnet run                # http://localhost:5xxx, data in ./App_Data
ASPNETCORE_ENVIRONMENT=Development dotnet run -- --demo      # empty database? fill it with 10 weeks of history
```

`Development` is needed for `dotnet run` to serve static assets from the project; published builds don't need it. Outside Home Assistant the app accepts connections from anywhere and the HA integration is off.

Image (for testing; CI builds the published one):

```bash
docker buildx build --platform linux/arm64 -t discipline:dev .
```

## Release

1. Bump `version` in `discipline/config.yaml` and add a `discipline/CHANGELOG.md` entry.
2. Publish a GitHub release whose tag equals that version (e.g. `1.1.0`). The **Build app** workflow builds, signs and pushes both arches and the multi-arch manifest to GHCR.
   Alternatively, run **Build app** by hand (Actions → Build app → Run workflow) with **publish** ticked.
3. Home Assistant offers the update.

## Mockups and icons

Static HTML mockups live in `docs/mockups/` and render to `docs/screenshots/`. Add `?accent=ember` (or electric, violet, rose, mint, gold, ice) to any mockup URL to preview a theme.

```bash
node docs/mockups/render.js         # needs Playwright + Chromium; renders at 2x
node docs/mockups/render-icons.js   # discipline/icon.png, discipline/logo.png, wwwroot/favicon.png
```
