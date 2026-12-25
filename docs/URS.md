# Discipline: User Requirements Specification (URS)

| | |
|---|---|
| **Document** | URS-DISCIPLINE |
| **Version** | 0.40 |
| **Date** | 2026-12-09 |
| **Status** | Baselined 2026-12-05. v1.18.0: 56 Verified, 82 Implemented (awaiting checks on a real HA install), 1 Agreed. |
| **Related** | [PROPOSAL.md](PROPOSAL.md) (design), [mockups](screenshots/) |

## How we use this document

1. **This is the source of truth for scope.** If something isn't here, it isn't in v1. Scope changes update this file **first**, with a line in the [change log](#change-log).
2. Every requirement has a stable **ID** (e.g. `PROG-03`). Commits, PRs, tests and issues reference IDs: `feat(log): rest timer [LOG-03]`.
3. **Status** moves through `Proposed → Agreed → Implemented → Verified`. Something is *Verified* only once its acceptance criteria have been demonstrated, by an automated test or a recorded manual check.
4. Each milestone closes only when all its *Must* items are *Verified*.

**Priority (MoSCoW):** **M** = Must · **S** = Should · **C** = Could · **W** = Won't (this release)

**Source:**

| Code | Meaning |
|---|---|
| **U1** | Your original brief |
| **U2** | Your rev-2 direction: HA app, lb, single user, dark + accent color |
| **U3** | "Verify against the HA docs; track in a URS" |
| **U4** | Answers to the open items: Pi, public repo, HA integration in v1, more programs, Volt default, all requirements approved |
| **U6** | Plate math calculator for barbell and dumbbell; an equipment inventory with plate counts and other equipment; a "My equipment" filter on Exercises |
| **U5** | Feedback from the first real install: easier back button, weekday labels on day grids, and buttons that stopped responding (programs, filters, Quick workout, Copy to edit) |
| **U10** | "A goals and forecast screen that ties into the program: a goal could be a normal program day (5 × 5 at 315), an e1RM, etc." |
| **U11** | "A better way to go back": creating an exercise while editing a program returns to the program editor; History shows the forecast and goals |
| **U12** | "Set a linear progression for just reps or time; set the starting weight for a program exercise" |
| **U13** | "Track run mileage and time and estimate calories burned, with the calorie parameters in Settings; runs in a program like any other exercise; track body weight by hand or from a configurable HA sensor; trends over weeks, months and years; configurable time periods on Today, including a start date, hidden in a menu" |
| **U14** | "Add Body & trends to the phone tab bar; allow scheduling a program over 2 weeks" |
| **U15** | "Pull in historical weights from an HA sensor; make the calorie calculation more configurable, with a simple '100 calories per mile' way; a calories-eaten interface with its own section for macros; quick add on Today; Today's totals show calories burned and eaten" |
| **U16** | "Add a CSV import feature for weight, food, workouts" |
| **U17** | "I need to be able to overwrite workouts with imports if I choose" |
| **U18** | "The food section on Today should reflect net calories, not just eaten. Show total eaten on the bar but make the net a different color, and indicate the total you can have with net" |
| **U19** | "The Food page should get similar treatment [net calories]. Add a BMR calculation based on current weight and body stats, and display it on the card and page as a baseline separate from the calorie goal" |
| **U20** | "The food card on Food and Today should say gross calories / net calories allowed (target + calories from exercise). Remove the cut-off kcal in the calories box. Daily food targets static or a % of calories. One totals card with the graph in it. Today configurable from Settings: cards hidden or moved up and down. The records card also in Goals" |
| **U21** | "I want to be able to adjust the servings of a food after it's added. The phone display should have food in the bottom bar. I need to be able to adjust previous days of food." |
| **U22** | "There should be more personal records for running. Fastest mile, 5k, 10k, half marathon, marathon." |
| **U23** | "Add a 'copy yesterday' feature to food." |
| **U24** | "Introduce the concept of recipes. A recipe is a collection of foods under a single item that can be used like a food. Recipes can be duplicated. Recipes aggregate the calories and macros of the foods contained within. Create a page for managing and configuring foods. Add labels to foods (used badges to display) but in the configure page they can be sorted and filtered by labels and same in the recipe config. The add food badge on the food page is going to get unwieldy, replace it with a scrollable table (also scrollable from phone) that can be sorted and filtered, just like the new recipe and food config. Have its default sorting be for 'last used'. The…" (the message ended there) |
| **U25** | "I want the ability to manually set the overall workout timer. Example: I went for a run and didn't start the workout; after the run it should be equivalent to the run time." |
| **U26** | "I want an AI tool for adding new foods and recipes: query like \"nutrition in a rib eye\" and it fills in all the information, with a small response such as \"I couldn't find exact nutrition of a Wally World cheeseburger so I assumed…\". The same for recipes, creating foods the database doesn't have yet and suggesting the database's when it does. Also a link to TikTok, Instagram or a recipe page, extracted from it. Use Anthropic as the AI. The key is added from the app config." |
| **U27** | "When creating new foods with the recipe AI, it should also apply labels, like it does for the overall recipe." |
| **U28** | "Add a subjective assessment of how a workout exercise felt to an active workout, like great, good, average, bad, bad form; think of more things. Progression to higher weights on programs should be able to be tied to it. For example if you finish a set but you felt pain or form was bad, you don't progress. If it happens 3 times, you deload." |
| **D** | Derived by design, to meet a user goal. Needs your OK. |
| **HA** | Platform constraint from the official HA developer docs. The file is named. |
| **SRC** | Verified in the HA source code (supervisor / core) |

---

## 1. General and product

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| GEN-01 | The application **shall** be written in C# (.NET 10). The UI uses Blazor/Razor. JavaScript is limited to small interop shims (haptics, wake lock). | M | U1 | Repo contains no JS framework or bundler. JS files < 200 lines in total. | M0 | Verified |
| GEN-02 | The application **shall** run as a Home Assistant app (formerly called an add-on) installed from the HA app store. | M | U2 | Fresh HA: add the repository URL → install → start → **Discipline** appears in the sidebar and opens. | M0 | Implemented |
| GEN-03 | Every screen **shall** be optimized for both PC and phone viewing. | M | U1 | Each screen is usable at 390 px and at ≥ 1280 px width. No horizontal scrolling. Primary actions are reachable one-handed on the phone. | all | Verified |
| GEN-04 | Using the app **shall** be dead simple. | M | U1 | From opening the app, today's workout starts in **1 tap** and a set logs in **1 tap**. No configuration is needed before the first workout. | M3 | Implemented |
| GEN-05 | The UI **shall** be pretty, sleek and modern, consistent with the approved mockups. | M | U1 | Design review of each screen against `docs/screenshots/` passes. | all | Implemented |
| GEN-06 | The application **shall** support a single user. There are no in-app accounts or logins. | M | U2 | No user or profile tables. No login screen. | M0 | Verified |
| GEN-07 | All weights **shall** be in pounds (lb). Weights are stored as decimal lb. | M | U2 | No kg anywhere in the UI. A 2.5 lb increment round-trips exactly. | M1 | Implemented |
| GEN-08 | The UI **shall** use a dark theme only. | M | U2 | There is no light-mode toggle. All screens render dark. | M0 | Verified |
| GEN-09 | Every drill-down page (program, program builder, exercise, session) **shall** have a large back button at the top, because inside HA there is no browser back button. | M | U5 | Each of these pages shows a ≥ 40 px back control that returns to its parent list. | M6 | Implemented |
| GEN-10 | Every day-of-week grid **shall** label its days M, T, W, Th, F, Sa, Su: in the top-left corner of each cell, or beside each row where the cells are too small for text (history heatmap). | M | U5 | Today's week strip, program schedules, the builder schedule and the heatmap all show the labels. Each box in Today's week strip holds the weekday, the date and the day's status together (U9). | M6 | Implemented |
| GEN-11 | A back button **shall** return to the screen it was opened from, with that screen's place kept (the builder's workout, for example); opened directly, it returns to its parent list as GEN-09. | M | U11 | Program page → exercise → Back returns to the program page; Session opened from Today → Back returns to Today. | M11 | Implemented |

## 2. Exercise database

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| EX-01 | The app **shall** ship a seeded database of exercises to pick from. | M | U1 | At least 150 exercises present on first start, covering every muscle group and equipment type. | M1 | Verified |
| EX-02 | Each exercise **shall** have a name, primary and secondary muscles, equipment, tracking type and default increment. | M | D | Seed JSON validates against the schema. The library shows these fields. | M1 | Implemented |
| EX-03 | Tracking types **shall** include weight × reps, reps (with optional added weight), time, and weight × time. | M | U1 | One seeded exercise of each type can be added to a workout and logged. | M1 | Implemented |
| EX-04 | The library **shall** be searchable by name and filterable by muscle and equipment. | M | D | Typing "split" lists only split-squat variants. Muscle and equipment chips filter the list. | M1 | Implemented |
| EX-05 | The user **should** be able to create and edit custom exercises and hide seeded ones. | S | D | A custom exercise appears in the library and the builder. A hidden one does not. | M1 | Implemented |

## 3. Workout design

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| WD-01 | The user **shall** be able to design workouts by choosing exercises from the database and ordering them. | M | U1 | Add, remove and reorder exercises in a workout day. Changes persist. | M2 | Implemented |
| WD-02 | For each exercise, the user **shall** set the weight, number of sets, and either reps (fixed or a range) **or** time per set, plus rest time. | M | U1 | Both a "5 × 5 @ 235 lb" block and a "3 × 60 s" block can be saved and then run. | M2 | Implemented |
| WD-03 | The user **shall** be able to build lifting programs made of several workout days that rotate in order. | M | U1 | A 4-day program advances A → B → C → D → A across sessions. | M2 | Verified |
| WD-04 | The builder **should** support per-set overrides: warm-up, AMRAP, and % of training max. | S | D | A 5·3·1-style day can be defined without code changes. | M2 | Implemented |
| WD-05 | The app **could** generate warm-up sets automatically. | C | D | With the toggle on, the bar / 50% / 70% / 85% warm-up sets appear before the working sets. | M6 | Implemented |
| WD-06 | The user **should** be able to run a quick, ad-hoc workout without a program. | S | D | Quick workout → add exercises → log → it appears in history. | M3 | Implemented |
| WD-07 | The user **shall** choose how a program's workouts fall on the week, on the program page, for built-in and custom programs alike: **Rotation** (pick training days; workouts go in order and a missed one waits) or **Fixed days** (pick the workout for each weekday). Today and the week strip follow the choice. | M | U9 | Rotation: toggling a weekday makes it a training day and the order is shown. Fixed: with Upper A on Monday and Lower A on Tuesday, Today shows Upper A on Monday; once it is done, Today shows Lower A for Tuesday. Copies keep the assignment; deleting a workout frees its weekdays. | M9 | Verified |
| WD-08 | Creating a custom exercise from the program builder **shall** return to the builder on the same workout, with the new exercise added to it. | M | U11 | Builder on Lower A → Create a custom exercise → Create: the builder shows Lower A with the new exercise added and open. | M11 | Implemented |
| WD-09 | A program's schedule **shall** span **1 or 2 weeks**, chosen on the program page in both modes. With 2 weeks, Week 1 and Week 2 each have their own training days (Rotation) or workout per weekday (Fixed days), and the user **shall** say which of the two the current week is. Today, the week strip, Up next and the forecasts **shall** follow the cycle. Going back to 1 week keeps Week 1. | M | U14 | Fixed, 2 weeks, Week 1 Mon A · Wed B · Fri A and Week 2 Mon B · Wed A · Fri B, this week = Week 1: Today shows A on this Monday and B on next Monday. Rotation, 2 weeks, Week 1 M/W/F and Week 2 Tu/Th: the forecast dates follow that pattern. Marking this week as Week 2 swaps them. | M14 | Implemented |

## 4. Prebuilt programs

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| PRG-01 | The app **shall** include prebuilt programs that are easy to select. | M | U1 | From Programs, a prebuilt program is activated in **≤ 2 taps** and Today shows its first day. | M2 | Verified |
| PRG-02 | The app **shall** ship at least 14 prebuilt programs: the 8 in PROPOSAL §3.6, plus more covering minimal-time, machine-only, kettlebell, body-part split, power/size and conditioning. | M | U4 | At least 14 programs are present, and each one activates and runs one full rotation in tests. | M2 | Verified |
| PRG-03 | Prebuilt programs **should** be read-only and offer "Copy to edit". | S | D | Editing a copy never changes the original. | M2 | Implemented |
| PRG-04 | Programs **should** be defined as seed data (JSON), not code. | S | D | Adding a program means adding one JSON file, with no C# changes. | M2 | Implemented |

## 5. Automatic progression

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| PROG-01 | When a session is finished, the app **shall** automatically calculate the nominal weight (or reps or time) for the next session. | M | U1 | Completing 5/5 sets of a linear lift at 235 lb makes the next target 240 lb with no user action. | M4 | Verified |
| PROG-02 | Progression rules **shall** include Linear, Double progression, Time and None. | M | D | Unit tests cover each rule. | M4 | Verified |
| PROG-03 | Progression rules **should** also include Percentage wave and Tiered, as needed by the prebuilt programs. | S | D | The 5·3·1 and Tiered programs progress correctly over one full cycle in tests. | M4 | Verified |
| PROG-04 | A missed target **shall** repeat the same weight. N consecutive misses **shall** deload by X% (defaults: N = 3, X = 10%). | M | D | Tests: miss → same weight. 3rd consecutive miss → −10%, rounded per PROG-05. | M4 | Verified |
| PROG-05 | Calculated weights **shall** round to loadable values using the configured bar, plates, dumbbell steps and machine steps. | M | D | With a 45 lb bar and 2.5 lb smallest plates, a raw 237.3 lb becomes 235 lb. | M4 | Verified |
| PROG-06 | The session summary **shall** show each next target with the reason (e.g. "+5", "retry", "deload"). The user **shall** be able to override a target before saving. | M | D | Summary screen matches the mockup. An overridden value is used next time. | M4 | Implemented |
| PROG-07 | The progression engine **shall** be pure C# with automated tests for success, miss, deload and rounding for every rule. | M | D | `Discipline.Core.Tests` passes in CI. | M4 | Verified |
| PROG-08 | A lift **shall** be able to progress linearly by **reps** alone at the same weight, or by **time** alone, with an optional cap: weight × reps lifts offer Linear: add weight and Linear: add reps; bodyweight lifts add reps; holds and loaded holds add time (loaded holds can add weight instead). | M | U12 | 3 × 10 @ 25 lb on Linear: add reps (+1) becomes 3 × 11 @ 25 lb after a clean session and stops at a cap of 12; a miss repeats; 3 misses deload the reps. 3 × 30 s on Linear: add time (+5 s) becomes 35 s. | M12 | Implemented |
| PROG-09 | The user **shall** set where each lift of any program starts or now stands (weight, training max, reps or time), built-in programs included, from the program page. In the builder, changing a lift's start also moves its current target when it has already been trained. | M | U12 | On a built-in 5 × 5, setting Back Squat to 135 lb makes the next squat 5 × 5 @ 135 lb, and progression continues from there. | M12 | Implemented |
| PROG-10 | On a program lift, the rating (LOG-10) **shall** decide whether the lift progresses, by an effect set per rating in Settings: **progress** as the sets earned, **hold** the target without counting a miss, or count as a **miss** even when every set was hit, so that the misses before a deload (PROG-04, default 3 in a row) count it. Defaults: Off holds; Bad form and Pain are misses; the rest progress. The summary's reason **shall** name the rating. An unrated exercise progresses as before. | M | U28 | 5 × 5 at 235 lb all hit but rated Pain: next target 235 lb, "Pain: miss 1 of 3". Rated Pain (or Bad form) at the next two sessions too: the third deloads by 10%. Rated Off: 235 lb again, misses unchanged. Rated Good: 240 lb. | M25 | Verified |

## 6. Session logging

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| LOG-01 | Starting a session **shall** pre-fill every set with its target. | M | U1 | Start → every set shows its target weight and reps or time. | M3 | Verified |
| LOG-02 | A set **shall** be logged with one tap. Steppers **shall** adjust weight, reps or time before logging. | M | U1 | One tap marks the set done with the target values. The +/− steppers change values in the configured increments. | M3 | Verified |
| LOG-03 | A rest timer **shall** start automatically after each logged set, with +30 s and Skip. | M | D | Timer starts within 0.5 s of logging. Haptic alert at 0 where supported. | M3 | Implemented |
| LOG-04 | Timed sets **shall** have a countdown for the hold. | M | U1 | A 60 s plank set counts down and logs the time achieved. | M3 | Implemented |
| LOG-05 | Every logged set **shall** be saved immediately. The in-progress session **shall** resume exactly after a reload, disconnect or device switch, with no data loss. | M | D, SRC | Kill the connection mid-set → reopen → the same set is shown. Also tested with the phone asleep for more than 15 minutes (ingress session expiry). | M3 | Implemented |
| LOG-06 | The workout screen **should** show the plate breakdown per side. | S | D | 235 lb shows "45 · 45 · 5" per side on a 45 lb bar. | M3 | Implemented |
| LOG-07 | The user **should** be able to swap or skip an exercise, add a set, and add notes during a session. | S | D | Each action is reflected in history. | M3 | Implemented |
| LOG-08 | The app **could** keep the screen awake during a session when the browser allows it (HTTPS only). | C | D | Over HTTPS the screen stays on, and over HTTP nothing breaks. | M6 | Implemented |
| LOG-09 | The workout's elapsed time **shall** be settable. On the workout screen, tapping the clock **shall** let the user type the time (minutes, m:ss or h:mm:ss) or, in one tap, set it to the total time of the session's runs; when the runs logged add up to more than the clock, the screen **shall** offer that. A finished session's duration **shall** be settable on its detail screen. Setting it moves the start of a session in progress, or the end of a finished one; the clock keeps counting from the new time. | M | U25 | Starting a workout and logging a 3.1 mi run of 28:30 a minute later offers "Set the clock to 28:30"; one tap makes the clock read 28:30 and count on from there. On a finished session's detail screen, setting 45 makes it last 45 min. | M23 | Verified |
| LOG-10 | During a workout each exercise **shall** take a rating of how it felt, in one tap once a set is logged: **Easy** (lots left), **Great**, **Good**, **Okay**, **Grind** (barely got it), **Off** (weak or tired), **Bad form** or **Pain**. It **shall** be changeable until the workout is finished, and **shall** show on the session summary and in history. | M | U28 | After logging Back Squat, tapping Pain marks it; the summary and the session in History show "Pain" against Back Squat. | M25 | Verified |

## 7. History

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| HIS-01 | The app **shall** keep a history of every session and set indefinitely. | M | U1 | Sessions from month 1 are still visible after 12 months of use. | M5 | Implemented |
| HIS-02 | The app **shall** provide a session list and a session detail view. | M | U1 | Detail shows each exercise and set with target vs actual. | M5 | Implemented |
| HIS-03 | History **should** show per-lift charts (weight, e1RM, volume) and a consistency heatmap. | S | D | Matches the History mockup. | M5 | Implemented |
| HIS-04 | The app **should** detect and display personal records. | S | D | A PR is flagged on the summary and in history (e1RM by the Epley formula). | M5 | Implemented |
| HIS-05 | The app **should** export history as CSV. | S | D | The CSV opens in Excel with one row per set. | M5 | Verified |
| HIS-06 | The app **shall** keep **running records**: the fastest mile, 5K, 10K, half marathon and marathon. A completed run set (an exercise with "run" or "jog" in its name) counts for every distance it covers (within 1 %, so a 3.1 mi run is a 5K), timed at the run's average pace, since a set holds only its total distance and time. A run faster than every earlier one at a distance **shall** be a PR like a lift's (HIS-04), on the session and in the records; a first run at a distance is its first record. A pace under 3:30 /mi is ignored as a typo. History and Goals **shall** list the current record at each distance, with its pace, date and session. | M | U22 | A 3.2 mi run in 25:36 sets a 5K of 24:51 and a mile of 8:00 (8:00 /mi), and its session shows 2 PRs; a later 1 mi in 7:30 beats only the mile. History and Goals show both, and the 10K, half marathon and marathon as not yet run. | M20 | Verified |

## 8. Theming

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| TH-01 | The user **shall** be able to change the accent color used for buttons, highlights, progress, checkmarks and charts. | M | U2 | Changing the accent in Settings recolors every accent element on every screen. | M6 | Implemented |
| TH-02 | Settings **should** offer at least 8 preset accents plus a custom hex color. | S | D | Matches the Settings › Appearance mockup. | M6 | Implemented |
| TH-03 | Text on accent-colored controls **shall** automatically keep a contrast ratio of at least 4.5 : 1. | M | D | Every preset, and the custom colors #FFFFFF, #000000 and #808080, render readable button text. Unit-tested. | M6 | Verified |
| TH-04 | The chosen theme **should** apply on all devices and render on the first frame, with no flash of the default color. | S | D | Change on the PC, open on the phone, and the new color shows immediately. | M6 | Implemented |
| TH-05 | Meaning colors (PR, retry/warning, failure) **should** stay fixed regardless of the accent. | S | D | A violet accent does not change the PR badge color. | M6 | Implemented |

## 9. Home Assistant platform constraints

These come from the official docs (`developers.home-assistant/docs/apps/*`) and the HA source code. They are **Must** because the app won't install, or won't work, without them.

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| HA-01 | `discipline/config.yaml` **shall** define the required keys `name`, `version`, `slug`, `description` and `arch: [aarch64, amd64]`. | M | HA `configuration.md` | The Supervisor loads the app without warnings. | M0 | Implemented |
| HA-02 | Images **shall** be prebuilt, multi-arch and published to GHCR. `image` **shall** be the generic multi-arch name, and `version` **shall** equal the image tag. | M | HA `publishing.md` | Install pulls the image with no on-device build. | M0 | Implemented |
| HA-03 | CI **shall** build with the HA builder composite actions (BuildKit). The Dockerfile **shall** contain a pinned `FROM`, use no `build.yaml`, and set explicit `io.hass.*` labels. | M | HA blog 2026-04-02 | CI is green on release and both arch images are signed. | M0 | Implemented |
| HA-04 | The UI **shall** be served via ingress (`ingress: true`, port 8099), with a sidebar panel (`mdi:dumbbell`, "Discipline"). | M | HA `presentation.md` | Opens from the sidebar on PC and in the Companion app. | M0 | Implemented |
| HA-05 | The server **shall** accept connections only from `172.30.32.2`, plus loopback for the backup hook. | M | HA `presentation.md` | A request from any other container IP is refused. | M0 | Verified |
| HA-06 | The app **shall** work under the dynamic base path given in `X-Ingress-Path` (`/api/hassio_ingress/<token>`), and **shall** also work with no header (local dev). | M | HA, SRC | No 404 on any asset or route under ingress, or at `localhost`. | M0 | Verified |
| HA-07 | The app **shall** use only HTTP/1.x and WebSockets through ingress. | M | HA `presentation.md`, SRC | The Blazor circuit connects over WS through ingress. | M0 | Verified |
| HA-08 | Persistent data **shall** live only under `/data`. Options (if any) **shall** be read from `/data/options.json`. | M | HA `configuration.md` | Restarting or updating the app keeps all data. | M0 | Verified |
| HA-09 | The database **shall** be included consistently in HA backups (`backup: hot` with a `backup_pre` SQLite checkpoint). | M | HA `configuration.md` | Back up → restore on a fresh HA → history is intact. | M5 | Implemented |
| HA-10 | The app **shall** keep the maximum HA security rating. That means ingress, and no `host_network`, `privileged`, `full_access` or `docker_api`. Images **should** be Cosign-signed, and a custom `apparmor.txt` **should** be provided. | M | HA `presentation.md`, `security.md` | The app store shows rating 6. | M0 / M6 | Implemented |
| HA-11 | The app **shall** include store presentation files: `README.md`, `DOCS.md`, `CHANGELOG.md`, `icon.png` (128×128), `logo.png` (~250×100) and `translations/en.yaml`. | M | HA `presentation.md` | The store page shows the icon, logo, docs and changelog. | M0 | Implemented |
| HA-12 | `repository.yaml` (with at least `name`) **shall** be at the repo root. No other file **shall** be named `config.yaml`. | M | HA `repository.md`, `configuration.md` | The repo URL adds cleanly in HA. | M0 | Implemented |
| HA-13 | Logs **shall** go to stdout/stderr. | M | HA `testing.md` | Logs are visible on the app's Log tab. | M0 | Verified |
| HA-14 | Day and week boundaries **shall** use the container `TZ` set by the Supervisor. | M | SRC | A session at 11:30 PM counts for that local day. | M3 | Implemented |
| HA-15 | A `watchdog` health endpoint **should** let the Supervisor restart a hung app. | S | HA `configuration.md` | Killing the web host causes an automatic restart. | M0 | Implemented |
| HA-16 | Releases **should** be tested in the official HA devcontainer before publishing. | S | HA `testing.md` | Release checklist item is ticked. | M0 | Agreed |
| HA-17 | Idle memory **should** be ≤ 200 MB, so the app fits HA Green / Pi-class hardware. | S | D | Measured from the app's info page. | M6 | Implemented |
| HA-18 | The Anthropic API key **shall** be set on the app's Configuration tab as a password option (`anthropic_api_key`, read from `/data/options.json`, HA-08), with the model as an option too (default `claude-opus-5-6`). The key **shall not** appear in the UI, logs or exports. Requests go to the Anthropic API only when the user asks Claude something. | M | U26 | With the key set, Ask AI works; the Log tab shows the request but not the key; with it blank, Ask AI says how to add it. | M24 | Implemented |

## 10. Home Assistant integration

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| INT-01 | The app **shall** publish workout sensors (workout active, next workout, last workout, streak, rest end time) through `http://supervisor/core/api` with `SUPERVISOR_TOKEN` (`homeassistant_api: true`). | M | U4, HA `communication.md` | The entities appear in HA and update within 2 s of a change. | M7 | Implemented |
| INT-02 | The app **shall** fire HA events: workout started or finished, set logged, rest finished, PR. | M | U4 | An automation triggered by `discipline_rest_finished` runs. | M7 | Implemented |
| INT-03 | The integration **shall** be switchable in Settings, and the app **shall** work fully when the HA API is unavailable. | M | D | With the HA API down, logging still works and errors are only logged. | M7 | Implemented |

## 11. Non-functional

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| NF-01 | UI interactions **should** respond within 200 ms on the local network. | S | D | Log-set round trip measured under 200 ms on Wi-Fi. | M3 | Implemented |
| NF-02 | The app **shall** recover from a dropped connection or expired ingress session by reconnecting or reloading back to the same screen. | M | SRC | Same test as LOG-05. | M3 | Implemented |
| NF-03 | Tap targets **should** be at least 44 px, and body text contrast **should** meet WCAG AA. | S | D | Spot-checked on each screen. | all | Implemented |
| NF-04 | Database migrations **shall** apply automatically at startup without data loss. | M | D | Updating from v1.0 to v1.1 keeps all history. | M0+ | Implemented |
| NF-05 | Updates **shall** arrive through HA's normal "Update" flow, with changelog notes. | M | HA | Bumping the version makes HA offer the update. | M0 | Implemented |
| NF-06 | Concurrent use (several devices plus the HA bridge) **shall** never end a user's session. Reading or planning **shall not** write. A failing page **shall** show a recoverable error instead of going silently unresponsive. | M | U5 | 24 concurrent plans right after activating a program, and two simultaneous Finish taps, cause no error. A forced page error shows "Something went wrong" with Try again. | M3 | Implemented |

## 12. Out of scope for v1

| Item | Reason |
|---|---|
| Multiple users / profiles | U2: just you |
| kg units | U2: lb only |
| Light theme | U2: dark only |
| Cloud sync / accounts | HA backups and remote access cover this |
| Body measurements beyond body weight, wearables (except an HA weight sensor, BW-02), a food database or barcode scanning (food is logged by hand, NUT-01) | Not requested |
| Locally built (on-device) images | The HA docs discourage them for distribution |


## 13. Equipment and plate math

Added in 0.5 (U6). Numbered after §12 so that existing section references stay valid.

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| EQ-01 | Settings › Equipment **shall** record the plates owned as a count per size (55, 45, 35, 25, 15, 10, 5, 2.5, 1.25 and 0.5 lb), the bars owned (barbell, EZ bar, trap bar, each with its weight), dumbbells (a fixed set as a range, and/or plate-loaded handles with their weight and their own plate counts), the kettlebells owned, and other equipment (machines, cable station, bands, landmine, bench, squat rack, pull-up bar, dip station, plyo box, back-extension/GHD, sled, jump rope, battle ropes, ab wheel). | M | U6 | Each item can be set and survives a restart. | M8 | Verified |
| EQ-02 | A plate calculator **shall** show, for a target barbell weight and a chosen bar, the plates per side using only plates owned (two of a size make a pair). It **shall** show a picture of the loaded bar. When the target can't be made exactly, it **shall** offer the nearest loads below and above. | M | U6 | Owning 2 each of 45, 35, 25, 10, 5 and 2.5: 230 lb on a 45 lb bar is 45 · 35 · 10 · 2.5 per side. 232 lb offers 230 and 235. | M8 | Verified |
| EQ-03 | The calculator **shall** also work for dumbbells, per dumbbell: the nearest dumbbell in a fixed set, or the plates per side of a loadable handle (a pair of handles shares the handle plates across four sides). | M | U6 | Fixed 5–50 by 5: 37 lb gives 35 or 40. Two 5 lb handles with 4 × 10 and 4 × 2.5: 30 lb is 10 · 2.5 per side. | M8 | Verified |
| EQ-04 | The calculator **should** be reachable from the Exercises page, from Settings › Equipment, and from the plate breakdown during a workout (opening with that weight). | S | U6 | Each entry point opens the calculator. | M8 | Verified |
| EQ-05 | Target rounding (PROG-05) and the workout plate breakdown (LOG-06) **shall** use the equipment owned: barbell and landmine targets are loads that can be made with the plates owned, and dumbbell and kettlebell targets are weights owned. | M | U6 | With only 2 × 45 and 2 × 25 plates, a 190 lb target becomes 185 (45 + 25 per side, nearest makeable). | M8 | Verified |
| EQ-06 | The Exercises page **shall** have a "My equipment" filter that shows only exercises doable with the equipment owned, including accessories they need (a pull-up needs a pull-up bar, a bench press needs a bench). Bodyweight exercises with no accessory are always shown. | M | U6 | With no pull-up bar, Pull-up is hidden by the filter. With no barbell, Back Squat is hidden. | M8 | Verified |

## 14. Goals and forecast

Added in 0.13 (U10). A goal is a target on one exercise; the forecast says when the program gets you there.

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| GOAL-01 | The user **shall** be able to set goals on an exercise, of these kinds: **Sets × reps** at a weight (a normal program day, e.g. 5 × 5 @ 315 lb; 1 × 1 is a single), **estimated 1RM** (Epley, as HIS-04), **reps** in one set (optionally with added weight) and **hold time**. A goal **may** have a target date. Goals can be edited and deleted. | M | U10 | Each kind can be created, edited and deleted from the Goals screen and survives a restart. | M10 | Implemented |
| GOAL-02 | Goals **shall** tie into the active program: lifts in the program are offered first, and a Sets × reps goal on one starts from that lift's sets and reps. | M | U10 | Picking Back Squat from a 5 × 5 program prefills 5 sets × 5 reps. | M10 | Implemented |
| GOAL-03 | Each goal **shall** show its progress (best so far against the target, from where it started) and a forecast: the **plan** date, simulating the program's own progression rules, plate rounding and week schedule assuming every session is hit; and the **trend** date from the last 8 weeks of history. With a target date it **shall** say whether the forecast is on time. | M | U10 | Squat on Linear +5 at 5 × 5 @ 300 lb, trained twice a week, with a goal of 315 lb: the plan forecast is the 4th upcoming squat session (300, 305, 310, 315) and its date. A lift whose rule does not progress shows no plan date. The trend needs at least 3 sessions over 2 weeks. | M10 | Implemented |
| GOAL-04 | A goal **shall** count as reached when a finished session meets it, showing the date and a link to that session; a goal already met in history when it is set shows as reached. The session summary **shall** say when it reached a goal. | M | U10 | Logging 5 × 5 @ 315 lb reaches the 5 × 5 @ 315 goal and the summary shows it. | M10 | Implemented |
| GOAL-05 | The Goals screen **shall** forecast the active program: for each lift, the target now, in 4 and 8 weeks, and at the program's end when it has a length, assuming every session is hit. | S | U10 | Each lift of the active program is listed with those columns, matching the plan simulation. | M10 | Implemented |
| GOAL-06 | Today **should** show the active goals with their progress and forecast date. | S | U10 | With goals set, Today lists up to three, each linking to the Goals screen. | M10 | Implemented |
| GOAL-07 | The Goals screen **shall** be reachable from the sidebar and the phone tab bar. | M | U10 | Both show a Goals entry that opens the screen. | M10 | Implemented |
| GOAL-08 | History **shall** show the goals and the forecast: the main-lift chart continues each line 8 weeks ahead along the program's plan (drawn dashed), and History lists the open goals and the program forecast (GOAL-05). | M | U11 | With an active program, each charted program lift has a dashed continuation that matches the program forecast; the goals card and the forecast table are on History. | M11 | Implemented |
| GOAL-09 | The Goals screen **shall** show the personal records card (HIS-04), as Today does. | S | U20 | With a PR logged, Goals lists it with its value and links to its session. | M18 | Verified |

## 15. Cardio, body weight and trends

Added in 0.17 (U13). Distances are in miles, matching GEN-07's US units; body weight is in lb.

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| CAR-01 | The app **shall** track runs and walks by **distance (mi) and time**, and show the pace. The library **shall** include Run, Treadmill Run, Walk, Treadmill Walk and Hike under a Cardio group, and a custom exercise can be tracked the same way. | M | U13 | Logging 3.1 mi in 27:00 saves both values and shows 8:43 /mi. | M13 | Implemented |
| CAR-02 | A run **shall** go in a program like any other exercise: sets (one run, or intervals), a **distance or time target**, and a progression rule: **add distance** or **add time** each session, with an optional cap, or manual. Where a run stands can be set like any lift (PROG-09). | M | U13 | Run 2 mi, +0.25 mi a session, cap 3 mi: after a 2 mi run the next target is 2.25 mi, and it stops at 3 mi. | M13 | Implemented |
| CAR-03 | The app **shall** estimate the calories of each run or walk with the ACSM walking and running equations (from speed, grade and body weight; 5 kcal per litre of oxygen), and show them on the set, the session summary, the session detail and Today. | M | U13 | 180 lb, 3 mi in 30:00 on the flat, gross: about 437 kcal. | M13 | Implemented |
| CAR-04 | Settings › Calories (formerly Cardio) **shall** hold the calorie parameters: the body weight used (the latest logged body weight, or a fixed weight), **gross** or **net** (above resting) calories, the treadmill incline %, the outdoor grade %, and an adjustment % to match a watch. | M | U13 | Each value survives a restart; switching to net gives about 394 kcal for the CAR-03 run, and +10 % gives about 481 kcal gross. | M13 | Implemented |
| BW-01 | The user **shall** log body weight by hand (lb, with a date), and delete an entry. | M | U13 | An entry of 182.4 lb today is listed and survives a restart; deleting it removes it. | M13 | Implemented |
| BW-02 | Body weight **may** come from a Home Assistant sensor, chosen in Settings › Body weight from the sensors that report a weight (or typed as an entity id). Readings in kg **shall** be converted to lb. The app **shall** read the sensor every 15 minutes and on demand, import the recorder's history when the sensor is chosen, and skip readings already stored. Manual logging **shall** keep working with or without a sensor, and with the HA API down the app **shall** work as before. | M | U13 | With `sensor.scale_weight` at 82.5 kg, "Sync now" stores 181.9 lb once; a second sync adds nothing. With the API down, Settings shows the error and logging still works. | M13 | Implemented |
| TRD-01 | The app **shall** show trends over a chosen period: 1 week, 4 weeks, 3 months, 6 months, 1 year or all time. Body weight: the chart with a 7-day average, the change, the rate per week, low and high. Training: workouts, volume, distance, time and calories, by week (or by month for 6 months and longer). | M | U13 | On the Body weight page each period redraws the chart and the numbers; a 4-week weight loss of 4 lb shows −4 lb, −1 lb/wk. | M13 | Implemented |
| TOD-01 | Today's stats **shall** cover a configurable period: this week, the last 7 days, 4 weeks, 3 months, 6 months, 1 year, all time, or since a chosen start date. The choice **shall** sit behind a menu button so the screen stays clean, and **shall** persist. | M | U13 | Choosing "Since" Nov 1 shows the workouts, volume, miles and calories since Nov 1, and the choice is kept after a reload. | M13 | Implemented |
| TOD-02 | Today's period stats (TOD-01) **shall** be one **Totals** card, apart from the week strip: the period menu, workouts, volume, time, distance, calories and body weight, and the chart of a main lift, which follows the same period. | M | U20 | Choosing "Last 3 months" in the Totals card changes its numbers and the chart inside it; the This week card has only the week. | M18 | Verified |
| TOD-03 | Settings › Today **shall** let the user hide any of Today's cards (This week, Totals, Food today, Goals, Recent sessions, Personal records) and move each up or down. The workout card stays first. On a phone the cards **shall** follow that order; on a wide screen they fill two columns in that order. The choice **shall** persist. | M | U20 | Hiding Food today and moving Personal records to the top shows Today without the food card and with records first after the workout, after a reload too. | M18 | Verified |
| TRD-02 | Body & trends **shall** be reachable from the sidebar and the phone tab bar. | M | U14 | The phone tab bar shows a Body entry that opens Body & trends, and all its entries fit a 360 px wide screen. | M14 | Implemented |
| BW-03 | Settings › Body weight **shall** import a sensor's past readings on demand, back to a chosen date: every recorded state change, and for days the recorder no longer holds, the daily mean from Home Assistant's long-term statistics (skipping days where the value did not change, as the scale was not used). Readings already stored or deleted in the app **shall** be skipped. | M | U15 | With history for 3 days and statistics for 30 days, "Import" adds one reading per weigh-in day, says how many it added, and a second import adds none. | M15 | Implemented |
| BW-04 | Settings › Body weight **shall** hold body stats: sex (for the formula), height (ft and in) and birth date. From them and the current body weight (the latest logged reading, or the fixed weight when Settings › Calories uses one) the app **shall** work out the basal metabolic rate (BMR) with the Mifflin-St Jeor equation, and show it there with the weight and age used. | M | U19 | Male, 180 lb, 5 ft 10 in, 40 years: 1,733 kcal a day; female with the same stats: 1,567. With no height, Settings says what is missing. | M17 | Verified |
| CAR-05 | Calories **shall** be calculated by a method chosen in Settings › Calories: **ACSM equations** (CAR-03) or **per mile**, a fixed number of kcal per mile run (default 100) and per mile walked (default 80). The ACSM method's constants **shall** be settable: the walking and running speed limits (3.7 and 5 mph), kcal per litre of oxygen (5), and a grade for hikes. | M | U15 | Per mile: a 3 mi run is 300 kcal and a 2 mi walk 160 kcal. ACSM with a 4.5 mph running limit treats a 4.6 mph walk as a run. | M15 | Implemented |
| CAR-06 | Strength sessions **shall** count toward calories burned at a settable MET (default 5; 0 leaves them out), over the session's time less any run time. | M | U15 | 180 lb, a 60-minute strength session at MET 5: about 408 kcal gross. | M15 | Implemented |

---

## 16. Food and calories

Added in 0.19 (U15). Food is logged by hand; there is no food database.

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| NUT-01 | A **Food** screen **shall** log what was eaten: a name (optional), kcal, and protein, carbs and fat in grams (optional). With kcal left blank it **shall** be worked out from the macros (4/4/9 kcal per g). Entries are listed by day and can be edited and deleted. | M | U15 | Adding "Chicken bowl" with 40 g protein, 50 g carbs, 15 g fat and no kcal stores 495 kcal; it is listed under today and can be changed or deleted. | M15 | Implemented |
| NUT-02 | The Food screen **shall** show each day's totals against optional daily targets for kcal, protein, carbs and fat, with a 7-day view of kcal eaten. Each macro target **shall** be set either in grams or as a % of the kcal target (4 kcal per g of protein and carbs, 9 per g of fat). | M | U15, U20 | With a 2,400 kcal target and 1,800 kcal logged, the day shows 600 kcal left. A 30 % protein target with a 2,400 kcal target is 180 g. | M15 | Verified |
| NUT-03 | Today **shall** have a quick add for food: kcal with an optional name in one step, and one tap to repeat a recent food. Its food card **shall** lead with the gross kcal eaten over the net calories allowed (the kcal target plus the calories burned, CAR-03…06), and show the net (eaten less burned) and the calories burned. With a kcal target the bar **shall** show everything eaten, with the net part in a different color from the part burned off, against what can be eaten today with exercise (the target plus the calories burned), and say how much is left or over. It **shall** link to the Food screen for macros. | M | U15, U18, U20 | Typing 350 and Add logs 350 kcal for today without leaving Today; tapping a recent "Protein shake" logs it again. With a 2,400 kcal target, 1,850 eaten and 450 burned, the card shows 1,850 / 2,850, 1,400 net and 1,000 left, and the bar's net and burned-off parts differ in color. | M15 | Verified |
| NUT-04 | Today's totals for the chosen period (TOD-01) **shall** show calories burned (runs, walks and strength, CAR-03…06) and calories eaten. | M | U15 | With a 400 kcal run, a 300 kcal strength session and 2,000 kcal eaten in the period, the totals show 700 burned and 2,000 eaten. | M15 | Implemented |
| NUT-05 | The Food screen **shall** be reachable from the sidebar, the phone tab bar and Today. | M | U15, U21 | The sidebar and the phone tab bar have a Food entry; Today's food card links to it. All the tab bar's entries fit a 360 px wide screen (TRD-02). | M19 | Verified |
| NUT-06 | The Food screen **shall** show the chosen day the way Today does (NUT-03): the gross kcal eaten over the net calories allowed, with the net and burned, and with a kcal target the bar of all that was eaten, its net part in a different color from the part burned off, against the target plus burned, and what is left or over. Its 7-day view **shall** stack each day's net and burned-off parts, with the target as a line, and give the average net. | M | U19, U20 | On a day with 1,850 kcal eaten, 450 burned and a 2,400 target, the Food screen shows 1,850 / 2,850, 1,400 net and 1,000 left; the day's bar in the 7-day view has a 1,400 net part and a 450 burned-off part. | M17 | Verified |
| NUT-07 | Today's food card and the Food screen **shall** show the BMR (BW-04) as a baseline, apart from the kcal target: its value, and a marker at the BMR on the calorie bar (where the net part can be compared with it) and in the 7-day view. Without body stats they **shall** link to Settings to add them. The target and the left/over figures are unchanged by it. | M | U19 | With a 1,733 kcal BMR and a 2,400 target, both show "BMR 1,733" with a marker at 1,733 on the bar, and "left" is still worked out from the target. | M17 | Verified |
| NUT-08 | Each food entry **shall** have a number of servings, 1 unless set: its kcal and macros are per serving and the day counts them times the servings. The servings **shall** be adjustable after the entry is added: by half a serving with − and + on the entry in the day's list, or to any amount from 0.1 to 50 in the entry's editor. Repeating a recent food repeats its servings. | M | U21 | "Oats" added at 150 kcal and 5 g protein, then + tapped twice, is 2 servings: the day counts 300 kcal and 10 g protein. Setting 1.5 in its editor counts 225 kcal and 7.5 g. | M19 | Verified |
| NUT-09 | Food on earlier days **shall** be adjustable as today's is: the Food screen opens any earlier day, a day at a time or from a date picker, and on that day entries can be added, and edited (name, servings, kcal, macros, date and time) or deleted. An entry's editor **shall** open in place on the entry, so it is in view on a phone. | M | U21 | Picking Dec 1 shows Dec 1; adding 400 kcal there, and changing an entry's servings, change Dec 1's totals and its 7-day bar. Moving an entry's date to Dec 2 moves its kcal to Dec 2. | M19 | Verified |
| NUT-10 | The Food screen **shall** copy the day before the one shown onto it in one tap (**Copy yesterday** on today; **Copy** and that day's date on an earlier day), when that day has food. Each entry is copied with its name, kcal, macros and servings, at the same time of day. Straight after copying, **Undo** **shall** remove the copies. | M | U23 | With 3 entries (1,850 kcal) yesterday, one tap adds the same 3 entries at the same times today and today counts 1,850 kcal more; Undo removes those 3 and leaves today's own entries. | M21 | Verified |
| NUT-11 | The app **shall** keep a library of foods, **My foods**: each with a name, an optional serving size (such as "1 cup"), kcal and optional macros per serving, and labels (NUT-13). A My foods screen, opened from the Food screen, **shall** add, edit and delete them; names are unique, case ignored. A named food added on the Food screen **shall** be saved to My foods unless the user unticks it, or linked to the saved food of that name. Food logged before this is added to My foods once, each name with its latest values. Editing or deleting a saved food **shall not** change food already logged; deleting one that a recipe uses **shall** be refused, naming the recipes. | M | U24 | Adding "Greek yogurt" at 150 kcal and 15 g protein lists it in My foods; editing it to 160 kcal leaves the 150 kcal already logged; deleting "Oats" while "Overnight oats" uses it is refused. | M22 | Verified |
| NUT-12 | A **recipe** **shall** group saved foods, each with a number of servings, and say how many servings it makes (1 unless set). Its kcal and macros per serving **shall** be the sum of its foods' over the servings it makes, following later changes to those foods. A recipe **shall** be logged like a food (with servings, NUT-08), the entry keeping its values at that time. Recipes are added, edited and deleted on the My foods screen, and **shall** be duplicated in one tap: a copy named "… (copy)" with the same foods, servings and labels. | M | U24 | "Overnight oats" of 1 serving of Oats (300 kcal, 10 g protein) and 2 of Milk (100 kcal, 8 g), making 2 servings, is 250 kcal and 13 g protein a serving; logging 1 serving counts 250 kcal; Duplicate gives "Overnight oats (copy)" with the same 2 foods. | M22 | Verified |
| NUT-13 | Foods and recipes **shall** carry **labels**, free text such as Breakfast or High protein, shown as badges wherever they are listed. Their lists on the My foods screen **shall** be filtered by labels (those with every label chosen) and by name, and sorted by name, kcal, protein, carbs, fat, labels or last used. | M | U24 | With 2 foods labelled Breakfast, choosing Breakfast lists only those 2; sorting by protein puts the most protein first. | M22 | Verified |
| NUT-14 | On the Food screen a table of My foods and recipes **shall** replace the recent-food buttons. It **shall** scroll within the page on a desktop and a phone, be sorted and filtered as in NUT-13 and by kind (foods or recipes), and be sorted by **last used** unless the user picks another order. One tap **shall** log a serving of a row on the day shown; tapping its name **shall** fill the add form with it, to change before adding. | M | U24 | The food logged most recently is first; choosing the Lunch label shows only those labelled Lunch; + on "Overnight oats" logs 250 kcal on the day shown; at 390 px the table scrolls sideways and down while the page does not scroll sideways. | M22 | Verified |
| NUT-15 | The My foods screen **shall** have an **Ask AI** box (Anthropic's Claude, HA-18). A question (such as "nutrition in a rib eye") or a link (a recipe page, TikTok or Instagram) **shall** return a draft food or recipe with its serving, kcal, macros and labels, filled into the editor to check and change before anything is saved, with a short note saying what it found, what it assumed, and where it looked. Claude **may** search the web and read the link. With no key the box **shall** say where to add one; a failed request **shall** say why (key refused, rate limit, service down, no answer) and save nothing. | M | U26 | "nutrition in a rib eye" fills the food editor with a rib eye serving and its kcal and macros, and a note; Save adds it. With no key, the box says to add one in the app's Configuration tab. | M24 | Implemented |
| NUT-16 | A recipe draft from Ask AI **shall** list its foods, each with servings and kcal. A food already in My foods **shall** be matched and suggested from there (by name or Claude's match), switchable to a new food; the others **shall** be added to My foods, each with the labels Claude gives it (NUT-13), when the recipe is created. Creating it **shall** open the recipe (NUT-12) to adjust. | M | U26, U27 | A recipe link with oats, milk and blueberries, with Milk in My foods, shows Milk "from My foods" and oats and blueberries "new"; Create adds the 2 new foods, with their labels (such as Grain, Fruit), and the recipe of all 3. | M24 | Implemented |

## 17. Import

Added in 0.21 (U16). Imports add to what is stored; they never change or delete it.

| ID | Requirement | Pri | Src | Acceptance criteria | MS | Status |
|---|---|---|---|---|---|---|
| IMP-01 | Settings › Data & export **shall** import a CSV file of **body weight**, **food** or **workouts**. Columns are found by their header name, case and punctuation ignored, in any order, with the names other apps commonly use; unknown columns are ignored. Commas, semicolons or tabs separate values. Dates are ISO (2026-12-08) or month-first (12/8/2026), or day-first by an option; weights with no unit are lb, or kg by an option, and kg is converted to lb. Before anything is saved, a preview **shall** show the columns read, how many items will be added, how many are skipped as already stored, and each row that can't be read with its line number and why. | M | U16 | A file with a bad date on line 5 previews "1 row can't be read: line 5 …" and adds the rest only after Import is pressed. | M16 | Verified |
| IMP-02 | A **weight** file has a date (with an optional time) and a weight. Rows on days that already had a reading before the import (deleted sensor readings included) **shall** be skipped. | M | U16 | Importing date,weight (kg) with 2 rows adds 2 readings in lb; importing the file again adds none. | M16 | Verified |
| IMP-03 | A **food** file has a date (optional time), and per row an optional name, kcal, and optional protein, carbs and fat in g; kcal left blank is worked out from the macros (NUT-01). An optional servings column divides the row's kcal and macros into servings (NUT-08). A row matching a stored entry on the same day (name, and total kcal and macros) **shall** be skipped, once per stored entry. | M | U16, U21 | Importing 3 food rows adds 3 entries to their days; importing the file again adds none. | M16 | Verified |
| IMP-04 | A **workouts** file has one row per set: date (and time), workout, exercise, and the set's lb, reps, seconds and/or miles, with optional set number, kind (warm-up, AMRAP), done, targets and session duration. This is the HIS-05 export's format, so an export imports back. Rows **shall** group into completed sessions by start time and workout; exercises match the library by name, and others **shall** be created as custom exercises, listed in the preview. Without a duration, a session's length is estimated (timed sets plus 2 minutes a set). A session already stored (same start minute and name) **shall** be skipped. Imported sessions count in history, records, trends and calories, but **shall not** change any program's progression or fire Home Assistant events. | M | U16 | Exporting sets.csv and importing it into an empty install recreates the sessions with the same sets and volume; importing it again adds none. | M16 | Verified |
| IMP-05 | Settings › Data & export **should** export body weight and food as CSV in the format IMP-02 and IMP-03 read (food with each entry's total kcal and macros and its servings), and the sets export (HIS-05) **should** include miles and the session duration. | S | D | Each export imports back without errors. | M16 | Verified |
| IMP-06 | For a workouts import the user **shall** choose what happens to a workout already stored (same start minute and name, as IMP-04): **skip** it (the default) or **replace** it. Replacing deletes the stored session and its sets and stores the imported one in its place, keeping the stored session's program and workout day; no program's progression is changed. The preview **shall** say how many stored workouts will be replaced, and the Import button **shall** say so too. | M | U17 | With a stored 5 × 225 lb session and a file giving the same session at 230 lb, Skip adds nothing; Replace leaves one session, at 230 lb, still linked to its program, and the program's next targets are unchanged. | M16 | Verified |

---

## Decisions log

| # | Decision | Status | Date |
|---|---|---|---|
| D-01 | Hosting: Home Assistant app via ingress | Decided (U2) | 2026-12-05 |
| D-02 | Units: lb only | Decided (U2) | 2026-12-05 |
| D-03 | Single user | Decided (U2) | 2026-12-05 |
| D-04 | Dark only, with user-selectable accent color | Decided (U2) | 2026-12-05 |
| D-05 | UI: Blazor Web App, Interactive Server. Verified feasible through ingress (PROPOSAL §4.0). | Decided (U4) | 2026-12-05 |
| D-06 | Image: HA base (pinned Alpine) plus a self-contained .NET publish, multi-arch, on GHCR | Decided (U4) | 2026-12-05 |
| D-07 | Data: EF Core + SQLite at `/data/discipline.db` | Decided (U4) | 2026-12-05 |
| D-08 | Hardware: Raspberry Pi, so `aarch64` is the primary test target | Decided (U4) | 2026-12-05 |
| D-09 | Repository is public and is also the HA app repository (option a) | Decided (U4) | 2026-12-05 |
| D-10 | HA integration in v1, using the REST states/events API (no MQTT dependency) | Decided (U4) | 2026-12-05 |
| D-11 | Default accent: Volt (#C8FF3D) | Decided (U4) | 2026-12-05 |

## Open items

None. O-01…O-06 were closed by U4 (see D-08…D-11).

## Milestone traceability

| MS | Scope | Requirements that must be Verified to close |
|---|---|---|
| M0 | HA packaging spike + shell | GEN-01, -02, -06, -08 · HA-01…08, -10 (rating), -11, -12, -13 · NF-05 |
| M1 | Exercise library | EX-01…04 · GEN-07 |
| M2 | Programs + builder | WD-01…03 · PRG-01, -02 |
| M3 | Active workout | GEN-04 · LOG-01…05 · HA-14 · NF-02 |
| M4 | Progression | PROG-01, -02, -04…07 |
| M5 | History | HIS-01, -02 · HA-09 |
| M6 | Settings, theming, polish | TH-01, -03 |
| M7 | HA integration | INT-01…03 |
| M8 | Equipment and plate math | EQ-01…03, -05, -06 |
| M9 | Week schedule | WD-07 · GEN-10 |
| M10 | Goals and forecast | GOAL-01…07 |
| M11 | Back navigation; forecast on History | GEN-11 · WD-08 · GOAL-08 |
| M12 | Reps and time progression; set start weights | PROG-08, -09 |
| M13 | Cardio, body weight, trends, Today period | CAR-01…04 · BW-01, -02 · TRD-01 · TOD-01 |
| M14 | Two-week schedules; Body in the tab bar | WD-09 · TRD-02 |
| M15 | Food and calories; sensor history import | NUT-01…05 · CAR-05, -06 · BW-03 |
| M16 | CSV import | IMP-01…04, -06 |
| M17 | Net calories on the Food screen; BMR | NUT-06, -07 · BW-04 |
| M18 | Today layout; macro targets by %; records on Goals | TOD-02, -03 · GOAL-09 |
| M19 | Food servings; earlier days; Food in the tab bar | NUT-05 · NUT-08 · NUT-09 · IMP-03 · IMP-05 |
| M20 | Running records | HIS-06 |
| M21 | Copy yesterday's food | NUT-10 |
| M22 | My foods, recipes and labels | NUT-11 · NUT-12 · NUT-13 · NUT-14 |
| M23 | Setting the workout clock | LOG-09 |
| M24 | Ask AI for foods and recipes | NUT-15 · NUT-16 · HA-18 |
| M25 | How an exercise felt, in progression | LOG-10 · PROG-10 |

## Change log

| Ver | Date | Change |
|---|---|---|
| 0.1 | 2026-12-05 | First draft, from U1–U3 and the design review of the official HA docs (PROPOSAL §7). |
| 0.2 | 2026-12-05 | U4: all requirements Agreed. PRG-02 raised to Must with ≥ 14 programs. INT-* made Must. INT-01 publishes rest *end time* instead of a per-second countdown. Decisions D-08…D-11 recorded. |
| 0.3 | 2026-12-05 | v1.0 implementation. Statuses moved to Implemented / Verified; no scope change. Evidence: `Discipline.Core.Tests` (50) and `Discipline.Web.Tests` (46: ingress base path and allowlist, seed coverage, every program through two full rotations, backup hook, exports); musl x64 image run behind a simulated ingress proxy (Blazor over WebSockets, start → log → reload-resume → finish, data kept across a restart, 83 MB idle); `linux-musl-arm64` publish. Items that need a real Home Assistant (install, store page, sensors, backup restore, rating) stay Implemented until checked there. |
| 0.4 | 2026-12-05 | U5 (first use on a real HA install): with the HA integration on, the bridge and the page planned the same workout at once; planning created progression rows, two inserts collided, and the session silently stopped responding. Added NF-06 (concurrency, visible recoverable errors), GEN-09 (back button), GEN-10 (weekday labels). Fixed in 1.0.1. |
| 0.5 | 2026-12-05 | U6: added §13 Equipment and plate math (EQ-01…06) and milestone M8. PROG-05 and LOG-06 now round and break down against the equipment owned (EQ-05). |
| 0.6 | 2026-12-05 | v1.1.0 implements EQ-01…06; all Verified, no scope change. Evidence: `Discipline.Core.Tests` (EQ-02, -03, -05 acceptance examples, plate counts, kettlebells, landmine) and `Discipline.Web.Tests` `EquipmentTests` (inventory survives a restart, 1.0 settings carry over, rounding through settings, the "My equipment" filter, the calculator page). Browser run on desktop and phone: plate counts, accessories, kettlebells and handles saved and kept after a reload; calculator exact and nearest loads; filter hides Pull-up with no pull-up bar; calculator opened from Exercises, Settings and the workout plate row. |
| 0.7 | 2026-12-05 | U7 (real HA install, 1.1.0): "Use this program" and the Exercises filters still don't respond. Not reproducible through the two-hop ingress replica, now also with the Supervisor's Home Assistant API answering. 1.1.1 adds diagnostics under NF-02: a visible notice when the live connection fails to start, browser error reports in the app log, and connection logging. No scope change. 1.1.2: timestamped single-line log, each change logged, browser console errors (failed render batches) reported, screen refresh failures logged instead of swallowed. |
| 0.8 | 2026-12-05 | Root cause of U5/U7 found with the 1.1.2 log: in the Home Assistant iOS app (WKWebView) `blazor.web.js` never ran (no error; the page was ready 1 ms after app.js), so nothing interactive worked while links did. 1.1.3 (NF-02): if Blazor is missing at DOMContentLoaded, fetch the script fresh (`cache: no-store`) and run it inline; capture-phase load-error reporting; import map removed. Verified by forcing the first script load to fail in Chromium; awaiting confirmation on iOS. No scope change. |
| 0.9 | 2026-12-05 | Corrects 0.8. The 1.1.3 log showed `_framework/blazor.web.js` answering 404 (fresh fetch included), and a CI smoke test of the published 1.1.3 images (both arches) found no `wwwroot/_framework` at all. Cause: the Dockerfile restored from the `.csproj` files alone, and the SDK adds the package carrying the Blazor script only when it sees `.razor` files, so every published image since 1.0.0 shipped without it; local and replica builds restored with the full source and were unaffected. 1.1.4 (NF-02, HA-03): restore after copying the source, fail the image build if the script is missing, and smoke-test each published image (page, its Blazor script) in CI. No scope change. |
| 0.10 | 2026-12-05 | U8: confirmed on the real install (HA iOS app, 1.1.4): "Use this program" and the Exercises filters respond. Closes U5/U7. No scope change. |
| 0.11 | 2026-12-07 | U9: added WD-07 (Rotation or Fixed days schedule, chosen on the program page, built-ins included) replacing the builder-only training-day strip; GEN-10 acceptance now also asks for the date inside each box of Today's week strip. Milestone M9. |
| 0.12 | 2026-12-07 | v1.2.0 implements WD-07 (Verified) and the GEN-10 week boxes. Evidence: `Discipline.Web.Tests` `ScheduleTests` (rotation toggles and labels, Fixed days today and the next weekday after finishing, mode switches carry the training days, copies keep and deleting a workout frees its weekdays, built-ins accept a schedule and the page renders it). Browser run on desktop and phone: both modes on the program page and in the builder, Today follows Fixed days, week boxes show weekday, date and status. No scope change. |
| 0.13 | 2026-12-07 | U10: added §14 Goals and forecast (GOAL-01…07) and milestone M10. Goals are Sets × reps, estimated 1RM, reps or hold time on one exercise, tied to the active program; forecasts simulate the program's rules and schedule, plus the recent trend. |
| 0.14 | 2026-12-07 | v1.3.0: GOAL-01…07 Implemented. Progress shows the best so far as a share of the target, with the part gained since the goal was set; the program forecast puts its columns (next, 4 weeks, 8 weeks, program end) in date order. |
| 0.15 | 2026-12-08 | U11: added GEN-11 (back returns to where you came from), WD-08 (a custom exercise created from the builder is added to the workout being edited) and GOAL-08 (History shows the goals and the forecast); milestone M11. Implemented in v1.4.0. |
| 0.16 | 2026-12-08 | U12: added PROG-08 (linear progression by reps alone at the same weight, or by time alone, with an optional cap) and PROG-09 (set a lift's start or current weight on any program, built-in included); milestone M12. Implemented in v1.5.0; a copy of a program starts each lift where it stands in the original. |
| 0.17 | 2026-12-08 | U13: added §15, cardio (CAR-01…04: distance and time, runs in programs, calorie estimate and its Settings parameters), body weight (BW-01 manual log, BW-02 from an HA sensor), trends over periods (TRD-01) and Today's period menu (TOD-01); milestone M13. Implemented in v1.6.0; a reading deleted in the app stays deleted when the sensor syncs again, and Body & trends is in the sidebar. |
| 0.18 | 2026-12-08 | U14: added WD-09 (a 1- or 2-week schedule cycle in Rotation and Fixed days, with the current week settable) and TRD-02 (Body & trends in the phone tab bar); milestone M14. Implemented in v1.7.0: going to 2 weeks copies Week 1 into Week 2 and makes the current week Week 1; Days a week on a program is its busier week. |
| 0.19 | 2026-12-08 | U15: added §16 Food and calories (NUT-01…05: food log with macros and targets, quick add and calories burned/eaten on Today), CAR-05 (calorie method: ACSM with settable constants, or per mile), CAR-06 (strength sessions by MET) and BW-03 (import a sensor's history, with long-term statistics); nutrition moved out of §12. Milestone M15. Implemented in v1.8.0. A weigh-in day's value comes from the held day after it where there is one, as that day's mean mixes the old and new readings; Settings › Cardio is now Settings › Calories. |
| 0.20 | 2026-12-08 | Fix in v1.8.1 for BW-02 and BW-03: history requests now give Home Assistant an end time (without one it returns only the first day), so past readings import. Statistics for a mass sensor are requested in lb, and the import line says how many recorded readings and days of long-term statistics Home Assistant had. No requirement changes. |
| 0.21 | 2026-12-08 | U16: added §17 Import (IMP-01…05: CSV import of body weight, food and workouts with a preview, and CSV exports of weight and food); milestone M16. Implemented and Verified in v1.9.0 (`CsvImportTests`, `ImportTests`, and a browser run of the preview and import on desktop and phone). Zeros in columns a set does not use count as blank, as other apps write them; a set not done may have only its target. Also moved the 0.20 row, which 1.8.1 put in the header table. |
| 0.22 | 2026-12-08 | U17: added IMP-06 (a workouts import can replace workouts already stored instead of skipping them). Implemented and Verified in v1.9.1 (`ImportTests`, and a browser run of skip then replace). Also fixed: choosing the same file again after an import did nothing. |
| 0.23 | 2026-12-08 | U18: NUT-03 changed. Today's food card leads with net calories (eaten less burned); with a target, the bar shows all that was eaten, the net part in a different color from the part burned off, against the target plus calories burned, with what is left or over. Implemented and Verified in v1.9.2 (`CalorieBalanceTests`, `FoodTests`, and a browser check with the Volt and Ice accents): the net part is in the accent, the part burned off hatched grey so it stands apart from any accent, and the part over what the day allows in amber. |
| 0.24 | 2026-12-09 | U19: added NUT-06 (net calories on the Food screen, as on Today), BW-04 (body stats and BMR by Mifflin-St Jeor) and NUT-07 (BMR shown as a baseline on Today and the Food screen, apart from the target); milestone M17. Implemented and Verified in v1.10.0 (`BmrTests`, `FoodTests`, and a browser run entering body stats in Settings and checking Today and the Food screen on desktop and phone). The BMR shows as a tick on the calorie bar and a solid line in the 7-day view, with the target dashed; Today's card and the Food screen share one calorie bar. Also: a Body weight test that looked for "250" anywhere in the page failed now and then when Blazor's encrypted state happened to contain it; it now looks for the shown text. |
| 0.25 | 2026-12-09 | U20: NUT-03 and NUT-06 changed to lead with gross kcal eaten over net calories allowed (target plus burned); NUT-02 adds macro targets as a % of the kcal target; added TOD-02 (one Totals card holding the period stats and the lift chart), TOD-03 (Today's cards hidden and reordered in Settings) and GOAL-09 (records on Goals); milestone M18. The calories box on the Food screen loses its cut-off kcal unit (NUT-01, no requirement change). |
| 0.26 | 2026-12-09 | U20 Implemented and Verified in v1.11.0: NUT-02, NUT-03, NUT-06, TOD-02, TOD-03 and GOAL-09 (`TodayLayoutTests` and `MacroTargetTests` in Core and Web, `FoodTests`, and a browser run on desktop and phone: period change in the Totals card, protein switched to % on the Food screen, records moved to the top and Recent sessions hidden in Settings › Today). Settings › Home Assistant takes the wifi icon, since Settings › Today uses the home icon of the Today tab. |
| 0.27 | 2026-12-12 | U21: added NUT-08 (servings per food entry, adjustable after adding) and NUT-09 (earlier days' food added, edited and deleted as today's, with a date picker and the editor opening in place on the entry); NUT-05 adds the phone tab bar; IMP-03 and IMP-05 add a servings column to food CSV files; milestone M19. |
| 0.28 | 2026-12-12 | U21 Implemented and Verified in v1.12.0: NUT-05, NUT-08 and NUT-09 (`FoodServingsTests`, `ServingTests`, `CsvImportTests`, and a browser run on desktop and phone: Food from the tab bar, − and + on an entry, 1.5 servings saved in its editor, an earlier day picked and food added there). IMP-03 and IMP-05 stay Verified with the servings column. Storage: a food entry's kcal and macros are now per serving, with a Servings column (existing entries migrate as 1 serving, so their totals are unchanged). The tab bar's labels are 10 px (9 px at 360 px or less) so its eight entries fit. |
| 0.29 | 2026-12-13 | U22: added HIS-06 (running records: fastest mile, 5K, 10K, half marathon and marathon, from each run at its average pace); milestone M20. |
| 0.30 | 2026-12-13 | U22 Implemented and Verified in v1.13.0: HIS-06 (`RunRecordsTests` in Core and Web, and a browser run importing four runs as a workouts CSV and checking the Running records card on History and Goals on desktop and phone). |
| 0.31 | 2026-12-16 | U23: added NUT-10 (copy the previous day's food onto the day shown, with Undo); milestone M21. |
| 0.32 | 2026-12-16 | U23 Implemented and Verified in v1.14.0: NUT-10 (`CopyDayTests`, and a browser run on a phone: Copy yesterday added 6 entries, 2,310 kcal, and Undo removed them). |
| 0.33 | 2026-12-17 | U24: added NUT-11 (My foods), NUT-12 (recipes), NUT-13 (labels, filtering and sorting) and NUT-14 (the Food screen's table of foods and recipes, by last used, replacing the recent-food buttons); milestone M22. The request was cut off at its last word; the rest is to be confirmed. |
| 0.34 | 2026-12-17 | U24 Implemented and Verified in v1.15.0: NUT-11, NUT-12, NUT-13 and NUT-14 (`FoodLibraryTests` in Core and Web, and a browser run on desktop and phone: filtering by Breakfast and sorting by protein, + on a recipe, filling the form from a row, a new food with labels, a refused delete, editing and duplicating a recipe, and the table scrolling sideways at 390 px with the page not). Storage: SavedFoods, Recipes and RecipeItems tables, and food entries link to the saved food or recipe they came from; existing named entries were added to My foods on the first start. Duplicate is unavailable while a recipe has unsaved changes, so it always copies the saved recipe. |
| 0.35 | 2026-12-17 | U25: added LOG-09 (set the workout clock by hand, or to the session's run time; set a finished session's duration); milestone M23. |
| 0.36 | 2026-12-17 | U25 Implemented and Verified in v1.16.0: LOG-09 (`WorkoutClockTests`, `ClockParseTests`, and a browser run on a phone: a quick workout with a 3.1 mi run of 28:30 logged at 0:04 offered "Set the clock to 28:30", one tap read 28:31, and typing 35 read 35:01). |
| 0.37 | 2026-12-22 | U26: added NUT-15 (Ask AI drafts a food or recipe from a question or a link, with a short note), NUT-16 (recipe drafts match My foods and add the rest) and HA-18 (the Anthropic key and model as app options); milestone M24. |
| 0.38 | 2026-12-22 | U26 Implemented in v1.17.0: NUT-15, NUT-16 and HA-18 (`AskAiTests`, `ClaudeFoodAiTests` against a local stand-in for the Anthropic API, `AiDraftTests`, and a browser run with canned answers: a food draft saved, a recipe draft with Milk matched from My foods and its new foods added). Not yet Verified: no request has gone to the real API, which needs a real key. Claude Opus 5.6 by default (structured output with web search and web fetch, medium effort, server-side refusal fallback); the C# SDK sends the key as a Bearer token, as its own tests expect. |
| 0.39 | 2026-12-22 | U27: NUT-16 adds labels on the foods a recipe draft adds to My foods. Implemented in v1.17.1 (`AiDraftTests`, `AskAiTests`, `ClaudeFoodAiTests`, and a browser run with canned answers); NUT-16 stays Implemented until checked against the real API. |
| 0.40 | 2026-12-25 | U28: added LOG-10 (rate how each exercise felt: Easy, Great, Good, Okay, Grind, Off, Bad form, Pain) and PROG-10 (the rating holds progress or counts as a miss toward the deload, set per rating in Settings); milestone M25. Verified in v1.18.0 (`FeelProgressionTests`, `FeelTests`, and a browser run on phone and desktop). |
