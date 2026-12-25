# Changelog

## 1.18.0

- **How did it feel?** Once you log a working set, the workout screen asks how the exercise felt: Easy, Great, Good, Okay, Grind, Off, Bad form or Pain. Tap again to clear it. The rating shows on the summary and in History.
- **Ratings steer progression.** On program lifts, Off holds the next target. Bad form and Pain count as a miss even when every set was done, so three in a row (or the lift's own setting) deload. The summary's reason says why, e.g. "Pain: miss 1 of 3. Same target".
- **Settings › Progression** sets what each rating does: Progress, Hold or Miss.

## 1.17.1

- **Labels on foods from an Ask AI recipe.** When a recipe draft adds foods to My foods, each one now gets its own labels too (such as Grain, Fruit or Dairy), reusing your labels where they fit. The draft shows them under each food. Foods you already have keep their labels as they are.

## 1.17.0

- **Ask AI** on My foods looks up foods and recipes with Anthropic's Claude. Ask "nutrition in a rib eye", or paste a recipe page, TikTok or Instagram link. Claude can search the web and read the link, then fills everything in for you to check, with a short note such as what it found and what it assumed. Nothing is saved until you press Save.
- **Recipes from Ask AI** list each food with its servings and calories. Foods you already have are marked "From My foods" (switch one to a new food if Claude's match is wrong), and the rest are added to My foods when you press **Create recipe**, which opens the recipe to fine-tune.
- **Set it up:** add an Anthropic API key on Discipline's **Configuration** tab in Home Assistant, and pick the Claude model there (Opus 5.6 by default; Sonnet or Haiku cost less). Questions are billed to your Anthropic account. Without a key, Ask AI says where to add one.

## 1.16.0

- **Set the workout clock.** Tap the clock at the top of a workout to set it: type a time (45 for minutes, 28:30, or 1:05:00), or tap **Set to the run time**. The clock counts on from the time you set.
- **Started the workout after your run?** When the runs you've logged add up to more than the clock, the workout screen offers **Set the clock to 28:30** (your run time). Tap it, or × to keep the clock as it is.
- **A finished session's duration** can be set on its page in History (the pencil by the duration), for when you forgot to finish on time. Its calories, time totals and History follow.

## 1.15.0

- **My foods.** A new screen (Food › **My foods & recipes**) keeps the foods you log: a name, a serving size such as "1 cup", calories and macros per serving, and labels. Add, edit and delete them there. Foods you type in on the Food screen are saved to it automatically (untick **Save to My foods** to skip one), and the foods you've already logged were added once, each with its latest values. Editing a saved food doesn't change food you've already logged.
- **Recipes.** A recipe is a set of your foods, each with its servings, and the number of servings it makes. Its calories and macros per serving add up from its foods, and follow later changes to them. Log a recipe like any food. **Duplicate** copies a recipe ("… (copy)") to make a variation. A food used in a recipe can't be deleted until it's taken out.
- **Labels.** Give foods and recipes labels such as Breakfast, Lunch or High protein. They show as colored badges, and every food list filters by them (foods with all the labels you pick) and sorts by them.
- **The Food screen's food table** replaces the recent-food buttons: all your foods and recipes, sorted by **last used** unless you pick another column, and filtered by search, labels, or foods versus recipes. **+** logs a serving on the day shown; tapping a name fills in the add form to change it first. It scrolls within the page, sideways and down on a phone, keeping the name and **+** in view.

## 1.14.0

- **Copy yesterday.** On the Food screen, one tap copies all of yesterday's food onto today: each entry with its name, calories, macros and servings, at the same time of day. The button shows what yesterday holds (for example "6 entries · 2,310 kcal"), and **Undo** removes the copies straight after. On an earlier day it copies the day before that one.

## 1.13.0

- **Running records:** your fastest mile, 5K, 10K, half marathon and marathon.
  - A run counts for every distance it covers, timed at its average pace, since a run is logged as one distance and time: a 3.2 mi run at 8:00 /mi gives a mile of 8:00 and a 5K of 24:51. A run up to 1 % short still counts (3.1 mi is a 5K).
  - Beating one is a PR, like a lift's: on the session, in Personal records, and as a `discipline_pr` event in Home Assistant. Your first run at a distance sets its first record.
  - History and Goals have a **Running records** card with the record at each distance, its pace and date; tap one to open its session.
  - Runs and jogs count (Run, Treadmill Run, or a custom exercise with "run" or "jog" in its name); walks and hikes don't. A pace faster than 3:30 /mi is ignored as a typo.

## 1.12.0

- **Servings.** Each food entry has a number of servings, with calories and macros per serving. Change it after adding: − and + on the entry in the day's list (half a serving at a time), or any amount from 0.1 to 50 in its editor. Recent foods repeat with their servings.
- **Edit food where it is.** Tapping an entry opens its editor right under it, so on a phone it's in view: name, servings, calories, macros, date and time, with Delete.
- **Earlier days.** Tap the day at the top of the Food screen to pick any earlier day, or step back with the arrow. You can add, edit or delete food on that day, or move an entry to another day.
- **Food in the phone's tab bar.** The labels are a touch smaller so all eight fit on a 360 px screen.
- The food CSV export adds a servings column (calories and macros stay as totals), and the import reads one.

## 1.11.0

- **Food card: eaten / allowed.** On Today and the Food screen, the card leads with what you've eaten over what you can have: your calorie target plus what you burned (for example 1,850 / 2,850 kcal). Net (eaten less burned), burned, the bar and what's left stay underneath.
- **Macro targets as a % of calories.** In Food › Daily targets, each of protein, carbs and fat can be set in grams or as a % of your calorie target (4 kcal per g of protein and carbs, 9 of fat). A % target shows its grams and follows the calorie target. Switching keeps the current target.
- **One Totals card on Today.** The period menu, the totals and the main-lift chart are now one card, so the chart sits with the period that controls it. **This week** holds just the week.
- **Arrange Today:** **Settings › Today** lets you hide any of Today's cards and move them up or down. The workout card stays first. On a phone the cards follow your order; on a wide screen they fill two columns in that order.
- **Personal records on Goals,** as on Today.
- Fixed: the Calories box on the Food screen showed a cut-off "kcal". It has no unit now, like protein, carbs and fat.
- Settings › Home Assistant has a new icon, since Today now uses the home icon there.

## 1.10.0

- **Net calories on the Food screen,** as on Today. The day's card leads with net calories (eaten less burned), with eaten and burned underneath. With a calorie target, its bar shows everything eaten: the net part in your accent color, the part burned off hatched grey, anything over in amber. It also says what you can have that day (your target plus what you burned) and how much is left.
- **The last 7 days** stack each day's net part under the part burned off, with your target as a dashed line, and give your average net.
- **BMR:** add your sex, height and birth date in **Settings › Body weight**, under **Body stats**. Discipline works out your basal metabolic rate, the calories your body burns at rest, with the Mifflin-St Jeor equation from your latest weight.
  - Today and Food show your BMR as a baseline: a tick on the calorie bar and a solid line in the 7-day view, so you can compare your net with it.
  - It's separate from your calorie target and isn't taken off your net. Without body stats, both screens link to Settings to add them.

## 1.9.2

- **Net calories on Today:** the Food today card now leads with your net calories (eaten less burned), with eaten and burned underneath.
  - With a calorie target, the bar shows everything you've eaten. The net part is in your accent color, the part your exercise burned off is hatched grey, and anything over is amber.
  - The bar runs to what you can have today, your target plus what you burned. The card says how much that is, and how much is left or how far over you are.

## 1.9.1

- **Replace workouts when importing:** with **Workouts** chosen in **Settings › Import & export**, pick what happens to workouts you already have, **Skip** (as before) or **Replace**. A workout in the file with the same start time and name as one you have replaces it, sets and all. It keeps its place in your program, and your program's progression doesn't change. The preview and the Import button say how many will be replaced.
- **Fixed:** choosing the same file again after an import did nothing.

## 1.9.0

- **Import from CSV** in **Settings › Import & export** (formerly Data & export). Pick **Body weight**, **Food** or **Workouts**, then choose a file.
  - You see a preview before anything is saved: the columns it read, what it will add, what you already have, and any row it can't read, with the line number and why.
  - Columns are found by name in any order, using the names other apps commonly use. Commas, semicolons and tabs all work.
  - Under **Options**, choose whether weights with no unit are lb or kg, and whether 3/4/2026 means March 4 or 3 April. kg is converted to lb.
  - **Workouts** take one row per set. Sets are grouped into sessions by date, time and workout name. Exercises not in your library are added as custom exercises. Imported workouts count in history, records, trends and calories, but don't move your programs on.
  - Importing the same file twice adds nothing the second time.
- **New exports:** **Body weight** and **Food** as CSV. **Sets as CSV** now includes miles and each session's duration. Every export imports back.

## 1.8.1

- **Fixed: importing past weights brought nothing in.** Discipline asked Home Assistant for history without an end time, so it only got the first day of the period. Both **Import past readings** and the history read when you first choose a sensor now get every reading since the start date.
- The import line in **Settings › Body weight** now says how many recorded readings and days of long-term statistics Home Assistant had. If the sensor keeps no long-term statistics, it says so. Days older than the recorder keeps (10 days by default) need them, and only sensors with `state_class: measurement` have them.
- Long-term statistics for a kg sensor are now converted to lb by Home Assistant.

## 1.8.0

- **Food:** a new screen in the sidebar for what you eat. Log a name, calories, and protein, carbs and fat. Leave calories blank and they're worked out from the macros. Edit or delete any entry, move between days, and see the last 7 days against your target. Set optional daily targets for calories and each macro.
- **Quick add on Today:** a Food today card shows what you've eaten against your target and what you've burned. Type the calories, with a name if you like, and tap **Add**. Tap a recent food to log it again.
- **Calories burned and eaten** now appear in Today's totals for the period you've chosen, with your average eaten per day.
- **Strength sessions burn calories too:** each session's time, less any runs, counts at a MET you set (5 by default; 0 leaves them out).
- **More control over calories.** In **Settings › Calories** (formerly Cardio), pick how runs and walks are counted:
  - **Per mile:** a fixed number per mile, 100 for running and 80 for walking by default.
  - **ACSM equations**, now with a hike grade, and under **Equation constants** the walking and running speed limits and the energy per litre of oxygen.
- **Import past weights** from your Home Assistant scale in **Settings › Body weight**:
  - It brings in every reading Home Assistant recorded since a date you pick.
  - For older days, it uses the daily average from Home Assistant's long-term statistics.
  - Days when the scale wasn't used are skipped, as are readings you already have or deleted.

## 1.7.0

- **Two-week schedules:** on a program's page, choose **1 week** or **2 weeks** under Schedule. With 2 weeks, Week 1 and Week 2 each get their own plan. In **Fixed days**, pick a workout for each weekday of each week, for example A · B · A, then B · A · B. In **Rotation**, pick different training days each week, for example Mon/Wed/Fri, then Tue/Thu.
  - Today, the week strip, Up next and the goal forecasts follow the cycle.
  - The week you're in is marked **This week**. Tap **Make this week Week 2** to swap.
  - Switching to 2 weeks starts Week 2 as a copy of Week 1. Going back to 1 week keeps Week 1.
- **Body** is now on the phone tab bar.

## 1.6.0

- **Runs and walks:** log distance (mi) and time, and see your pace. The library adds Run, Treadmill Run, Walk, Treadmill Walk and Hike under a new Cardio group. During a workout, **Start timer** times the run and **Log run** saves it.
- **Runs in programs:** add a run to any workout like any other exercise. Give it a distance or a time target, and choose **Linear: add distance** or **Linear: add time** for each session, with an optional cap. Tap the target on the program page to set where it stands.
- **Calories:** each run and walk gets an estimate from the ACSM walking and running equations. You'll see it on the set, the summary, the session and Today. Tune it in **Settings › Cardio**:
  - which body weight to use (your latest logged weight, or a fixed one)
  - gross or net calories
  - treadmill incline and outdoor grade
  - an adjustment % to match your watch
- **Body weight:** log it by hand on the new **Body & trends** screen. Or choose a Home Assistant sensor, such as a smart scale, in **Settings › Body weight**. Discipline reads the sensor every 15 minutes, converts kg to lb, and imports the sensor's recorded history when you first choose it. Deleting a reading keeps it deleted.
- **Trends:** Body & trends shows your weight with a 7-day average, the change, the rate per week, and the low and high. It also shows your training (workouts, miles, calories, volume) by week or by month, over 1 week, 4 weeks, 3 or 6 months, a year, or all time.
- **Today's period:** the ⋯ button on Today's stats card picks what the totals cover. Choose this week, the last 7 days, 4 weeks, 3 or 6 months, a year, all time, or **since** a start date. Your choice is kept.

## 1.5.0

- **Set your weights on any program, built-in ones included.** On the program page, tap a lift's target (like "5 × 5 @ 45 lb") to set where it starts or where it is now: weight, training max for 5·3·1, reps, or time. Progression carries on from there, and the program itself doesn't change.
- **Linear: add reps:** a new progression rule for weight × reps lifts. It adds reps at the same weight every time you hit all your sets, with an optional **Stop at** cap. Bodyweight lifts get the same cap.
- Rules now say what goes up: **Linear: add weight**, **Linear: add reps** and **Linear: add time**.
- In the builder, changing a lift's start weight, reps or time now also moves where the lift stands if you've already trained it. Before, the change was ignored once a session had run.
- **Copy to edit** keeps the weights you've set or earned: each lift in the copy starts where it stands in the original.

## 1.4.0

- **Back goes back to where you came from.** For example, an exercise opened from a program page returns to that program, and a session opened from Today returns to Today. Pages opened directly still go back to their list.
- **Create an exercise while editing a program:** "Create a custom exercise" in the builder fills in what you searched for. After **Create**, you're back on the same workout with the new exercise added and open, ready to set up.
- **History shows the forecast:** the main-lift chart continues each line 8 weeks ahead along your program's plan, drawn dashed, with a marker for today. Turn it off with **Forecast**. Works with Weight, e1RM and Volume.
- **History shows your goals** and the program forecast table, the same as the Goals screen.

## 1.3.0

- **Goals:** a new screen in the sidebar and the phone tab bar. Set a target on any exercise:
  - **Sets × reps** at a weight, like a 5 × 5 at 315 lb (1 × 1 for a single)
  - **Estimated 1RM**
  - **Reps** in one set, with optional added weight
  - **Hold time**
- Lifts in your program come first, and a new goal starts from the program's sets and reps. A target date is optional.
- **Forecast:** each goal says which upcoming session your program reaches it on, and the date. It runs your program's own progression rules and schedule, assuming every session is hit. It also shows where your recent trend lands, and whether you're on track for your target date.
- **Program forecast:** every lift in your program next session, in 4 and 8 weeks, and at the program's end.
- A goal counts as reached when a finished session meets it. The workout summary says so, and the goal moves to the Reached list with a link to that session.
- **Today** shows up to three goals with their progress.

## 1.2.0

- **Schedule your week** on any program's page, built-in ones included:
  - **Rotation:** tap the days you train. Workouts go in order, and a missed one waits for your next training day.
  - **Fixed days:** pick the workout for each weekday from a list, such as Upper A on Monday and Lower A on Tuesday. Today shows the workout set for today; once it's done, it shows the next one and its day.
- Each workout on the program page shows its weekdays, and a note lists any workout that isn't on a day yet.
- **Today:** each day in "This week" shows the weekday, the date and its status in one box.
- The builder's **Details** tab uses the same schedule, and the number of days per week now comes from it.

## 1.1.4

- **Fixed: buttons, filters and dropdowns now work.** Every earlier image was missing the script that makes them work. The way the image was built left it out, so this affected every device, not just the iPhone app. Links worked because they don't need it.
- The image build now fails if that script is ever missing, and every published image is started and checked before release.

## 1.1.3

- **Fixed (iPhone Home Assistant app):** buttons, filters and dropdowns did nothing because the app's main script never ran. The page now notices, downloads the script fresh and starts normally. Links worked all along, which is why only buttons seemed broken.
- The log names any file that fails to load, to pin down the cause if this ever comes back.

## 1.1.2

- The app log is easier to read: one line per entry with the time, without the Home Assistant API chatter.
- The log now shows each change you make (`Change: …`), how many messages each page has sent, and any errors from your browser, including failed screen updates. This is to find out why some buttons don't respond on some installs.

## 1.1.1

- If the page's live connection to the app can't start, a notice now says so (with the reason and a **Reload** button) instead of the buttons silently doing nothing.
- Connection diagnostics in the app's **Log** tab: when live connections open and drop, whether WebSockets work through ingress, and any errors your browser reports. This is to track down buttons that don't respond on some installs.

## 1.1.0

- **Plate calculator** for barbells and dumbbells: enter a weight to see what goes on each side, with a picture of the loaded bar. If your plates can't make that exact weight, it offers the nearest weights above and below. Open it from Exercises, from Settings, from the sidebar, or by tapping the plate line during a workout.
- **Settings › Equipment** (formerly "Units & plates"): how many of each plate you own, your bars (barbell, EZ bar, trap bar), dumbbells (a fixed set and/or loadable handles with their own plates), kettlebells, machines, cables, bands, landmine and accessories such as a bench, rack or pull-up bar. Your 1.0 bar and plate settings carry over.
- Programs now round target weights to loads your plates can actually make, and to dumbbells and kettlebells you own.
- **My equipment** filter on Exercises shows only what you can do with what you have.

## 1.0.1

- **Fixed:** with the Home Assistant integration on, buttons could stop responding (Use this program, Quick workout, Copy to edit, filters). The sensor publisher and the page both prepared the next workout at once and collided in the database, which ended the session silently.
- If a page ever fails now, it shows a message with **Try again** instead of going unresponsive, and a lost connection shows a **Reload** banner.
- Large back button on program, builder, exercise and session pages.
- Weekday labels (M T W Th F Sa Su) on every day grid: Today's week, program schedules, the builder and the history heatmap.

## 1.0.0

First release.

- Today screen with the next planned workout, week strip and streak.
- Fast set logging with steppers, auto rest timer, undo, swaps and notes. Survives reloads and works across devices.
- 15 built-in programs, a program builder and automatic weight progression (linear, double progression, waves, tiered and timed holds).
- Exercise library (170+ exercises), history with heatmap, per-lift charts and personal records.
- Accent colors, plate and bar setup, CSV and database export.
- Home Assistant sensors and events for automations.
