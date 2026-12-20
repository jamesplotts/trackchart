# Track Chart

[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](https://github.com/the-shop/mitnc/blob/main/LICENSE)

A Railroader 0.6 mod: an engineer's track profile for the engine you're running.

Select an engine and a small chart shows the line ahead **side-on**: the next two miles of track, with your **train drawn on the hill** where it sits now, and the track behind it. The track is coloured by grade:

- grey: under 0.5%
- green: under 1.5%
- yellow: under 2.5%
- orange: under 3.5%
- red: steeper

Along the top:

- **Under the train**: the average grade your whole train is on, from rear car to head end. This is what your engine is actually fighting.
- **Steepest ahead**: the steepest grade coming up, and how far away it is.
- **Speed limit**: the limit now, and the **next limit** change ahead (or **end of track** if the line stops within range).
- **Crest in 0.6 mi** / **Bottom of the grade in 1.2 mi**: where the hill you're on turns over.

Underneath, a strip marks the **curves** (amber, orange and red as they sharpen, with the sharpest one called out in degrees of curve) and white **speed-limit signs** where the limit changes.

It follows the switches as they're set now, so lining a switch the other way changes the chart; with a waypoint set, it follows the Auto Engineer's planned route instead. It works in either direction: whichever way the engine is moving, or last moved. It only reads the track; it never touches your train.

![The strip over the engine panel](docs/strip.png)

## Install

1. In Railroader, turn on **Preferences > Features > Experimental > Allow Unsafe DLL Mods**, then restart the game.
2. Unzip into `Documents\Railroader\Mods\` (you should get `Mods\TrackChart\`).
3. On the main menu, open **Mods** and enable Track Chart.

## Views

The chart starts as a **strip**: just the track's profile with the grade colour under it, see-through, sitting right above the game's engine panel and the same width. Press **Ctrl+Shift+T** to step through the views: strip, **full window** (with the figures, curves and speed limits), and **hidden**. It also brings the chart back after you close it with the **x**. Drag the full window by its title; it remembers where you put it.

Hover the mouse over the collapsed bar above the engine panel to pop up the full strip profile, and hover over the grade colour for a small tip with the grade at that spot. Moving the mouse away collapses it back to the thin bar after a second.

## Route

With a waypoint set, the chart follows the route the Auto Engineer has planned to it (it resets switches on the way), up to the waypoint or where the route reverses. Otherwise it follows the switches as they're set.

## Settings

In-game under **Company > Settings > Mods > Track Chart**, or in `TrackChart.json` in the mod folder:

| Setting | Default | |
|---|---|---|
| `AheadMiles` | `2` | how far ahead to chart, 0.5 to 6 miles |
| `Metric` | `false` | km and metres instead of miles and feet |
| `StripHeight` | `140` | strip height at 1080p |
| `StripOpacity` | `0.45` | how solid the grade colour under the strip's line is, 0 to 1 |
| `StripCollapse` | `true` | collapse the strip to a thin bar until hovered |

## Building

Copy `Paths.user.example` to `Paths.user`, set `GameDir`, then `dotnet build TrackChart/TrackChart.csproj` (Debug deploys to `Documents/Railroader/ModDev/TrackChart`; `-c Release` makes `bin/TrackChart_<version>.zip`).

## Changelog

### 0.2.7 (2026-12-20)
- Fix waypoint route following never activating (`Orders.Waypoint` is a field, not a property), so the chart now follows the Auto Engineer's planned route to the waypoint instead of switches as currently thrown. Also fixes route matching near track nodes, on the final segment approaching a waypoint, and while stopped with a waypoint set.

### 0.2.6 (2026-12-14)
- Fix the track chart sticking out past the engine panel edges (and past the end-of-track marker) when close to an end of track.

### 0.2.5 (2026-12-12)
- Added a Track Chart settings page under Company > Settings > Mods.

### 0.2.4 (2026-12-12)
- Strip: sits collapsed as a thin grade bar (with the straight line and train bar) until hovered, pops up on hover, and collapses again a second after the mouse leaves.

### 0.2.3 (2026-12-12)
- Strip: hover over the grade colour for the grade at that spot.

### 0.2.2 (2026-12-12)
- The chart draws under the game's tooltips, so PipTip popups show over it.

## License

[MIT + NO CLAUDE (MITNC-1.0)](LICENSE)
