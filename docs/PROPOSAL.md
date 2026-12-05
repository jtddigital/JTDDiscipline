# Discipline: workout app proposal (rev 2)

A workout planner and tracker written in C# that runs as a **Home Assistant app**. Home Assistant renamed "add-ons" to "apps" in 2026.2; this doc uses both terms. Discipline appears as a **Discipline** entry in the HA sidebar on the laptop and in the HA Companion app on the phone. You plan on the big screen and log sets on the phone.

![Overview](screenshots/overview.png)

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

### 4.1 Stack
| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10 (LTS)** on `mcr.microsoft.com/dotnet/aspnet:10.0-alpine` | Microsoft-maintained base image built for both 64-bit architectures HA supports (`amd64`, `aarch64`). Small, about 110 MB. |
| UI | **Blazor Web App, Interactive Server** | All C#, one process, and no API layer to keep in sync. Its SignalR websocket works through HA ingress, which supports websockets. |
| Styling | Hand-written CSS design tokens (from the mockups), scoped `.razor.css` | Gives the look in the mockups and makes theming a single CSS variable. |
| Charts | Small custom SVG components | Lightweight and use the theme colors. |
| Data | **EF Core + SQLite** at `/data/discipline.db` | `/data` is the app's persistent volume and is included in HA backups. |
| Tests | xUnit on `Discipline.Core` | Progression, plate rounding, e1RM, contrast math. |

### 4.2 Running behind HA ingress
Ingress is how HA shows an app inside its own UI with HA's login. The app has to handle three things:
1. **Dynamic base path.** HA proxies `/api/hassio_ingress/<token>/…` to the app and sends `X-Ingress-Path`. A small middleware sets `Request.PathBase` from that header, and `App.razor` renders `<base href="@ingressPath/">`. All links, static assets and the Blazor websocket then resolve correctly.
2. **Trust only the ingress proxy.** HA's login is the security. The app accepts requests on port 8099 only from the Supervisor's ingress address (`172.30.32.2`) and does not publish a host port by default.
3. **Reconnects.** Ingress sessions and phone screen locks can drop the Blazor circuit. Saving every action immediately and resuming on reconnect covers it.

Because the same app also runs with no ingress header, **day-to-day development happens on the laptop** with `dotnet watch` at `http://localhost:5080`. Only packaging needs HA.

### 4.3 Packaging and distribution
```
repository.yaml                 HA app repository manifest
discipline/                     the HA app definition
  config.yaml                   name, version, arch, ingress, image, options
  DOCS.md  CHANGELOG.md  icon.png  logo.png
  translations/en.yaml
src/  tests/                    .NET solution
Dockerfile                      multi-stage: sdk → publish → aspnet-alpine
.github/workflows/publish.yml   on tag: build amd64 + aarch64 → GHCR
```

`discipline/config.yaml` (sketch):
```yaml
name: Discipline
version: "1.0.0"
slug: discipline
description: Workout planner and tracker with automatic progression
arch: [amd64, aarch64]
image: ghcr.io/jtddigital/discipline-{arch}
ingress: true
ingress_port: 8099
panel_icon: mdi:dumbbell
panel_title: Discipline
homeassistant_api: true          # only needed for §3.8
backup: hot
backup_pre: wget -qO- http://127.0.0.1:8099/internal/backup-prepare   # SQLite checkpoint
options:
  log_level: info
schema:
  log_level: list(debug|info|warning|error)
```

**Release flow:** push a tag → GitHub Actions builds both architectures and pushes the images to GHCR → bump `version` in `config.yaml` → HA shows **Update** like any other app.

**Prebuilt images rather than building on the HA box:** building .NET on a Raspberry Pi-class device is slow and memory-hungry. With prebuilt images, an install or update is just a download.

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
- **Backups:** HA backups include `/data`, so your full history is in every HA backup. `backup_pre` checkpoints SQLite first so the copy is consistent.
- **Screen wake lock:** browsers only allow it over HTTPS. If you reach HA over HTTPS (Nabu Casa or your own certificate), the app keeps the screen awake during workouts. Otherwise your phone's auto-lock applies, and nothing is lost because every tap is saved.

### 4.6 Resource use
About 100–150 MB RAM while idle and negligible CPU. Fine on HA Green / Yellow, Pi 4/5 (64-bit) or any x86 box.

---

## 5. Milestones

| # | Deliverable | Rough size |
|---|---|---|
| **M0** | **Packaging spike first:** a skeleton Blazor app running in HA behind ingress (base path, websocket, phone Companion app), multi-arch Dockerfile, `config.yaml`, GitHub Actions → GHCR, installed on your HA. Plus design tokens and the app shell. | 1–2 days |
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

1. **What does your HA run on?** HA Green/Yellow, a Pi, or an x86 box? This confirms the `aarch64` and/or `amd64` images.
2. **Repository visibility.** HA installs apps by cloning a repository URL and pulling the image, and neither step can use credentials. Options:
   - **a)** Make `JTDDiscipline` public. Simplest.
   - **b)** Keep the code private. A tiny public repo holds only `repository.yaml` and `config.yaml`, pointing at a public GHCR image.
   - **c)** Copy the app folder into HA's `/addons` share (Samba/SSH) as a *local app*. HA then builds it on-device, which is slow but fully private.
3. **HA integration (M7):** do you want it in v1? If yes, do you run an MQTT broker (better entities) or should I use the simple REST approach?
4. **Program list:** are the 8 programs right? Is there a specific plan you follow that you want included exactly?
5. **Default accent:** keep Volt as the out-of-the-box color?
