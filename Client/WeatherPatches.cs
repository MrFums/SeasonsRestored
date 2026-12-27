using System;
using System.Collections.Generic;
using System.Reflection;
using EFT.CameraControl;
using EFT.Weather;
using HarmonyLib;
using UnityEngine;

namespace SeasonsRestored.Client
{
    // The game's weather, as it is drawn each frame (game 1.3.5):
    // - WeatherControllerRs.ControlScattering(fog): the weather's fog, into the RenderStack's scattering fog.
    // - PrecipitationController.ControlRain(.., rain, .., cloudiness, ..): the rain falling and on the ground; it calls
    //   ControlSnow(rain) itself, which drives the falling snow (the camera's "Snowfall" SnowFlakes, off unless winter).
    // - PrecipitationController.ApplySurfaceSnow(winter): puddle ripples or snow ripples.
    // - WettingController.SetWetting(wetting): how wet the ground and everything on it is drawn. Dry in winter, or the
    //   snow would turn dark and shiny as it snows (SPT 4.1's winter switches its WetRenderer off).
    // With snow on, the rain is taken away and given to the snow instead.
    internal static class WeatherPatches
    {
        internal static PrecipitationController Precipitation;
        internal static float Snowfall;
        private const float FactorySnowfall = 0.5f;
        internal static float LastFog = -1f, LastRain = -1f, LastCloudiness;

        internal static void Apply(Harmony harmony)
        {
            var targets = new List<(MethodBase Method, string Prefix)>();
            Add(targets, typeof(WeatherControllerRs), "ControlScattering", nameof(ScatteringPrefix));
            Add(targets, typeof(PrecipitationController), "ControlRain", nameof(RainPrefix));
            Add(targets, typeof(PrecipitationController), "ControlSnow", nameof(SnowPrefix));
            Add(targets, typeof(PrecipitationController), "ApplySurfaceSnow", nameof(SurfaceSnowPrefix));
            Add(targets, typeof(WettingController), "SetWetting", nameof(WettingPrefix));

            var methods = new List<MethodBase>();
            foreach (var target in targets)
            {
                methods.Add(target.Method);
            }

            var shared = Folded.Shared(methods, out var said);
            if (shared.Count > 0 && !string.IsNullOrEmpty(said))
            {
                Plugin.Log.LogInfo(said);
            }

            foreach (var target in targets)
            {
                var name = target.Method.DeclaringType?.Name + "." + target.Method.Name;
                if (shared.Contains(target.Method))
                {
                    Plugin.Log.LogWarning($"{name} shares its code with other methods in this game build; not patched.");
                    continue;
                }

                try
                {
                    harmony.Patch(target.Method, new HarmonyMethod(AccessTools.Method(typeof(WeatherPatches), target.Prefix)));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"{name} couldn't be patched: {e.Message}");
                }
            }
        }

        private static void Add(List<(MethodBase, string)> targets, Type type, string name, string prefix)
        {
            var method = AccessTools.Method(type, name);
            if (method == null)
            {
                Plugin.Log.LogWarning($"{type.Name}.{name} not found in this game build; that part of SeasonsRestored is off.");
                return;
            }

            targets.Add((method, prefix));
        }

        private static void ScatteringPrefix(ref float fog)
        {
            LastFog = fog;
            fog *= Plugin.FogStrength.Value;
        }

        private static void RainPrefix(PrecipitationController __instance, ref float rain, float cloudiness)
        {
            Precipitation = __instance;
            LastRain = rain;
            LastCloudiness = cloudiness;
            if (Raid.SnowOn)
            {
                // as hard as it would have rained; Factory's own winter always has the same snow falling (seen in SPT 4.1)
                var fall = Raid.OnFactory ? FactorySnowfall : rain * Raid.RainVisual;
                Snowfall = Mathf.Clamp01(fall * Plugin.SnowfallStrength.Value);
                rain = 0f;
                return;
            }

            rain = Mathf.Clamp01(rain * Raid.RainVisual * Plugin.RainStrength.Value);
        }

        private static void SnowPrefix(PrecipitationController __instance, ref float precipitation)
        {
            Precipitation = __instance;
            if (Raid.SnowOn)
            {
                precipitation = Snowfall;
            }
        }

        private static void WettingPrefix(ref float wetting)
        {
            if (Raid.SnowOn)
            {
                wetting = 0f;
            }
        }

        private static void SurfaceSnowPrefix(PrecipitationController __instance, ref bool winter)
        {
            Precipitation = __instance;
            if (Raid.SnowOn)
            {
                winter = true;
            }
        }
    }
}
