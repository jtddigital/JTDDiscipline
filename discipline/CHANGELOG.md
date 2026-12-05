# Changelog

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
