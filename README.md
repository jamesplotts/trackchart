# Track Chart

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

It follows the switches as they're set now, so lining a switch the other way changes the chart. It works in either direction: whichever way the engine is moving, or last moved. It only reads the track; it never touches your train.

## Install

1. In Railroader, turn on **Preferences > Features > Experimental > Allow Unsafe DLL Mods**, then restart the game.
2. Unzip into `Documents\Railroader\Mods\` (you should get `Mods\TrackChart\`).
3. On the main menu, open **Mods** and enable Track Chart.

Press **Ctrl+Shift+T** to show or hide the chart (it also brings it back after you close it with the **x**).

## Settings

**Ctrl+Shift+T** shows and hides the chart. Drag it by its title; it remembers where you put it. More in `TrackChart.json` in the mod folder:

| Setting | Default | |
|---|---|---|
| `AheadMiles` | `2` | how far ahead to chart, 0.5 to 6 miles |
| `Metric` | `false` | km and metres instead of miles and feet |

## Building

Copy `Paths.user.example` to `Paths.user`, set `GameDir`, then `dotnet build TrackChart/TrackChart.csproj` (Debug deploys to `Documents/Railroader/ModDev/TrackChart`; `-c Release` makes `bin/TrackChart_<version>.zip`).

## License

MIT
