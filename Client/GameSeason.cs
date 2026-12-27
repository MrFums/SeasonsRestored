using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace SeasonsRestored.Client
{
    // The game's own seasons, let loose. The game still has everything BSG made for them: snow crunching under the boots
    // (and leaves, and mud), the sound of falling snow in place of rain, winter's wind and birds, breath you can see,
    // each map's winter roofs for the snow to land on. All of it follows SeasonsController, which is given the server's
    // season as the raid starts. But every map that has seasons is also saved with a season of its own
    // (LevelSettings._timeOfYear, Autumn, with _useTimeOfYear on), and SeasonsController.Run takes that one instead.
    // So the map's season is set to the raid's just before Run reads it, and the game does the rest.
    internal static class GameSeason
    {
        internal static void Patch(Harmony harmony)
        {
            try
            {
                var target = AccessTools.Method(typeof(SeasonsController), nameof(SeasonsController.Run));
                if (target == null || Folded.Shared(new List<MethodBase> { target }, out _).Contains(target))
                {
                    Plugin.Log.LogWarning("SeasonsController.Run can't be patched in this game build: the sounds stay autumn's.");
                    return;
                }

                harmony.Patch(target, new HarmonyMethod(AccessTools.Method(typeof(GameSeason), nameof(RunPrefix))));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"SeasonsController.Run couldn't be patched, the sounds stay autumn's: {e.Message}");
            }
        }

        // season: the server's, or with Fika the host's
        private static void RunPrefix(ESeason season)
        {
            try
            {
                if (!Raid.OnSeasonalMap)
                {
                    return;
                }

                foreach (var level in UnityEngine.Object.FindObjectsOfType<LevelSettings>())
                {
                    if (level != null && level._useTimeOfYear && level._timeOfYear != season)
                    {
                        Plugin.Log.LogInfo($"The map's own season was {level._timeOfYear}, now {season}.");
                        level._timeOfYear = season;
                    }
                }

                WinterRoofs.Mend();
                Raid.GameSaysSeason((int)season);
            }
            catch (Exception e)
            {
                Raid.Fail(e);
            }
        }
    }
}
