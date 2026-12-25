# Discipline

## Getting started

1. Start the app and turn on **Show in sidebar**.
2. Open **Discipline** from the sidebar.
3. Go to **Programs**, open one, and tap **Use this program**. Or tap **Quick workout** to log freely.
4. On **Today**, tap **Start workout**. Log each set with **Log set**; the rest timer starts on its own.
5. Tap **Finish**. The summary shows what changes next time.

**How did it feel?** After a working set, tap how the exercise felt: Easy, Great, Good, Okay, Grind, Off, Bad form or Pain. On program lifts, Off keeps the same target next time, and Bad form or Pain count as a miss even if every set was done, so three in a row deload. Change what each rating does in **Settings › Progression**.

**Schedule:** on a program's page, choose **Rotation** (pick your training days; workouts go in order and a missed one waits) or **Fixed days** (pick the workout for each weekday). Today follows it. Choose **2 weeks** to give each week of a two-week cycle its own days, and **Make this week Week 2** if the weeks are the wrong way round.

**Your weights:** on a program's page, tap a lift's target to set where it starts or where it is now. This works on built-in programs too.

**Goals:** set a target on an exercise (sets × reps at a weight, estimated 1RM, reps or hold time). The Goals screen shows your progress, the session and date your program gets you there if you hit every session, where your recent trend lands, and every lift of your program 4 and 8 weeks out. History shows them too, and its chart continues each lift along the plan.

**Runs and walks:** add Run, Walk, Hike or a treadmill version to a workout. Log distance and time; you'll see your pace and estimated calories. In the builder, a run can add distance or time each session. Started the workout late, after a run? Tap the clock at the top of the workout to set it: type a time (45, 28:30 or 1:05:00), or set it to the run time in one tap; when your runs add up to more than the clock, the workout screen offers that by itself. The clock counts on from there. A finished session's duration can be set on its page in History. Runs also set **running records**: your fastest mile, 5K, 10K, half marathon and marathon, shown on History and Goals. A run counts for every distance it covers, timed at its average pace (a set has no splits), so a 3.2 mi run at 8:00 /mi gives a 5K of 24:51. Beating one is a PR, as with a lift.

**Food:** log what you eat on the Food screen (in the phone's tab bar too), with protein, carbs and fat, and set daily targets. Calories and macros are per serving: change an entry's servings with − and + in the day's list, or tap the entry to edit everything, including its date and time, right where it is. Go back to any earlier day with the arrows or the date picker, and add, edit or delete food there the same way. **My foods and recipes** (on the Food screen, **My foods & recipes**) keep the foods you log, with a serving size, calories and macros per serving, and labels such as Breakfast or High protein. Foods you type in on the Food screen are saved there unless you untick **Save to My foods**. A **recipe** groups foods, each with its servings, and says how many servings it makes; its calories and macros per serving add up from its foods and follow any change to them. **Duplicate** makes a copy to vary. Both lists sort by any column and filter by name and labels. On the Food screen, a table of your foods and recipes, most recently used first, replaces the recent-food buttons: **+** logs a serving on the day shown, and tapping a name fills in the form to change it first. On a phone the table scrolls sideways and down, keeping the name and **+** in view. **Ask AI** (top of My foods) looks foods and recipes up with Anthropic's Claude: type a question such as "nutrition in a rib eye", or paste a recipe page, TikTok or Instagram link. Claude may search the web and read the link, then fills in the food (or the recipe and its foods) for you to check, with a short note on where the numbers came from and what it assumed. Nothing is saved until you press Save or Create recipe. For a recipe, foods you already have are used from My foods ("From My foods"), and the rest are added with labels of their own. Ask AI needs an Anthropic API key on this app's Configuration tab (below); each question is billed to that key's Anthropic account, typically a few cents with web searches. Your question and the names and numbers of your saved foods are sent to Anthropic with it. Eat the same as yesterday? **Copy yesterday** adds all of yesterday's food to today, at the same times, and **Undo** takes it back off; on an earlier day it copies the day before that one. Each macro target is in grams or a % of your calorie target. On Today, the Food today card leads with what you have eaten over what you can have today: your calorie target plus what you burned. Its bar shows all you have eaten, with the net part (eaten less burned) in your accent color and the part you burned off hatched grey. It also adds calories in one step and repeats recent foods with one tap. The Food screen shows each day the same way, and its 7 days stack each day's net part under the part burned off. Add your sex, height and birth date in Settings › Body weight to see your BMR (Mifflin-St Jeor, from your latest weight), the calories you burn at rest: Today and Food show it as a baseline on the bar and in the 7 days, apart from your calorie target.

**Body & trends:** log your body weight, or let a Home Assistant scale fill it in. See your weight and training over a week, months or years. On Today, the ⋯ button on the Totals card picks the period it covers, including a start date: workouts, volume, time, distance, calories burned and eaten, body weight, and the chart of a main lift. Goals shows your personal records too.

On a phone, use the Home Assistant Companion app. The screen stays awake during a workout.

## Settings

Everything is set in the app's own **Settings** page, except Ask AI's two options on this app's **Configuration** tab:

- **Anthropic API key:** turns on Ask AI. Create one at platform.claude.com under API keys. It's kept by Home Assistant and never shown in the app or its log.
- **Claude model:** Claude Opus 5.6 (the default, the most accurate), or Claude Sonnet 5.6 or Haiku 5.5 to spend less per question. Opus 5.6 needs your Anthropic organization to allow 30-day data retention; if yours uses zero data retention, pick another.

The rest lives in Settings:

- **Appearance:** accent color, glow, chart colors, big numbers, haptics.
- **Today:** show or hide each of Today's cards and move them up or down. The workout card stays first; a phone shows the rest in your order, and a wide screen fills two columns in that order.
- **Equipment:** how many of each plate you own, your bars, dumbbells, kettlebells and other gear. Target weights round to what you can actually load. The **Plate calculator** shows what to put on each side, and the **My equipment** filter on Exercises hides what you can't do.
- **Calories:** how calories burned are counted. Runs and walks use the ACSM equations (from pace, grade and body weight, with adjustable constants) or a fixed number per mile. Strength sessions count at a MET you set. Also: which body weight to use, gross or net calories, and an adjustment % to match your watch.
- **Body weight:** choose a Home Assistant sensor that reports your weight, such as a smart scale (kg or lb). It's read every 15 minutes, or now with **Sync now**, and its recorded history is imported when you first choose it. Without a sensor, log your weight on Body & trends. **Import past readings** brings in older weights from Home Assistant's history and long-term statistics, back to a date you choose. Readings older than the recorder keeps (10 days by default) come from long-term statistics, which Home Assistant keeps only for sensors with `state_class: measurement`; the import line says what it found.
- **Rest timer:** auto-start and a haptic alert when rest is over.
- **Home Assistant:** turn sensors and events on or off.
- **Import & export:** import body weight, food or workouts from a CSV file, from a spreadsheet or another app. A preview shows what will be added, what you already have, and any row that can't be read, before anything is saved. Export sets, body weight or food as CSV (each imports back), or download the database.
  - **Body weight:** a date column and a weight column. A time column, a unit column, or a unit in the header such as "Weight (kg)" is read too. Days that already have a reading are skipped.
  - **Food:** a date column and calories, or the macros. Name, protein, carbs, fat (g), servings and time are optional. Calories and macros are the totals eaten; a servings column divides them into servings.
  - **Workouts:** one row per set, with date (and time), workout, exercise, and lb, reps, seconds or miles. Set number, kind (warm-up, AMRAP), done and duration are optional. Without a duration, each set counts as 2 minutes plus any timed seconds. Exercises not in the library become custom exercises. A workout you already have (same start time and name) is skipped, or replaced if you choose **Replace**; a replaced workout keeps its place in your program. Imported workouts don't change your programs' progression or send Home Assistant events.

## Home Assistant entities

With **Settings → Home Assistant → Publish to Home Assistant** on (the default), the app keeps these entities up to date:

| Entity | State |
|---|---|
| `binary_sensor.discipline_workout_active` | `on` while a workout is open |
| `sensor.discipline_next_workout` | Next day of your program; attributes list the exercises |
| `sensor.discipline_last_workout` | When you last trained, with duration and volume |
| `sensor.discipline_streak` | Weeks in a row with at least one session |
| `sensor.discipline_rest_end` | When the current rest ends (timestamp) |

These entities are created through the Home Assistant API and have no unique ID, so they can't be edited in the UI. They come back within seconds after Home Assistant restarts, and are refreshed every 10 minutes.

## Events

| Event | Data |
|---|---|
| `discipline_workout_started` | `session_id`, `name` |
| `discipline_set_logged` | `session_id`, `exercise_id`, `actual_weight_lb`, `actual_reps`, `actual_seconds` |
| `discipline_rest_finished` | `session_id` |
| `discipline_workout_finished` | `session_id`, `name`, `duration_min`, `volume_lb`, `sets`, `prs` |
| `discipline_pr` | `exercise`, `value`, `detail`, `session_id` |

Example: flash a light when rest is over.

```yaml
automation:
  - alias: Rest is over
    triggers:
      - trigger: event
        event_type: discipline_rest_finished
    actions:
      - action: light.turn_on
        target:
          entity_id: light.garage
        data:
          flash: short
```

## Backups

The database lives in the app's `/data` folder and is included in Home Assistant backups. Backups run while the app is running. Before each one, the app writes all pending changes into the database file so the copy is consistent.

## Support

Report problems at <https://github.com/jtddigital/JTDDiscipline/issues>.

## Troubleshooting

**Buttons or filters don't respond.** Discipline's buttons work over a live connection between your browser and the app. If that connection can't start, a notice appears at the top of the page with the reason. Open **Settings → Apps → Discipline → Log** (in older versions, **Settings → Add-ons**). It shows a line each time a page connects (`Live connection … opened`), how it connected (`Hub WebSocket opening`), and any errors the browser reported (`Browser …`). Copy those lines into an issue on GitHub.

**The body weight sensor doesn't update.** Settings › Body weight shows the last result under the sensor. "No such entity" means the entity id is wrong. A unit other than kg, lb or st means the sensor isn't reporting a weight. Readings the sensor reports as `unknown` or `unavailable` are skipped.
