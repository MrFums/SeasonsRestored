# Seasons Restored

Seasons in SPT 5.0, as if they were part of the base game. SPT 5.0.0 is autumn all year, and so is the game itself. With
Seasons Restored the season goes by the date, as on live, or you pick one.

- **Winter**: snow falls in place of rain and lies on everything outdoors. Trees, bushes and grass are in their winter
  look. Snow crunches under your boots, you hear snowfall and winter wind in place of rain, and you can see your breath.
- **Summer**: green ground, grass, bushes and trees, with summer's sounds.
- **Spring**: young leaves on the trees, and fresh grass coming up in patches over bare soil.
- **Early spring**: bare trees and dry grass, brown ground with melting snow in it, and the last of the snow lying in big
  drifts. What falls is rain.
- **Autumn**: the game as it comes.
- **Late autumn**: darker, with most of the leaves gone from the trees and none lying on the ground.
- The weather itself (how often it rains, fog, temperature) is SPT's own unless you change it.

The sounds, the snowfall and the winter objects on the maps are BSG's own: the game still has them and never turns them
on. Most of the season looks are still in your game files too; the rest comes with the mod (see Season textures).

**Maps with seasons**: Customs, Woods, Shoreline, Interchange, Lighthouse, Reserve, Streets, Ground Zero (and the tutorial there) and Factory.
Factory only changes in winter: snow in the yard and under the holes in the roof, and snow falling there all raid. Every
other map stays as it is: Icebreaker (always winter), the Labs, Labyrinth, Terminal, and maps added by mods.

## Install

Extract the zip into your SPT folder. With Fika, every player needs it.

## Settings

`SPT_Runtime/user/mods/SeasonsRestored/config/config.jsonc` has these. Restart the server after a change.

| Setting | What it does |
|---|---|
| `season` | `"auto"`: by the date. `"random"`: a new one every raid. To force one, write it here: `"summer"`, `"autumn"`, `"late autumn"`, `"winter"`, `"early spring"`, `"spring"`. |
| `randomSeason` | Only for `"random"`: how likely each season is. 0: never. As it ships: summer 40, spring 35, autumn 10, late autumn 5, early spring 5, winter 5. The numbers count against each other, so they needn't add up to 100. |
| `rain` | How often it rains. 0: never. 1: normal. 2: a lot more often. Decimals work (0.5). |
| `snow` | How often it snows in winter, with the same numbers. Not in your file (1.0.1 didn't have it)? Then `rain` counts for both. On Factory it always snows in winter. |
| `fog` | How thick the fog is. 0: none. 1: normal. 2: twice as thick. Decimals work (0.5). |

In game (F12), for your own screen only: seasons on or off, snow on everything or only on the ground, and how strong fog,
rain and snowfall look, each on its own slider.

With `"random"` the next raid's season is drawn when a raid ends. Going on to another map by a transit keeps the season.
With Fika everyone in a raid has the season it began with.

By the date, the seasons are: winter 14 December to 9 January, early spring to 20 March, spring to 18 June, summer to
27 October, autumn to 13 December.

## Good to know

- Wading slows you down and deep water stops you. That is the game's own, in every season.

## Season textures

BSG finished the seasons for this game version but never switched them on: a list in the game's files says which picture,
colour and tint each tree, plant, rock and painted ground has in each season, and all of those pictures are there too. The
plugin puts that list on, as it is. What isn't on it stays as it is.

What this game version no longer has comes with the mod, in `BepInEx/plugins/SeasonsRestored/packs/`, one file a season.
All of it is BSG's own, nothing is painted or recoloured:

- the ground of winter, spring, early spring and late autumn, from versions of the game that have it;
- three kinds of earth slope and the swamps, from SPT 4.1's game version;
- distant trees and bushes: this game version draws them in a new way and only has autumn's. These are SPT 4.1's pictures
  of the same plants in each season, only fitted to the new way. BSG has one green picture of two hedges for the whole year,
  so those are green far away in winter too.

If a file is missing, that part of the season stays autumn.

The textures belong to Battlestate Games. The licence of this mod covers its code, not them.

## Advanced settings

You don't need these. To use them, make a file `advanced.jsonc` next to `config.jsonc` with only the options you want to
change. What `config.jsonc` says comes on top. For example, a cold winter with less snowfall and no thick fog:

```jsonc
{
  "seasons": {
    "WINTER": {
      // how often each kind of weather comes up, against the others
      "presetWeights": { "SUNNY": 40, "RAINY": 10, "CLOUDY": 50 },
      // never thicker than this
      "fog": { "max": 0.01 },
      // in degrees Celsius
      "temperature": { "min": -10, "max": 3 }
    }
  }
}
```

<details>
<summary>Every option</summary>

Season names here: `SUMMER`, `AUTUMN`, `AUTUMN_LATE`, `WINTER`, `SPRING_EARLY`, `SPRING`, `STORM`.

### `season`: which season it is

| Option | Default | What it does |
|---|---|---|
| `mode` | `"auto"` | `"auto"`: SPT's own dates (`weather.json`). SPT 5.0.0 forces autumn all year in that file (`overrideSeason`); this mod undoes that, so an autumn typed there is ignored (use `"fixed"`). Any other season forced there, or any season another mod forces, counts. `"fixed"`: always `fixedSeason`. `"custom"`: your `dates`. `"random"`: a new season every raid, by `random`. In `fixed`, `custom` and `random` this mod owns the season: another mod's forced season (weather.json `overrideSeason`, SVM's Force Season, ...) is put back, with one warning in the server log. |
| `fixedSeason` | `"WINTER"` | The season used in `"fixed"` mode. |
| `dates` | 5 ranges (below) | Used in `"custom"` mode. Each range: `season`, `startDay`, `startMonth`, `endDay`, `endMonth` (both days included). A range may cross the new year (14/12 to 9/1). The first range that holds the date wins; a date in no range is `SUMMER`. |
| `random` | SUMMER 40, SPRING 35, AUTUMN 10, AUTUMN_LATE 5, SPRING_EARLY 5, WINTER 5 | Used in `"random"` mode: each season's chance against the others. `randomSeason` in `config.jsonc` replaces it. |
| `moveRaidDate` | `true` | When the season in force isn't the one SPT's calendar gives the date (a fixed, custom or random season), the date in the weather is moved into that season (time of day kept). Without it the game switches a raid back to the date's season a few seconds in. SPT's calendar has no dates for `STORM`, so its date is not moved. |

Default `dates`, the same as SPT's own: WINTER 14/12–9/1, SPRING_EARLY 10/1–20/3, SPRING 21/3–18/6, SUMMER 19/6–27/10,
AUTUMN 28/10–13/12.

### `rain`: all seasons

| Option | Default | What it does |
|---|---|---|
| `enabled` | `true` | `false`: no rain at all (rainy weather is never picked). |
| `intensityMultiplier` | `1.0` | Multiplies rain strength (SPT's rain is 0.25 or 0.5 of the heaviest the game can draw). Multiplied with the season's own value. |
| `chanceMultiplier` | `1.0` | Multiplies the chance of rainy weather (the RAINY weight). Multiplied with the season's own value. |
| `maxIntensity` | `1.0` | Rain strength never goes above this (0 to 1, 1 = the heaviest the game can draw). The lower of this and the season's cap counts. |
| `visualMultiplier` | `1.0` | Client plugin: how strong rain looks. |

### `fog`: all seasons

| Option | Default | What it does |
|---|---|---|
| `multiplier` | `1.0` | Multiplies fog density (SPT: 0.001 to 0.017). Multiplied with the season's own value. |
| `max` | `1.0` | Fog density never goes above this (try 0.01 to take off the thickest). The lower of this and the season's cap counts. |
| `clear` | `false` | `true`: no fog at all. |

### `snow`, `summerTextures`, `debug`

| Option | Default | What it does |
|---|---|---|
| `snow.enabled` | `"auto"` | Client plugin: snow on (`true`), off (`false`), or `"auto"`: on in WINTER, and in patches in SPRING_EARLY. |
| `snow.amount` | `1` | Client plugin: how much snow lies on roofs, cars, rocks and roads. 1: as much as the game's own winter has. Lower: thinner. 0: none. |
| `summerTextures` | `true` | Client plugin: the season's look (ground, grass, bushes, trees) in SUMMER and SPRING. `false`: the game's autumn look. |
| `debug` | `false` | Server: log a summary of each raid forecast (presets, fog, rain, temperatures). Also passed to the client plugin. |

### `seasons`: per season

One entry per season name. They all start neutral: `null` is SPT's own value, multipliers are 1 and there are no caps.

| Option | What it does |
|---|---|
| `presetWeights` | Chance of `SUNNY`, `RAINY` and `CLOUDY` weather, as weights, e.g. `{"SUNNY": 40, "RAINY": 10, "CLOUDY": 50}`. A preset left out of the list is never picked. `null`: SPT's own chances. |
| `rain.enabled` | `false`: no rain in this season. |
| `rain.intensityMultiplier` | Rain strength multiplier for this season (times the global one). |
| `rain.chanceMultiplier` | RAINY weight multiplier for this season (times the global one). |
| `rain.maxIntensity` | Rain strength cap for this season. |
| `fog.multiplier`, `fog.max`, `fog.clear` | As the global fog options, for this season. |
| `clouds.min`, `clouds.max` | Cloud cover is kept in this range, e.g. `{"min": -1, "max": 0.3}` (-1 clear to 1 overcast). `null`: SPT's own. |
| `windSpeed.min`, `windSpeed.max` | Wind speed is kept in this range (SPT uses 1 to 3). `null`: SPT's own. |
| `windGustinessMax` | Wind gusts never go above this (SPT: 0 to 0.9). `null`: SPT's own. |
| `temperature.min`, `temperature.max` | Raid temperature in °C, e.g. `{"min": -10, "max": 3}`: near the lowest at night, near the highest in the afternoon. `null`: SPT's own, about 6 to 27 °C in every season. |

SPT's own chances of SUNNY / RAINY / CLOUDY are 3 / 8 / 3 in winter and 55 / 6 / 39 in every other season. In winter the
rain falls as snow.

</details>

## For modders: changing the season

With `season` on `auto` (the default) Seasons Restored only follows SPT's season. Change it the way you would without this mod, and
the raid's weather, date, snow and summer or winter look go with it. You don't need to reference Seasons Restored.

- **Force a season**: set `WeatherConfig.OverrideSeason`, at load or while the server runs. `null` goes back to the date.
- **Your own calendar**: replace `WeatherConfig.SeasonDates`, and leave `OverrideSeason` at `null`.
- The next raid has the new season. No restart is needed, and the forecast is made again by itself.
- Change it at load, on a timer or when a raid ends, not while a raid is starting: the map loads before the server is told
  that the raid starts.
- SPT 5.0.0 comes with `overrideSeason: 1` (autumn all year). Seasons Restored takes that out before any mod loads, so
  `OverrideSeason` is `null` unless the player or a mod chose a season. A mod that sets `AUTUMN` keeps it.
- Changes to `weather.json`'s weather (chances, fog, rain, ...) count too, unless the player set something else in
  Seasons Restored's config.
- If the player picked a season in Seasons Restored's config, that choice wins.

The client plugin reads `GET /seasonsrestored/config` as a raid loads: the season (SUMMER 0, AUTUMN 1, WINTER 2, SPRING 3,
AUTUMN_LATE 4, SPRING_EARLY 5, STORM 6), snow, fog and rain.

## Building

Put your SPT 5.0 folder's path in `spt-path.txt`, then run `python package.py`. It builds both parts and writes the
release zip to `dist/`. It needs a list of words that mustn't be in the zip (your name, your email) in
`SeasonsRestored Files/privacy-words.txt`; git ignores that folder. The small shader that
feeds the game's snow is prebuilt in `ShaderSource/snowcover.bundle`; `ShaderSource/build_bundle.py` rebuilds it.
