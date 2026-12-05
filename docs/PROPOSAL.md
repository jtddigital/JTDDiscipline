# Discipline: workout app proposal (rev 3)

A workout planner and tracker written in C# that runs as a **Home Assistant app**. Home Assistant renamed "add-ons" to "apps" in 2026.2; this doc uses both terms. Discipline appears as a **Discipline** entry in the HA sidebar on the laptop and in the HA Companion app on the phone. You plan on the big screen and log sets on the phone.

![Overview](screenshots/overview.png)

> **Rev 3: design checked against the official HA developer docs.** See §4.0 and §7. Requirements are now tracked in **[URS.md](URS.md)**, which is the source of truth for scope.
>
> **What changed from rev 1**
> - It is hosted as a Home Assistant app instead of a standalone program on the laptop. The QR code and firewall setup are gone, and login, remote access and backups now come from Home Assistant.
> - Units are **lb only**, there is **one user**, and the UI is **dark only**.
> - New: **accent color themes**, with 8 presets plus a custom color, in a new Settings screen.
> - New (optional): Home Assistant **sensors and events**, such as "workout started" or "rest over", that you can use in automations.

---

## 1. Goals

| Goal | What it means in practice |
|---|---|
| **Dead simple** | Open Discipline from the HA sidebar and one tap starts today's workout. One tap logs a set. The rest timer starts on its own. |
| **Automatic progression** | When you finish a session, each lift's next target is worked out from what you actually did. |
| **Pretty and modern** | Dark UI, big numbers, smooth charts, and an accent color you pick. |
| **Lives in Home Assistant** | It installs, updates, backs up and authenticates the same way as every other HA app. Nothing runs on the laptop. |
| **Fast to build** | One .NET solution and one container image. |

**Not in v1:** multiple users, light theme, kg, cloud sync, nutrition, wearables.

---

## 2. Screens (mockups)

Static HTML mockups live in [`docs/mockups/`](mockups/) and are rendered to [`docs/screenshots/`](screenshots/). They use the real proposed design tokens, and theming works in them: add `?accent=ember` to any mockup URL to see a different accent.

### Laptop (inside the HA sidebar panel)

| Today | Programs |
|---|---|
| ![Today](screenshots/desktop-today.png) | ![Programs](screenshots/desktop-programs.png) |
| The next workout with every target already calculated. Arrows mark what went up. One big **Start**. | Prebuilt programs as cards. The active program shows progress and a shortcut to the next day. |

| Workout builder | History |
|---|---|
| ![Builder](screenshots/desktop-builder.png) | ![History](screenshots/desktop-history.png) |
| Each exercise is a block: type, sets, reps or rep range, start weight, rest, and a progression rule in plain English. The library is searchable in a side panel. | Consistency heatmap, lift trends, a session log, and best sets with estimated 1RM. CSV export. |

| Settings › Appearance *(new)* |
|---|
| ![Settings](screenshots/desktop-settings.png) |
| Pick the accent color from 8 presets or enter any hex color. The live preview updates as you choose, and a contrast check keeps button text readable. Shown here in **Ember**. |

### Phone (HA Companion app or mobile browser)

| Today | Active workout | Session complete | Exercises |
|---|---|---|---|
| ![](screenshots/phone-today.png) | ![](screenshots/phone-workout.png) | ![](screenshots/phone-summary.png) | ![](screenshots/phone-library.png) |

### Accent themes

![Themes](screenshots/themes.png)

---

## 3. Features

### 3.1 Exercise database
- About 200 seeded exercises, shipped as JSON and loaded into the database on first start. Each has a name, muscles, equipment, a **tracking type**, a default increment and cues.
- **Tracking types:** `WeightReps`, `Reps` (bodyweight, with optional added weight), `Time` (plank), `WeightTime` (carries).
- You can add custom exercises. Seeded ones can be hidden.

### 3.2 Workout design
- A **program** has one or more **workout days**, and each day is an ordered list of exercises.
- For each exercise you set: sets, reps (fixed or a range) **or** seconds, start weight, rest time, and a **progression rule**.
- Tucked away for advanced use: per-set overrides (warm-ups, AMRAP, percentage sets) and automatic warm-up sets.
- **Quick workout:** a one-off session with no program.

### 3.3 Automatic progression
The engine runs when a session finishes. It decides each exercise's next target and shows it on the summary screen, where you can override it. It is pure C# and unit-tested.

| Rule | Behavior | Used by |
|---|---|---|
| **Linear** | All working sets hit target → `+increment` (5 lb upper / 10 lb lower). Miss → retry the same weight. 3 misses in a row → deload 10%. | 5×5, Upper/Lower, Full Body |
| **Double progression** | Work within a rep range. When every set hits the top of the range → `+increment` and reset to the bottom. | PPL, accessories, Dumbbell Only |
| **Time** | All holds completed → `+5 s` up to a cap. | Planks, Bodyweight Basics |
| **Percentage wave** | Sets come from % of a training max. The max goes up +5 / +10 lb at the end of each cycle. | 5·3·1 Wave |
| **Tiered** | Each tier (T1/T2/T3) changes its rep scheme before it deloads. | Tiered Linear |
| **None** | Manual. | Anything |

Weights round to what you can actually load, using your bar weight, plate pairs, dumbbell steps and machine steps (set in Settings › Units & plates). The plate breakdown for each set is shown during the workout. Estimated 1RM uses the Epley formula.

### 3.4 Logging
- **Start** pre-fills every target. Tap **Log set** to accept it, or adjust with the steppers first. The rest timer starts automatically, with haptics where the phone supports them.
- **Every tap is saved to the server immediately.** If the phone locks or the HA app reloads, the in-progress session resumes exactly where it was, on either device.
- You can swap or skip exercises, add a set, and add notes.

### 3.5 History
- Every session and set is kept. Views: heatmap, session list and detail, per-lift charts (weight, e1RM, volume), and PRs.
- CSV export. The database is also included in every Home Assistant backup (see §4.5).

### 3.6 Prebuilt programs
Beginner 5×5 · Upper / Lower · Push / Pull / Legs · 5·3·1 Wave · Tiered Linear · Full Body 3× · Bodyweight Basics · Dumbbell Only. They are seed data, read-only, and you copy one to edit it.

### 3.7 Accent color theming *(new)*
- **Dark only.** The only thing a theme changes is a single `--accent` color. The soft fills, borders, glows, focus rings and chart fills are all derived from it with CSS `color-mix()`, so any color you pick looks consistent everywhere.
- **8 presets:** Volt, Electric, Ember, Violet, Rose, Mint, Gold, Ice. You can also enter a custom hex color.
- **Auto contrast:** the text color on accent buttons switches between near-black and white automatically based on WCAG contrast. Settings shows the ratio so you can't pick a color that makes buttons unreadable.
- **Status colors stay fixed:** PR = violet, retry/miss = amber, failure = red. Their meaning doesn't change with the theme.
- The theme is saved in the database and rendered by the server on the root element, so the color is correct on the first frame with no flash. It applies to the laptop and phone alike.
- Toggles: glow effects, accent-colored charts, haptics, big workout numbers.

### 3.8 Home Assistant integration *(optional, M7)*
The app can talk to HA through the Supervisor API (`homeassistant_api: true`), so your workouts can drive automations.

**Entities**, republished on startup and whenever something changes:

| Entity | Value |
|---|---|
| `binary_sensor.discipline_workout_active` | on during a session |
| `sensor.discipline_next_workout` | `Lower A` |
| `sensor.discipline_last_workout` | timestamp, with duration and volume as attributes |
| `sensor.discipline_streak_weeks` | `9` |
| `sensor.discipline_rest_remaining` | seconds, updated only while a rest timer runs |

**Events:** `discipline_workout_started`, `discipline_set_logged`, `discipline_rest_finished`, `discipline_workout_finished` (with a summary payload) and `discipline_pr` (new PR).

Example automations:
- Workout started → turn on the garage gym lights and heater, and start a playlist.
- Rest finished → announce "Set 4, 235" on the gym speaker.
- PR → flash the lights.
- No workout for 3 days → send a phone notification.

*Note:* entities created through the REST states API are not registry entities, which is why they are republished. If you run an MQTT broker (Mosquitto), MQTT discovery would give proper devices and entities instead. Decide later.

---

## 4. Architecture

```
┌────────── Home Assistant host (HAOS) ───────────────────────────────┐
│                                                                     │
│  HA Core ──(ingress proxy, HA login)──┐                             │
│     ▲                                 ▼                             │
│     │                ┌──── Discipline app container ────────────┐   │
│     │                │  ASP.NET Core (.NET 10) on :8099         │   │
│     │  Supervisor    │   ├─ Blazor Web App (Interactive Server) │   │
│     └──── API ───────│   ├─ Discipline.Core (progression, etc.) │   │
│   (sensors/events)   │   ├─ HA bridge (Supervisor API client)   │   │
│                      │   └─ EF Core → SQLite /data/discipline.db│   │
│                      └──────────────────────────────────────────┘   │
└─────────────────────────────────────────────────────────────────────┘
        ▲ laptop browser (HA sidebar)        ▲ phone (Companion app)
        └────────── local network, or HA remote access ─────────┘
```

### 4.0 Can Home Assistant run Blazor?
**Yes.** Home Assistant itself is Python, but it doesn't run app code. The **Supervisor** runs each app as an ordinary Docker container and doesn't care what is inside: Node, Go, Java and .NET apps all exist. The real question is whether a **Blazor Server** UI survives the trip *browser → HA → app container*. I checked every link in that chain against the official docs and the source code:

| Blazor Server needs | What HA provides | Evidence |
|---|---|---|
| HTTP/1.1 for pages and static files | ✅ Supported | `docs/apps/presentation.md`: "Ingress API gateway supports HTTP/1.x, Streaming content, Websockets" |
| A long-lived **WebSocket** (SignalR circuit) | ✅ Proxied in both hops (HA Core → Supervisor → app), no total timeout, 16 MiB message cap (Blazor's default limit is 32 KB) | `core/…/hassio/ingress.py`, `supervisor/api/ingress.py` |
| Knowing its base path | ✅ HA Core sends `X-Ingress-Path` and `X-Forwarded-Prefix` = `/api/hassio_ingress/<token>`, and **strips** that prefix before forwarding | `core/…/hassio/ingress.py` `_init_header()` |
| Staying connected while the phone sleeps | ⚠️ The ingress session cookie is valid for **15 minutes, sliding**. HA's frontend renews it while the panel is open. A long sleep may need a reload. | `supervisor/ingress.py` `validate_session()` |
| Correct local time for "today" and streaks | ✅ The Supervisor sets `TZ` in every app container | `supervisor/docker/app.py` |

The ⚠️ is why requirement **LOG-05** exists: every tap is saved to the server at once, and the app recovers from a dropped connection by reconnecting or reloading back to the same set. The M0 spike tests this on a real phone.

### 4.1 Stack
| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10 (LTS)**, published **self-contained** for `linux-musl-x64` / `linux-musl-arm64`, on HA's official base image `ghcr.io/home-assistant/base` (Alpine, pinned version) | This is the base image the HA docs use everywhere. It is Cosign-signed, so CI can verify it, and it already has `tzdata`. Self-contained publishing means no .NET runtime package is needed in Alpine. HA supports exactly `aarch64` and `amd64`. |
| UI | **Blazor Web App, Interactive Server** | All C#, one process, and no API layer to keep in sync. Its SignalR websocket works through HA ingress, which supports websockets. |
| Styling | Hand-written CSS design tokens (from the mockups), scoped `.razor.css` | Gives the look in the mockups and makes theming a single CSS variable. |
| Charts | Small custom SVG components | Lightweight and use the theme colors. |
| Data | **EF Core + SQLite** at `/data/discipline.db` | `/data` is the app's persistent volume and is included in HA backups. |
| Tests | xUnit on `Discipline.Core` | Progression, plate rounding, e1RM, contrast math. |

### 4.2 Running behind HA ingress
These are the rules from `presentation.md`, plus what the source code shows:
1. **Listen on port 8099** (the ingress default) and set `ingress: true`.
2. **Accept only `172.30.32.2`**, the Supervisor's ingress proxy. The docs say to "deny access to all other IP addresses". Loopback is also allowed, only for the `backup_pre` maintenance hook.
3. **Dynamic base path.** A small middleware sets `Request.PathBase` from `X-Ingress-Path`, and `App.razor` renders `<base href="@PathBase/">`. Links, static assets and the Blazor websocket (`_blazor`) are all relative, so they resolve under `/api/hassio_ingress/<token>/`. With no header present (plain `dotnet watch` on the laptop) the base path is `/`, so **day-to-day development needs no HA at all**.
4. **No login code.** HA has already authenticated the user. The Supervisor also adds `X-Remote-User-Id` / `-Name` / `-Display-Name` headers. We don't need them with a single user, but they're there.
5. **Admin-only panel.** `panel_admin` defaults to `true`. That's fine because you're the HA admin.
6. **Reconnects.** See §4.0.

### 4.3 Packaging and distribution
This layout follows `repository.md`, `configuration.md` and the official example repo `home-assistant/apps-example`:
```
repository.yaml                 required at repo root (name, url, maintainer)
discipline/                     the HA app folder
  config.yaml                   ⚠ the only file named config.yaml in the repo (the Supervisor searches recursively)
  README.md                     store intro
  DOCS.md  CHANGELOG.md         docs tab and update notes
  icon.png (128×128)  logo.png (~250×100)
  translations/en.yaml
  apparmor.txt                  custom profile (best practice; later milestone)
Dockerfile                      multi-stage; the single source of truth for the build (no build.yaml)
src/  tests/                    .NET solution
.github/workflows/build.yaml    HA builder composite actions → GHCR
```

`discipline/config.yaml`:
```yaml
name: Discipline
version: "1.0.0"                 # must equal the published image tag
slug: discipline
description: Workout planner and tracker with automatic progression
url: https://github.com/jtddigital/JTDDiscipline
arch: [aarch64, amd64]           # the only two supported architectures
image: ghcr.io/jtddigital/discipline   # generic multi-arch name (preferred over {arch})
init: false                      # HA base image ships s6-overlay v3
ingress: true                    # default ingress_port 8099
panel_icon: mdi:dumbbell
panel_title: Discipline
watchdog: http://[HOST]:[PORT:8099]/healthz
backup: hot
backup_pre: wget -qO- http://127.0.0.1:8099/internal/backup-prepare   # SQLite WAL checkpoint
homeassistant_api: true          # only if §3.8 is in scope
options: {}
schema: {}
```

`Dockerfile` (sketch):
```dockerfile
# Compile on the runner's native arch and cross-publish for the target arch
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY . .
RUN case "$TARGETARCH" in amd64) rid=linux-musl-x64;; arm64) rid=linux-musl-arm64;; esac \
 && dotnet publish src/Discipline.Web -c Release -r "$rid" --self-contained \
      -p:InvariantGlobalization=true -o /out

FROM ghcr.io/home-assistant/base:3.23          # pinned, as the docs recommend
RUN apk add --no-cache libstdc++ libgcc
COPY --from=build /out /app
ARG BUILD_VERSION
ARG BUILD_ARCH
# The new builder actions no longer add io.hass.* labels automatically
LABEL io.hass.type="app" io.hass.name="Discipline" \
      io.hass.version="${BUILD_VERSION}" io.hass.arch="${BUILD_ARCH}" \
      org.opencontainers.image.source="https://github.com/jtddigital/JTDDiscipline"
CMD ["/app/Discipline.Web"]
```

**CI** (per `publishing.md` and the April 2026 builder migration post): the legacy `home-assistant/builder` action is retired. CI uses the composite actions instead:
- `prepare-multi-arch-matrix`
- `build-image`, which runs on native `ubuntu-24.04-arm` runners for aarch64 and signs with Cosign by default
- `publish-multi-arch-manifest`

These run on each GitHub release and push `ghcr.io/jtddigital/{amd64,aarch64}-discipline` plus the generic multi-arch `ghcr.io/jtddigital/discipline` that `config.yaml` points to.

**Testing on HA before release** (`testing.md`): the official VS Code devcontainer (`home-assistant/devcontainer`) runs a real Supervisor and HA at `localhost:7123` and picks up the app as a *local app*. That is where ingress, backups and the watchdog get exercised.

### 4.4 Data model (first cut)
```
Exercise      Id, Name, PrimaryMuscle, SecondaryMuscles, Equipment, TrackingType,
              DefaultIncrementLb, IsCustom, IsHidden, Notes
Program       Id, Name, Description, Goal, Level, DaysPerWeek, IsBuiltIn
WorkoutDay    Id, ProgramId, Name, Order
DayExercise   Id, WorkoutDayId, ExerciseId, Order, Sets, RepsMin, RepsMax, Seconds,
              RestSeconds, ProgressionRule (type + JSON params), AutoWarmup
SetTemplate   Id, DayExerciseId, Index, Kind (Warmup/Working/AMRAP), Reps, Seconds, PercentOfTM
ExerciseState Id, DayExerciseId, WeightLb, Reps, Seconds, TrainingMaxLb,
              ConsecutiveMisses, CycleWeek                        -- the "next target"
ActiveProgram ProgramId, StartedOn, NextWorkoutDayId
Session       Id, WorkoutDayId?, StartedAt, FinishedAt, Notes, BodyweightLb?
SessionSet    Id, SessionId, ExerciseId, Order, SetIndex, Kind,
              TargetWeightLb, TargetReps, TargetSeconds,
              ActualWeightLb, ActualReps, ActualSeconds, CompletedAt
Setting       Key, Value   (accent, glow, haptics, bar weight, plate inventory,
                            rest defaults, HA integration toggles)
```
There is one user and units are lb, so there is no profile table and no unit conversion. Weights are stored as `decimal` lb so 2.5 lb plates stay exact.

### 4.5 Security, access and backups
- **Login:** Home Assistant's own, through ingress. There is no separate password and the app port is not exposed. This is light to maintain and is stronger than rev 1.
- **Remote access** works with whatever HA remote access you already have (Nabu Casa or your own proxy), so you can log a workout at a commercial gym as well as at home.
- **Backups:** `/data` is always mapped and included in HA backups, so your full history is in every HA backup. With `backup: hot`, the `backup_pre` hook checkpoints SQLite first so the copy is consistent. (`cold` would stop the app during backups.)
- **Security rating:** HA scores every app from 1 to 6. Starting from the base of 5, ingress adds +2, which puts us at the **maximum of 6**. That holds as long as we never use `host_network`, `privileged`, `full_access` or `docker_api`, and leave protection mode on. Images are Cosign-signed by CI, and a custom `apparmor.txt` is planned per the best-practice list.
- **Screen wake lock:** browsers only allow it over HTTPS. If you reach HA over HTTPS (Nabu Casa or your own certificate), the app keeps the screen awake during workouts. Otherwise your phone's auto-lock applies, and nothing is lost because every tap is saved.

### 4.6 Resource use
About 100–150 MB RAM while idle and negligible CPU. Fine on HA Green / Yellow, Pi 4/5 (64-bit) or any x86 box.

---

## 5. Milestones

| # | Deliverable | Rough size |
|---|---|---|
| **M0** | **Packaging spike first:** a skeleton Blazor app in the HA devcontainer and then on your HA, behind ingress. Check the base path, websocket, phone Companion app, a phone sleeping past 15 minutes, a hot backup and the watchdog. Also: multi-arch Dockerfile, `config.yaml`, `repository.yaml`, builder actions → GHCR, design tokens and the app shell. | 1–2 days |
| M1 | Exercise library: seed data, browse/search/filter, custom exercises | 1 day |
| M2 | Programs + builder: days, blocks, set/rep/time, progression picker, 8 seeded programs, copy-to-edit | 2–3 days |
| M3 | Active workout: log sets, steppers, rest timer, plate math, resume after reconnect | 2 days |
| M4 | Progression engine + session summary (unit-tested), overrides | 1–2 days |
| M5 | History: list/detail, heatmap, charts, PRs, CSV export | 2 days |
| M6 | Settings + **accent theming** + polish (units & plates, rest defaults, empty states, motion) | 1–2 days |
| M7 | *(optional)* HA bridge: sensors and events for automations | 1 day |

M0 tackles the main technical risk (Blazor behind ingress) before any feature work. After M4 you can train with the app for real.

---

## 6. Decisions for you

1. **What does your HA run on?** HA Green/Yellow, a Pi, or an x86 box? Both architectures will be built anyway. This decides which one I test first.
2. **Repository visibility.** The Supervisor installs an app by `git clone`-ing the repository URL. There is no documented way to authenticate that, so the repo that holds `repository.yaml` needs to be public. The *image* can be private, because the Supervisor supports registry credentials (app store › Registries). Options:
   - **a)** Make `JTDDiscipline` public. Simplest.
   - **b)** Keep the code private. A tiny public repo holds only `repository.yaml` and `discipline/`, and the image is either public or private with a GHCR read token added under Registries.
   - **c)** Local app: copy the app folder into `/local_apps` on HA via Samba or SSH, and HA builds it on-device. Fully private, but slow builds, and the docs discourage it except for experiments.
3. **HA integration (M7):** do you want it in v1? It would use `homeassistant_api` plus the REST states and events API. MQTT discovery would be an alternative if you run Mosquitto.
4. **Program list:** are the 8 programs right? Is there a specific plan you follow that you want included exactly?
5. **Default accent:** keep Volt as the out-of-the-box color?

---

## 7. Design review against the official HA docs (2026-12-05)

Sources: `home-assistant/developers.home-assistant` (`docs/apps/*.md`, blog 2026-04-02), `home-assistant/apps-example`, `home-assistant/builder`, `home-assistant/supervisor`, `home-assistant/core` (`components/hassio`). All are the official repositories, read at their current default branch.

| Area | Rev 2 said | Docs / source say | Result |
|---|---|---|---|
| Arch | amd64, aarch64 | Only `aarch64`, `amd64` are valid. armhf/armv7/i386 are deprecated. | ✅ unchanged |
| `image` | `ghcr.io/…/discipline-{arch}` | The generic multi-arch name is preferred. `{arch}` is a compatibility fallback only. | 🔧 changed |
| Build | "GitHub Actions" | The legacy builder is retired. Use the composite actions with BuildKit and no `build.yaml`. `FROM` goes in the Dockerfile, and `io.hass.*` labels must be set explicitly. | 🔧 specified |
| Base image | `dotnet/aspnet:alpine` | Docs and examples use `ghcr.io/home-assistant/base` (pinned). `BUILD_FROM` is no longer passed by default since Supervisor 2026.04. | 🔧 changed to HA base + self-contained .NET |
| `init` | not set | Must be `false` on s6-overlay v3 images (the HA base image). | 🔧 added |
| Ingress | port 8099, `X-Ingress-Path`, allow 172.30.32.2 | Same. The prefix is stripped, `X-Forwarded-Prefix` is also sent, and websockets are supported. | ✅ verified in source |
| Ingress session | not covered | 15-minute sliding session. | 🔧 added NF/LOG requirement and M0 test |
| Data / backups | `/data`, `backup_pre` | `/data` is always mapped. `backup: hot` (default) honors `backup_pre` / `backup_post`, and `cold` ignores them. | ✅ |
| HA API | `homeassistant_api`, `http://supervisor/core/api` | Same, with the bearer token from `SUPERVISOR_TOKEN`. A websocket proxy is also available. | ✅ |
| Security | not covered | The rating is capped at 6. Ingress gives +2. Cosign signing and a custom AppArmor profile are best practice. | 🔧 added |
| Presentation | not covered | README, DOCS, CHANGELOG, icon 128², logo ~250×100, translations. | 🔧 added |
| Local testing | "local add-on in /addons" | The HA devcontainer is recommended. On a device, the folder is now `/local_apps`. | 🔧 corrected |
| Private repo | "private repo needs credentials" | Repo cloning has no documented auth. Image registry credentials are supported. | 🔧 clarified (§6.2) |
| Watchdog | not covered | `watchdog: http://[HOST]:[PORT:8099]/…` lets the Supervisor restart a hung app. | 🔧 added |
| Docs location | n/a | Example code now links to `contributors.home-assistant.io`, so the docs may be moving. | ℹ️ watch |
