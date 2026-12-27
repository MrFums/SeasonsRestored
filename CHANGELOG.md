# Changelog

## 1.0.3

- Fixed winter being switched on in the traders' rooms with Fika installed
- Fixed snow inside on Ground Zero, on the stairs by Kyshperski and along that side of the building
- Rain and snowfall are separate sliders in F12 now, and snowfall goes up to 5
- Rain and snow are separate in config.jsonc too, for how often it rains or snows

## 1.0.1

- Factory has winter now
- Tutorial map changes with the season too
- Snow, trees and ground use the game's own textures now, so the download is about 340 MB
- Fixed a crash when going back to the menu after a raid
- Fixed bots getting stuck in the deep snow piles
- Fixed snow going dark and shiny while it's snowing
- Fixed the Shoreline swamps being covered in snow
- Fixed grass colours on Streets and Ground Zero

Not played on this version yet: late autumn, spring and Fika co-op.

## 1.0.0

- For the SPT 5.0.0 release, which forces autumn all year: `auto` goes by the date again, so winter comes in winter.
- `config.jsonc` has the settings most people want: `season` (by the date, or pick one), `rain` and `fog`.
- `"season": "random"` (off as it ships): a new season every raid, by the chances in `randomSeason`. A transit to another
  map keeps the season.
- The weather is SPT's own by default: chances, rain, fog, clouds, wind and temperature only change where you set
  something.
- Everything else is in `advanced.jsonc`, which you only make if you want it: your own season dates, and per season the
  weather chances, rain, fog, clouds, wind and temperature.
- If you pick a season, another mod's forced season is put back.
- The raid's date always lies in the season, so the raid doesn't switch back a few seconds in. This also holds on a server
  that has been up for days, whose raid dates run weeks ahead.
- Applies to the menu weather and the raid forecast. The forecast is remade when the season changes.
- `GET /seasonsrestored/config` for the client plugin: season, snow, fog, rain look, summer textures, debug.
- One summary line in the server log at start; `debug` logs each raid forecast.

- Mods that change or rotate the season work in `auto` mode, at load and while the server runs: weather, raid date and look
  follow. How to do it is in the README.

Client plugin (`Fums-SeasonsRestored`):

- The game's own seasons run in raids. Every map with seasons is saved with autumn locked in, whatever the server says.
  With that lock set to the raid's season, BSG's own work comes back: snow crunching under the boots, the sound of
  snowfall in place of rain, each season's wind and birds, visible breath in winter, and the maps' winter roofs.
- Winter: snow falls in place of rain, as hard as the rain would. It is the game's own snowfall, which it never switches on.
- Winter: snow lies on everything outdoors that faces the sky: ground, roads, grass, roofs, cars and props. It stays off
  indoors, under roofs, and off people and guns. The shader is this mod's own (`packs/snowcover.bundle`). It can be
  switched in a raid.
- Early spring: the last of the snow lies in big drifts over about a third of the ground, as in BSG's own, and rain falls
  instead of snow. Trees and bushes are bare, and the ground is brown with melting snow in it.
- Spring: young leaves, and fresh grass in patches over bare soil, as on live now (4.1's spring had brown ground).
- Late autumn: darker trees that have lost most of their leaves, and no fallen leaves on the ground.
- Winter: no snow on water, as in BSG's own winters. Water doesn't freeze there either.
- Winter: trees, stumps and grass keep the same snow from afar and up close.
- Winter: the maps' own snow piles show on roofs, containers and along walls. Streets and Ground Zero have none.
- Winter grass, bushes and trees from the game's own unused textures, with the autumn tints taken out of leaves and pines.
- The season is put on behind the deploy screen, so there is no stutter from it as the raid starts.
- Summer: the ground, grass, bushes and trees get their summer look from the game's own files; the game itself
  always uses autumn. Distant trees lose their autumn tint too.
- The textures the game no longer has (each season's ground, winter's slopes and dry grass, distant trees) are made from
  your own game files at the first start, in the background. No game textures ship with the mod, and no pack is needed.
- Only the maps that change season in the base game change: Customs, Woods, Shoreline, Interchange, Lighthouse, Reserve,
  Streets and Ground Zero. Icebreaker and the rest keep their looks.
- Icebreaker is always winter, whatever the config says. It is the one outdoor map with no season saved in it, so the
  game would otherwise take the server's.
- F12 menu: seasons on or off, snow on everything, fog, and rain and snowfall strength.
- With Fika the raid's season is the host's, so everybody sees the same one.
- The game's own look is put back at the end of the raid.

Tested in raids:

- Winter on all eight maps with seasons: ground, trees, grass, snow on objects, and the game's look back at the end. Snow
  piles on all but Streets and Ground Zero, which have none. Interchange with textures made at the first start.
- Summer on all eight maps: right season and sounds, no broken or winter materials. Fog strength on Customs.
- Early spring on Shoreline and Woods, next to SPT 4.1's. Spring on Shoreline and Streets. Late autumn on Customs.
- Random season: winter, summer and winter again in one game session, each drawn at the end of the raid before, with
  nothing left over from the season before.
- Icebreaker with summer forced: still winter, with its own snow, weather and sounds.
- Cost on Customs (RTX 5080, 4K with DLSS): snow on objects and falling snow too small to measure, snow piles up to 0.4 ms
  a frame.

Tested without a raid:

- The weather is SPT's own by default: 40,000 generated periods a season, with and without the mod.
- A season changed while the server runs: weather, date and season follow.

Not tested in a raid yet:

- slower graphics cards
- with Fika

Packaging:

- `package.py` builds the release zip and refuses to write it if a file holds a local path, an email address or a name.
