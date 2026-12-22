using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JBooth.MicroSplat;
using UnityEngine;

namespace SeasonsRestored.Client
{
    // SPT 5.0: summer ground on the terrain maps (Customs, Woods, Shoreline, Interchange, Reserve, Lighthouse).
    //
    // Every one of those maps' MicroSplatTerrain components is saved pointing at one shared set in sharedassets17:
    // templateMaterial MicroSplat_HQ_summer, keywordSO MicroSplat_HQ_summer_keywords, propData
    // MicroSplat_HQ_summer_propdata, and SeasonsMaterials AllSeasonsMaterials. On 1.3.5 all six season slots of
    // AllSeasonsMaterials hold the Autumn set, so the game's own season step always puts autumn on:
    //   MicroSplatTerrain.Awake -> ApplySeasonMaterial (fields from SeasonsMaterials.Get(currentSeason, currentQuality))
    //     -> UnloadUnusedSeasonMaterials (empties the shared AllSeasonsMaterials) -> Resources.UnloadUnusedAssets
    //   SeasonsMaterialsTerrain.Apply(season) -> per terrain ApplySeasonMaterial + Sync, then Dispose + UnloadUnusedAssets
    // ApplySeasonMaterial (native, 2 direct callers, not folded) only copies the chosen set's material, keywords and
    // propdata into templateMaterial / keywordSO / propData; Sync then builds the terrain's material from them.
    //
    // So in a summer-like raid: a prefix on ApplySeasonMaterial keeps (or puts back) the summer set the terrain was
    // saved with, and skips the game's pick. The summer set stays referenced by each terrain's fields, so the game's
    // UnloadUnusedAssets frees autumn instead. There is only an HQ summer set: low/normal texture quality gets it too
    // (1024 px arrays in place of 512/256 px autumn ones; about 34 MB of GPU memory against about 9 / 2 MB).
    // Anything missing or unexpected: logged once, the game's own step runs.
    internal static class SummerTerrain
    {
        // set before the raid's scenes load: true in summer. The other seasons' ground comes from their packs (SeasonLook).
        internal static bool Wanted;

        private static Material _material;
        private static MicroSplatKeywords _keywords;
        private static MicroSplatPropData _propData;
        private static bool _patched;
        private static bool _saidMissing;
        private static bool _saidError;
        private static readonly HashSet<IntPtr> _said = new();

        internal static void Patch(Harmony harmony)
        {
            try
            {
                var target = AccessTools.Method(typeof(MicroSplatTerrain), nameof(MicroSplatTerrain.ApplySeasonMaterial));
                if (target == null)
                {
                    Plugin.Log.LogWarning("Summer ground: MicroSplatTerrain.ApplySeasonMaterial isn't in this game build; the ground keeps the game's season.");
                    return;
                }

                var shared = Folded.Shared(new List<MethodBase> { target }, out var said);
                if (shared.Contains(target))
                {
                    Plugin.Log.LogWarning($"Summer ground: not patched, {said}");
                    return;
                }

                harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(SummerTerrain), nameof(ApplyPrefix))));
                _patched = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Summer ground: couldn't patch MicroSplatTerrain.ApplySeasonMaterial: {e.Message}");
            }
        }

        // Once the raid has started: puts summer on any terrain that still has another season (Wanted set late, or
        // a terrain that woke before the patch), and logs what each terrain draws with.
        internal static void OnRaidStart()
        {
            if (!_patched)
            {
                return;
            }

            try
            {
                var terrains = UnityEngine.Object.FindObjectsOfType<MicroSplatTerrain>();
                if (terrains == null || terrains.Length == 0)
                {
                    return;
                }

                var parts = new List<string>();
                foreach (var terrain in terrains)
                {
                    if (terrain == null)
                    {
                        continue;
                    }

                    if (Wanted && Seasonal(terrain) && !IsSummer(terrain.templateMaterial) && Have())
                    {
                        Put(terrain);
                        terrain.Sync();
                    }

                    parts.Add($"{terrain.name}: {Name(terrain.templateMaterial)}, draws {Drawn(terrain)}");
                }

                Plugin.Log.LogInfo($"Summer ground {(Wanted ? "on" : "off")}: {string.Join("; ", parts)}.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Summer ground at raid start: {e.Message}");
            }
        }

        // MicroSplatTerrain.ApplySeasonMaterial: false = the summer set is on, skip the game's pick
        private static bool ApplyPrefix(MicroSplatTerrain __instance)
        {
            try
            {
                if (__instance is null)
                {
                    return true;
                }

                Raid.EnsureSettings();
                if (!Wanted)
                {
                    return true; // and the summer set isn't held on to: the game frees it
                }

                // The first call (from Awake) comes before the game's pick, so the terrain still holds the set it was
                // saved with: remember it if it's summer.
                Remember(__instance);
                if (!Seasonal(__instance))
                {
                    return true;
                }

                if (!Have())
                {
                    if (!_saidMissing)
                    {
                        _saidMissing = true;
                        Plugin.Log.LogWarning($"Summer ground: no summer terrain material found (terrain {__instance.name} holds {Name(__instance.templateMaterial)}); the ground keeps the game's season.");
                    }

                    return true;
                }

                Put(__instance);
                if (_said.Add(__instance.Pointer))
                {
                    Plugin.Log.LogInfo($"Summer ground: {__instance.name} gets {Name(_material)} ({Name(_keywords)}, {Name(_propData)}).");
                }

                return false;
            }
            catch (Exception e)
            {
                if (!_saidError)
                {
                    _saidError = true;
                    Plugin.Log.LogWarning($"Summer ground: {e.Message}; the ground keeps the game's season.");
                }

                return true;
            }
        }

        // The raid is over: the next map brings its own.
        internal static void Forget()
        {
            Wanted = false;
            _material = null;
            _keywords = null;
            _propData = null;
            _said.Clear();
        }

        private static void Remember(MicroSplatTerrain terrain)
        {
            var material = terrain.templateMaterial;
            if (!IsSummer(material))
            {
                return;
            }

            var keywords = terrain.keywordSO;
            var propData = terrain.propData;
            if (keywords == null || propData == null)
            {
                return;
            }

            // keep the best quality seen (1.3.5 only has HQ)
            if (Have() && Quality(_material.name) <= Quality(material.name))
            {
                return;
            }

            _material = material;
            _keywords = keywords;
            _propData = propData;
        }

        private static void Put(MicroSplatTerrain terrain)
        {
            terrain.templateMaterial = _material;
            terrain.keywordSO = _keywords;
            terrain.propData = _propData;
        }

        // all three still loaded (Unity's own null check: an unloaded asset's wrapper stays non-null in C#)
        private static bool Have()
        {
            return _material != null && _keywords != null && _propData != null;
        }

        // a terrain that follows the seasons: it has a season set, or a season material on
        private static bool Seasonal(MicroSplatTerrain terrain)
        {
            if (terrain.SeasonsMaterials != null)
            {
                return true;
            }

            var name = terrain.templateMaterial != null ? terrain.templateMaterial.name : null;
            return name != null && name.StartsWith("MicroSplat_", StringComparison.Ordinal) && Quality(name) < 3;
        }

        private static bool IsSummer(Material material)
        {
            return material != null && material.name is { } name && name.StartsWith("MicroSplat_", StringComparison.Ordinal) && name.EndsWith("_summer", StringComparison.Ordinal);
        }

        // 0 HQ, 1 NQ, 2 LQ, 3 not a MicroSplat season material
        private static int Quality(string name)
        {
            if (name.StartsWith("MicroSplat_HQ_", StringComparison.Ordinal))
            {
                return 0;
            }

            if (name.StartsWith("MicroSplat_NQ_", StringComparison.Ordinal))
            {
                return 1;
            }

            return name.StartsWith("MicroSplat_LQ_", StringComparison.Ordinal) ? 2 : 3;
        }

        private static string Name(UnityEngine.Object o)
        {
            return o == null ? "none" : o.name;
        }

        // the diffuse array of the material the terrain really draws with (its MicroSplat instance)
        private static string Drawn(MicroSplatTerrain terrain)
        {
            try
            {
                var drawn = terrain.terrain != null ? terrain.terrain.materialTemplate : null;
                if (drawn == null)
                {
                    return "no material";
                }

                return drawn.HasTexture("_Diffuse") ? Name(drawn.GetTexture("_Diffuse")) : "no _Diffuse";
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }
    }
}
