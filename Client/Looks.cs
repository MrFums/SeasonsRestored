using System;

namespace SeasonsRestored.Client
{
    // The looks a map can have. Game is what 1.3.5 always shows: autumn.
    internal enum Look
    {
        Game,
        Winter,
        Summer,
        Spring,
        EarlySpring,
        LateAutumn,
    }

    // Every season's trees, plants and ground on the loaded map (see SeasonLook). Summer's ground is SummerTerrain's,
    // the grass blades of all of them GrassLook's. One season's textures are in memory at a time.
    internal static class Looks
    {
        private static readonly SeasonLook[] All =
        {
            new SeasonLook(Look.Winter, "winter"),
            new SeasonLook(Look.Summer, "summer"),
            new SeasonLook(Look.Spring, "spring"),
            new SeasonLook(Look.EarlySpring, "spring_early"),
            new SeasonLook(Look.LateAutumn, "autumn_late"),
        };

        private static SeasonLook _on;

        // the raid's look, as set when it loaded
        internal static Look Wanted;

        // which look a server season (EFT's ESeason) gets; storm is a winter event with weather of its own
        internal static Look For(int season)
        {
            return season switch
            {
                0 => Look.Summer,
                2 => Look.Winter,
                3 => Look.Spring,
                4 => Look.LateAutumn,
                5 => Look.EarlySpring,
                _ => Look.Game,
            };
        }

        // once, as the plugin loads
        internal static void Load()
        {
            foreach (var look in All)
            {
                look.Load(look.DefaultPath);
            }
        }

        internal static void Apply()
        {
            foreach (var look in All)
            {
                if (look.Season != Wanted)
                {
                    // textures of an earlier raid, or of the season the raid turned out not to have
                    look.Restore(release: Wanted != Look.Game);
                    continue;
                }

                if (look.Available)
                {
                    _on = look;
                    look.Apply();
                }
            }

            SeasonLook.RefreshTrees();
        }

        // the raid is over: the game's own look back, the textures kept for the next raid
        internal static void Restore()
        {
            var on = _on;
            _on = null;
            on?.Restore(raidOver: true);
        }
    }
}
