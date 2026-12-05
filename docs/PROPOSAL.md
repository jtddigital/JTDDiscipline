# Discipline: workout app proposal

A self-hosted workout tracker written in C#. It runs on your laptop and you use it from the laptop browser or from your phone over home Wi-Fi. You plan on the big screen and log sets on the phone at the rack.

![Overview](screenshots/overview.png)

---

## 1. Goals

| Goal | What it means in practice |
|---|---|
| **Dead simple** | Open the app and one tap starts today's workout. One tap logs a set. The rest timer starts on its own. Nothing to set up before your first session. |
| **Automatic progression** | When you finish a session, each lift's next target is worked out from what you actually did. You never have to remember to add 5 lb. |
| **Pretty and modern** | Dark UI with one accent color, big numbers, smooth charts. Layouts are built for a phone first and spread out to a laptop. |
| **Local and private** | One process on the laptop with one SQLite file. No cloud, no accounts. |
| **Fast to build** | One solution, mainstream .NET, nothing unusual to maintain. |

**Not in v1:** multiple users or logins, cloud sync, social features, nutrition, wearables.

---

## 2. Screens (mockups)

All mockups are static HTML in [`docs/mockups/`](mockups/), rendered to PNG in [`docs/screenshots/`](screenshots/). They use the real proposed design tokens, so they double as the starting style guide.

### Laptop

| Today | Programs |
|---|---|
| ![Today](screenshots/desktop-today.png) | ![Programs](screenshots/desktop-programs.png) |
| The next workout with every target already calculated. Arrows mark what went up. One big **Start**. Week strip, streak, recent sessions, PRs. | Prebuilt programs as cards, each with its weekly pattern. The active program shows progress and a shortcut to the next day. |

| Workout builder | History |
|---|---|
| ![Builder](screenshots/desktop-builder.png) | ![History](screenshots/desktop-history.png) |
| Each exercise is a block: type (weight × reps, reps only, time), sets, reps or rep range, start weight, rest, and a progression rule in plain English. The library is searchable in a side panel. | Consistency heatmap, working-weight trends per lift, a session log, and best sets with estimated 1RM. CSV export. |

### Phone

| Today | Active workout | Session complete | Exercises |
|---|---|---|---|
| ![](screenshots/phone-today.png) | ![](screenshots/phone-workout.png) | ![](screenshots/phone-summary.png) | ![](screenshots/phone-library.png) |
| One-thumb **Start**. | Big +/- steppers, **Log set**, plate math, and a rest timer that starts on its own. | Shows exactly what changes next time and why. | Grouped by muscle and filterable. Shows your current weight for each exercise. |

---

## 3. Core features

### 3.1 Exercise database
- About 200 seeded exercises, shipped as a JSON file and loaded into the database on first run. Each one has a name, primary and secondary muscles, equipment, a **tracking type**, a default increment, and optional notes or cues.
- **Tracking types:** `WeightReps` (squat), `Reps` (push-up, or pull-up with optional added weight), `Time` (plank), `WeightTime` (farmer carry). The logging UI changes with the type.
- You can add custom exercises. Seeded ones can be hidden but not deleted.
- *Option:* the public-domain [free-exercise-db](https://github.com/yuhonas/free-exercise-db) dataset could supply the base list plus instructions. Check its license before importing.

### 3.2 Workout design (builder)
- A **program** has one or more **workout days** (Upper A, Lower A…). Each day is an ordered list of exercises.
- For each exercise you set: sets, reps (fixed or a range like 8–12) **or** seconds, start weight, rest time, and a **progression rule**.
- Advanced but tucked away: per-set customization (warm-ups, AMRAP last set, percentage sets) and automatic warm-up sets.
- "Quick workout": a one-off session with no program, logged straight into history.

### 3.3 Automatic progression
The engine runs when a session finishes. It decides each exercise's next target and shows it on the summary screen, where you can override it. It is pure C# with no UI, so it is easy to unit test.

| Rule | Behavior | Used by |
|---|---|---|
| **Linear** | All working sets hit target → `+increment` (default 5 lb upper / 10 lb lower). Miss → retry same weight. *N* misses in a row (default 3) → deload *X*% (default 10%). | Beginner 5×5, Upper/Lower, Full Body |
| **Double progression** | Work within a rep range. When every set hits the top of the range → `+increment` and reset to the bottom. Otherwise aim for +1 rep. | PPL, accessories, Dumbbell Only |
| **Time** | All holds completed → `+N s` (default 5) up to a cap, then suggest a harder variation. | Planks, wall sits, Bodyweight Basics |
| **Percentage wave** | Sets come from % of a training max on a 3–4 week cycle. The training max goes up at the end of each cycle (+5 / +10 lb). | 5·3·1 Wave |
| **Tiered** | Each tier (T1/T2/T3) changes its rep scheme on failure before it deloads. | Tiered Linear |
| **None** | Manual. | Anything |

Other details:
- Weights round to what you can actually load: smallest plate pair, dumbbell steps, machine stack steps. You configure these per equipment type in Settings.
- Units are **lb** or **kg** (global setting). Weights are stored in kg internally so you can switch units without losing precision.
- Estimated 1RM uses the Epley formula, for PRs and charts.

### 3.4 Logging a session
- Today → **Start** creates a session from the next day in the program. Targets are pre-filled.
- Tap **Log set** to accept the target. Use the steppers first if you did something different. The rest timer starts automatically, with vibration where the phone supports it.
- Every tap is saved to the server right away. If the phone locks, the browser reloads, or you switch devices, nothing is lost and you can pick up on either screen.
- You can swap or skip exercises, add an extra set, or add notes during the session.

### 3.5 History
- Every session and set is kept forever. The views are a calendar heatmap, a session list and detail, per-exercise charts (working weight, e1RM, volume), and PR tracking.
- CSV export and a one-click database backup (copy of the `.db` file).

### 3.6 Prebuilt programs (seeded, read-only, "Copy to edit")
Beginner 5×5 · Upper / Lower · Push / Pull / Legs · 5·3·1 Wave · Tiered Linear (T1/T2/T3) · Full Body 3× · Bodyweight Basics · Dumbbell Only.
These use generic names for well-known training patterns and are defined in a seed JSON file, so adding more is just data.

---

## 4. Architecture

```
┌──────────── Laptop ────────────────────────────────────────┐
│  Discipline.Web  (ASP.NET Core, Kestrel on 0.0.0.0:5080)    │
│   ├─ Blazor Web App (Interactive Server render mode)        │
│   ├─ Minimal API  /api/*   (export, backup, health)         │
│   ├─ Discipline.Core  (domain + progression engine)         │
│   └─ EF Core  →  SQLite  discipline.db                      │
└──────────────────────────────▲──────────────────────────────┘
                               │ home Wi-Fi (http://192.168.x.x:5080)
                 laptop browser │ phone browser
```

### Stack
| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10 (LTS)** | Current long-term support release. |
| UI | **Blazor Web App, Interactive Server** | All C#, no JS build chain, and a single process. On a LAN the SignalR round-trip is a few milliseconds, so taps feel instant. |
| Styling | **Hand-written CSS with design tokens** (the mockups' `styles.css`), scoped `.razor.css` per component | Gets the look in the mockups without fighting a component library's theme. No Bootstrap. |
| Charts | Small custom SVG components (line, sparkline, heatmap) | Lightweight and matches the style. A charting package can be added later if needed. |
| Data | **EF Core + SQLite** | Zero setup. One file is easy to back up. Migrations run on startup. |
| Tests | xUnit for `Discipline.Core` (progression rules, plate rounding, e1RM) | The logic that has to be right is isolated and easy to test. |

**Why Interactive Server rather than WebAssembly?** It's simpler: one project, no API layer to keep in sync, and instant startup on the phone. The risk is that a phone drops the SignalR connection when the screen locks. Two things cover that: every action is saved immediately, and the app reconnects and resumes the in-progress session on wake. .NET 10's circuit-state persistence helps too. If that ever feels clunky, the UI components can move to the WebAssembly render mode with little rework.

### Projects
```
src/
  Discipline.Web/          ASP.NET Core host, Blazor components, EF Core, seed data
    Components/            Pages (Today, Workout, Programs, Builder, Exercises, History, Settings)
    Data/                  DbContext, migrations, Seed/*.json (exercises, programs)
    wwwroot/css/app.css    design tokens (from docs/mockups/styles.css)
  Discipline.Core/         Entities, progression engine, unit conversion, plate math
tests/
  Discipline.Core.Tests/
```

### Data model (first cut)
```
Exercise         Id, Name, PrimaryMuscle, SecondaryMuscles, Equipment, TrackingType,
                 DefaultIncrementKg, IsCustom, IsHidden, Notes
Program          Id, Name, Description, Goal, Level, DaysPerWeek, IsBuiltIn, ProgressionStyle
WorkoutDay       Id, ProgramId, Name, Order
DayExercise      Id, WorkoutDayId, ExerciseId, Order, Sets, RepsMin, RepsMax, Seconds,
                 RestSeconds, ProgressionRule (type + JSON params), AutoWarmup
SetTemplate      Id, DayExerciseId, Index, Kind (Warmup/Working/AMRAP), Reps, Seconds, PercentOfTM   -- optional per-set overrides
ExerciseState    Id, DayExerciseId, CurrentWeightKg, CurrentReps, CurrentSeconds,
                 TrainingMaxKg, ConsecutiveMisses, CycleWeek                 -- the "next target"
ActiveProgram    ProgramId, StartedOn, NextWorkoutDayId
Session          Id, WorkoutDayId?, StartedAt, FinishedAt, Notes, BodyweightKg?
SessionSet       Id, SessionId, ExerciseId, Order, SetIndex, Kind,
                 TargetWeightKg, TargetReps, TargetSeconds,
                 ActualWeightKg, ActualReps, ActualSeconds, CompletedAt
Setting          Key, Value   (units, plate inventory, bar weight, default rest, theme)
```
Copying a built-in program creates a full copy, so editing your version never changes the original template.

---

## 5. Running it on the laptop and phone

- `dotnet run` (or a published self-contained `Discipline.exe`) listens on `http://0.0.0.0:5080`.
- On first run the app:
  - finds the laptop's LAN IP and shows it on screen with a **QR code** (bottom of the sidebar) for the phone to scan;
  - prints the firewall command to allow port 5080 on private networks (Windows: `New-NetFirewallRule -DisplayName Discipline -Direction Inbound -LocalPort 5080 -Protocol TCP -Profile Private -Action Allow`).
- On the phone, use **Add to Home Screen** for an app-like icon and full-screen view (web manifest plus icons).
- *Optional:* start automatically with Windows via Task Scheduler, or install as a Windows Service using `UseWindowsService()`.

### Security (deliberately light)
- No login. Binding to the LAN plus a Windows firewall rule scoped to the **Private** profile only.
- *Later, if wanted:* a 4-digit PIN cookie, or HTTPS with a local CA (mkcert). HTTPS is also what unlocks the browser's **screen wake-lock** API and an offline-capable PWA on the phone. Over plain HTTP, the phone's own auto-lock setting applies during workouts.

---

## 6. Milestones

| # | Deliverable | Rough size |
|---|---|---|
| M0 | Solution skeleton, design tokens, app shell (sidebar / tab bar), LAN hosting + QR, SQLite + migrations | 1 day |
| M1 | Exercise library: seed ~200, browse/search/filter, custom exercises | 1 day |
| M2 | Programs + builder: days, exercise blocks, set/rep/time config, progression rule picker, seed 8 programs, copy-to-edit | 2–3 days |
| M3 | Active workout: start from Today, log sets, steppers, rest timer, plate math, resume after disconnect | 2 days |
| M4 | Progression engine + session summary (unit-tested), override next targets | 1–2 days |
| M5 | History: session list/detail, heatmap, lift charts, PRs, CSV export, backup | 2 days |
| M6 | Polish: animations, empty states, settings (units, plates, bar, rest defaults), home-screen icon | 1–2 days |

Each milestone ends with something usable. After M4 you can train with it for real.

---

## 7. Decisions for you

1. **Units:** lb by default (as mocked), or kg?
2. **One user or a household?** v1 assumes one person. Adding simple profiles (no passwords) is cheap if done early.
3. **Laptop OS:** I'm assuming Windows (firewall and autostart notes). Say if it's macOS or Linux.
4. **Program list:** are the 8 programs above the right set? Any specific plan you already follow that you want included exactly?
5. **Theme:** dark only (as mocked), or dark + light?
6. **Accent color:** volt green as shown, or something else? It's a single CSS variable.
