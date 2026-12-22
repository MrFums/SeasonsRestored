using System;
using System.Collections.Generic;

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
        // trees, bushes and small plants
        private static readonly string[] Plants = { "_MainTex", "_BumpMap", "_DetailTex", "_MainTexArray", "_NormalMapArray" };

        // painted ground and slopes with grass in them (Streets, Ground Zero, Lighthouse, Shoreline's swamp...)
        private static readonly string[] Ground =
        {
            "_MainTex0", "_MainTex1", "_MainTex2", "_BumpMap0", "_BumpMap1", "_BumpMap2", "_BaseAlbedoASmoothness", "_BaseNormalMap",
        };

        private static readonly SeasonLook[] All =
        {
            // winter also has the tops of rocks
            new SeasonLook(Look.Winter, "winter", Slots("_TopAlbedoASmoothness", "_TopNormalMap"), GameTextures.Winter),
            new SeasonLook(Look.Summer, "summer", Slots("_TopNormalMap", "_SpecMap"), GameTextures.Summer),
            new SeasonLook(Look.Spring, "spring", Slots(), GameTextures.Spring),
            new SeasonLook(Look.EarlySpring, "spring_early", Slots(), GameTextures.EarlySpring),
            new SeasonLook(Look.LateAutumn, "autumn_late", Slots(), GameTextures.LateAutumn),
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
            var missing = new List<SeasonLook>();
            foreach (var look in All)
            {
                if (!look.Load(look.DefaultPath) && !look.LoadMade())
                {
                    missing.Add(look);
                }
            }

            if (missing.Count == 0 || !GameTextures.Present)
            {
                return;
            }

            // one after the other, in the background
            System.Threading.Tasks.Task.Run(() =>
            {
                foreach (var look in missing)
                {
                    look.Make();
                }
            });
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
        }

        // the raid is over: the game's own look back, the textures kept for the next raid
        internal static void Restore()
        {
            var on = _on;
            _on = null;
            on?.Restore();
        }

        private static string[] Slots(params string[] more)
        {
            var slots = new List<string>(Plants);
            slots.AddRange(Ground);
            slots.AddRange(more);
            return slots.ToArray();
        }
    }
}
