# Changelog

## 1.0.1

- Factory has its winter back, day and night: snow in the yard and under the holes in the roof, and snow falling there all
  raid whatever the weather, as in SPT 4.1. No other season changes its look there.
- The tutorial follows the season too. It is Ground Zero, set up for seasons the same way.
- Trees, plants, rocks and painted ground follow BSG's own season list for this game version, which is in the game's files
  but never used: 147 materials with their pictures, colours and tints. 1.0.0 went by the names of the textures and by
  colours of its own. Rocks change in late autumn and early spring now, as BSG has them.
- The season textures this game version no longer has now come with the mod (the download is about 340 MB). Each season's
  ground is BSG's own now; 1.0.0 made its own version from your game files, which was off, in winter most of all.
- The ground is drawn with BSG's own settings for each season: in winter the snow's picture lies about twice as large as
  with autumn's, which 1.0.0 used all year.
- Earth slopes and swamps have BSG's own pictures in every season. They stayed autumn in late autumn and both springs.
- Distant trees use BSG's own pictures for each season too, from SPT 4.1. They are bare or thin in winter and early spring
  now, and dead bushes stay brown. 1.0.0 only gave autumn's trees another colour.
- Nothing is painted or recoloured by the mod any more. In winter, dry grass, dry brush, the slopes and the tops of rocks
  look as BSG left them, with BSG's snow layer on top where it has one.
- Summer: some pines are brownish again, as the game has them. 1.0.0 took nearly all of that tint out.
- Winter: bark, pine needles, dandelions and some grasses were 10 to 20 % too dark. They have SPT 4.1's winter colours now.
  Bark is right in summer too, and birch bark in both springs.
- Winter and early spring: the snow on the ground, roofs, cars, rocks and roads is BSG's own now. Their snow shader is still in the game
  but never runs; the mod runs it with the textures and numbers SPT 4.1 has saved for it. 1.0.0 had a version of its own,
  which also dusted trees, bushes and grass. Those have winter pictures and get no extra layer. `snow.amount` is 1 by
  default now: as much as BSG's winter.
- Winter: the deep snow piles are gone, on Woods, Customs, Shoreline, Interchange, Lighthouse and Reserve. 1.0.0 switched
  them on, but BSG has them off in SPT 4.1's winter and in this game version. They are solid and the bots' paths run on
  the ground under them (up to 1.8 m deep on Woods), so bots bounced on them or stood buried in them. They also lay over
  a few containers and hidden stashes.
- Fixed a crash as a raid ends, on the way back to the menu. The mod had the game refresh its distant trees while the map
  was being taken down. They get their own pictures back without that now.
- Winter and early spring: no snow layer on Shoreline's swamps, as BSG has it: in winter they have a frosty picture of their
  own, with dark open patches. Their surface isn't water to the game, so the
  mod's mask for water missed it.
- Winter: the snow no longer turns dark and shiny while it snows. The game's rain wetting ran on top of it; SPT 4.1's winter has
  it off. In early spring, rain wets the ground but not the snow lying on it, as in SPT 4.1.
- Streets and Ground Zero: the grass has its own colours in summer, late autumn and both springs, as BSG set it there. It had the
  other maps' colours.
- The mod no longer makes textures on your PC. If a season's file is missing, that part stays autumn.

Tested in raids: winter on Shoreline and Woods in one session, summer on Streets, winter on Factory by day and night, and early
spring on Factory. Late autumn, spring and Fika co-op haven't been played on this version yet.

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
