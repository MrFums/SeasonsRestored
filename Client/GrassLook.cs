using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using RenderStackStructure.DetailsStructure;
using UnityEngine;

namespace SeasonsRestored.Client
{
    // SPT 5.0: the grass blades and small weeds in every season but autumn.
    //
    // EFT 1.3.5 draws them with its own RenderStack "Details" feature (GPUInstancer is no longer used for them). Each
    // map's DetailsCollectionAuthoringRs holds a DetailCollection of up to a few hundred DetailFoliagePrototype assets:
    // a picture, a normal map, a healthy and a dry colour, the wind's tint. On 1.3.5 all of them are saved with the
    // _autumn pictures and 4.1's autumn colours. The feature reads them once, as it is built for the map:
    //   DetailsProfile.CreateInternal -> new Details -> DetailsCollectionAuthoringRs.ResolveCurrent
    //     -> DetailCollectionValidator.Validate -> DetailsResources (pictures sorted by size and format into arrays)
    //
    // So the prototypes are changed before that: as the map's collection wakes, and again (nothing left to do, as a
    // rule) as the feature is built. The pictures are the game's own: every season's are still in StreamingAssets, one
    // small bundle each. The colours are 4.1's (its SeasonsGrass assets and terrain prototypes).
    //
    // Which season: Looks.Wanted; for Look.Game the game's own is put back.
    // Any failure: logged once, that grass (or all of it) keeps the game's autumn.
    internal static class GrassLook
    {
        private sealed class Original
        {
            internal DetailFoliagePrototype Prototype;
            internal Texture2D Albedo;
            internal Texture2D Normal;
            internal Color Healthy;
            internal Color Dry;
            internal Color Wind;
        }

        private static readonly string Bundles = Path.Combine(BepInEx.Paths.GameRootPath, "EscapeFromTarkov_Data", "StreamingAssets", "Windows");

        private static readonly string[] Folders =
        {
            "assets/content/location_objects/02_custom/fbx/_outdoor/_nature/grass",
            "assets/content/location_objects/city_old/mesh/grass from cw",
            "assets/content/rock and boulders3/origin/grass",
        };

        // summer's picture isn't always the autumn one's name without its ending
        private static readonly Dictionary<string, string> SummerNames = new Dictionary<string, string>
        {
            { "grass1_1_d", "grass1_1" },
            { "grass_02_512_d", "grass_02_512" },
            { "grass_cut_dry_n", "grass_cut_n" },
        };

        // healthy and dry colour of each grass in 4.1's summer
        private static readonly Dictionary<string, (Color Healthy, Color Dry)> SummerColors = new Dictionary<string, (Color, Color)>
        {
            { "field_grass_d", (C(1f, 1f, 1f), C(0.858f, 1f, 0.743f)) },
            { "grass2_d", (C(1f, 1f, 1f), C(1f, 0.975f, 0.735f)) },
            { "grass3_d", (C(0.931f, 1f, 0.184f), C(0.896f, 0.771f, 0.047f)) },
            { "grass4_d", (C(0.986f, 0.993f, 0.956f), C(0.582f, 0.647f, 0.509f)) },
            { "grass5_d", (C(1f, 1f, 1f), C(1f, 0.935f, 0.794f)) },
            { "grass5_512_d", (C(1f, 1f, 1f), C(1f, 0.983f, 0.824f)) },
            { "grass6_d", (C(1f, 1f, 1f), C(1f, 0.98f, 0.787f)) },
            { "grass6_d_02", (C(1f, 1f, 1f), C(1f, 0.98f, 0.787f)) },
            { "grass_02_512_d", (C(0.699f, 0.824f, 0.533f), C(1f, 1f, 1f)) },
            { "grass_02_d", (C(0.699f, 0.824f, 0.533f), C(1f, 1f, 1f)) },
            { "grass_2_roma", (C(0.522f, 0.407f, 0.303f), C(0.788f, 0.816f, 0.66f)) },
            { "grass_new_1_d", (C(1f, 1f, 1f), C(0.573f, 0.625f, 0.524f)) },
            { "grass_new_2_d", (C(0.868f, 0.83f, 0.708f), C(0.62f, 0.654f, 0.524f)) },
            { "grass_new_3_d", (C(0.916f, 1f, 0.868f), C(0.962f, 1f, 0.89f)) },
            { "t_krapivalittle_a", (C(0.385f, 0.449f, 0.369f), C(0.779f, 0.824f, 0.654f)) },
            { "t_whitgrass_a", (C(0.779f, 0.797f, 0.797f), C(0.816f, 0.767f, 0.66f)) },
            { "grass11", (C(1f, 1f, 1f), C(0.765f, 0.765f, 0.765f)) },
            { "grass1_1_d", (C(0.811f, 0.83f, 0.817f), C(0.821f, 0.792f, 0.461f)) },
            { "grass_cut_dry", (C(1f, 1f, 1f), C(0.86f, 0.867f, 0.867f)) },
            { "romashka", (C(0.513f, 0.772f, 0.477f), C(0.824f, 0.79f, 0.466f)) },
        };

        // Streets and Ground Zero have the same two kinds of grass with colours of their own (4.1's GrassInitialization):
        // one for autumn, late autumn and spring, which the game has saved; none in winter and early spring.
        private static readonly Color City = C(0.933f, 0.761f, 0.431f);
        private static readonly Dictionary<string, (Color Healthy, Color Dry)> CitySummer = new Dictionary<string, (Color, Color)>
        {
            { "grass_new_1_d", (C(1f, 0.616f, 0.2f), C(1f, 0.941f, 0.078f)) },
            { "grass_new_2_d", (C(1f, 1f, 1f), C(0.475f, 0.561f, 0.357f)) },
        };

        // The same in late autumn and both springs, but for a few kinds with fresher colours in spring. The last is the wind's.
        private static readonly (Color Healthy, Color Dry, Color Wind) Bare = (C(0.851f, 0.851f, 0.851f), C(0.749f, 0.651f, 0.439f), C(0.651f, 0.651f, 0.651f));
        private static readonly (Color Healthy, Color Dry, Color Wind) Fresh = (C(0.686f, 0.749f, 0.651f), C(0.961f, 1f, 0.729f), C(0.698f, 0.6f, 0.502f));
        private static readonly HashSet<string> FreshInEarlySpring = new HashSet<string> { "field_grass_d", "t_krapivalittle_a", "t_whitgrass_a", "grass11", "grass1_1_d" };

        // the game's own values, by prototype; the assets can outlive a raid
        private static readonly Dictionary<IntPtr, Original> Originals = new Dictionary<IntPtr, Original>();
        private static readonly Dictionary<string, Texture2D> Pictures = new Dictionary<string, Texture2D>();
        private static readonly HashSet<string> Said = new HashSet<string>();
        private static Look _now = Look.Game;
        private static int _changed, _kinds, _built;

        internal static void Patch(Harmony harmony)
        {
            var hooks = new Dictionary<MethodBase, string>();
            Find(hooks, typeof(DetailsCollectionAuthoringRs), nameof(DetailsCollectionAuthoringRs.OnEnable), nameof(AwakePrefix));
            Find(hooks, typeof(DetailsProfile), nameof(DetailsProfile.CreateInternal), nameof(BuildPrefix));
            if (hooks.Count == 0)
            {
                return;
            }

            var shared = Folded.Shared(new List<MethodBase>(hooks.Keys), out var said);
            if (shared.Count > 0)
            {
                Plugin.Log.LogWarning($"Season grass: not patched: {said}");
            }

            foreach (var hook in hooks)
            {
                if (shared.Contains(hook.Key))
                {
                    continue;
                }

                try
                {
                    harmony.Patch(hook.Key, prefix: new HarmonyMethod(AccessTools.Method(typeof(GrassLook), hook.Value)));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Season grass: couldn't patch {hook.Key.DeclaringType?.Name}.{hook.Key.Name}: {e.Message}");
                }
            }
        }

        private static void Find(Dictionary<MethodBase, string> hooks, Type type, string name, string prefix)
        {
            var method = AccessTools.Method(type, name);
            if (method != null)
            {
                hooks[method] = prefix;
            }
            else
            {
                Plugin.Log.LogWarning($"Season grass: {type.Name}.{name} isn't in this game build.");
            }
        }

        // Once the raid has started: what the grass was built with, for the log.
        internal static void OnRaidStart()
        {
            var want = Wanted();
            if (want == Look.Game && _now == Look.Game)
            {
                return;
            }

            Plugin.Log.LogInfo($"Season grass: {_now}, {_changed} of {_kinds} kinds changed, grass built {_built} times since"
                + (_now != want ? $"; {want} was wanted" : _built == 0 ? "; the game built it before the change, so it may not show" : "") + ".");
        }

        private static void AwakePrefix(DetailsCollectionAuthoringRs __instance)
        {
            try
            {
                Set(__instance != null ? __instance._collection : null);
            }
            catch (Exception e)
            {
                Once("awake", $"Season grass: failed, the game's own stays: {e}");
            }
        }

        private static void BuildPrefix()
        {
            try
            {
                var source = DetailsCollectionAuthoringRs.ResolveCurrent();
                var collection = source != null ? source._collection : null;
                if (collection != null)
                {
                    Set(collection);
                    _built++;
                }
            }
            catch (Exception e)
            {
                Once("build", $"Season grass: failed, the game's own stays: {e}");
            }
        }

        private static Look Wanted()
        {
            return Looks.Wanted;
        }

        private static void Set(DetailCollection collection)
        {
            var prototypes = collection != null ? collection._prototypes : null;
            if (prototypes == null || prototypes.Length == 0)
            {
                return;
            }

            foreach (var gone in new List<KeyValuePair<IntPtr, Original>>(Originals))
            {
                if (gone.Value.Prototype == null)
                {
                    Originals.Remove(gone.Key); // an earlier raid's map, unloaded
                }
            }

            Raid.EnsureSettings();
            var look = Wanted();
            int kinds = 0, changed = 0, news = 0;
            for (var i = 0; i < prototypes.Length; i++)
            {
                var prototype = prototypes[i] != null ? prototypes[i].TryCast<DetailFoliagePrototype>() : null;
                if (prototype == null)
                {
                    continue; // stones and other solid details
                }

                kinds++;
                try
                {
                    if (Set(prototype, look, ref news))
                    {
                        changed++;
                    }
                }
                catch (Exception e)
                {
                    PutBack(prototype);
                    Once("kind", $"Season grass: {prototype.name} stays as it is: {e.Message}");
                }
            }

            // The feature throws on a collection that doesn't validate, and there'd be no grass at all.
            if (changed > 0)
            {
                var report = DetailCollectionValidator.Validate(collection);
                if (report != null && report.HasErrors)
                {
                    Plugin.Log.LogWarning($"Season grass: the game wouldn't take the {look} grass, its own stays: {report.ErrorText}");
                    for (var i = 0; i < prototypes.Length; i++)
                    {
                        PutBack(prototypes[i] != null ? prototypes[i].TryCast<DetailFoliagePrototype>() : null);
                    }

                    changed = 0;
                    look = Look.Game;
                }
            }

            if (news > 0)
            {
                _built = 0;
                Plugin.Log.LogInfo($"Season grass: {look} on {changed} of {kinds} kinds of grass ({Pictures.Count} pictures loaded).");
            }

            _now = look;
            _changed = changed;
            _kinds = kinds;
        }

        // true: the prototype has this season's picture now
        private static bool Set(DetailFoliagePrototype prototype, Look look, ref int news)
        {
            Originals.TryGetValue(prototype.Pointer, out var original);
            if (look == Look.Game)
            {
                if (original != null)
                {
                    PutBack(prototype);
                    news++;
                }

                return false;
            }

            var own = original != null ? original.Albedo : prototype._albedo;
            var key = own != null ? BaseName(own.name) : null;
            if (key == null)
            {
                return false;
            }

            var albedo = Picture(key, look);
            if (albedo == null)
            {
                return false;
            }

            if (original == null)
            {
                original = new Original
                {
                    Prototype = prototype,
                    Albedo = own,
                    Normal = prototype._normalMap,
                    Healthy = prototype._healthyColor,
                    Dry = prototype._dryColor,
                    Wind = prototype._windWaveTintColor,
                };
                Originals[prototype.Pointer] = original;
            }

            var normalKey = original.Normal != null ? BaseName(original.Normal.name) : null;
            var normal = normalKey != null ? Picture(normalKey, look) : null;
            Color healthy = Color.white, dry = Color.white, wind = Color.white;
            if (CitySummer.TryGetValue(key, out var city) && Same(original.Healthy, City) && Same(original.Dry, City))
            {
                wind = original.Wind;
                if (look == Look.Summer)
                {
                    (healthy, dry) = city;
                }
                else if (look is Look.Spring or Look.LateAutumn)
                {
                    healthy = dry = City;
                }
            }
            else if (look == Look.Summer)
            {
                wind = original.Wind;
                if (SummerColors.TryGetValue(key, out var colors))
                {
                    healthy = colors.Healthy;
                    dry = colors.Dry;
                }
            }
            else if (look != Look.Winter)
            {
                var fresh = look == Look.EarlySpring ? FreshInEarlySpring.Contains(key) : look == Look.Spring && key == "grass1_1_d";
                (healthy, dry, wind) = fresh ? Fresh : Bare;
            }

            if (prototype._albedo == null || prototype._albedo.Pointer != albedo.Pointer)
            {
                news++;
            }

            prototype._albedo = albedo;
            prototype._normalMap = normal != null ? normal : original.Normal;
            prototype._healthyColor = Alpha(healthy, original.Healthy);
            prototype._dryColor = Alpha(dry, original.Dry);
            prototype._windWaveTintColor = Alpha(wind, original.Wind);
            return true;
        }

        private static bool Same(Color a, Color b) =>
            Math.Abs(a.r - b.r) < 0.01f && Math.Abs(a.g - b.g) < 0.01f && Math.Abs(a.b - b.b) < 0.01f;

        private static void PutBack(DetailFoliagePrototype prototype)
        {
            if (prototype == null || !Originals.TryGetValue(prototype.Pointer, out var original) || original.Albedo == null)
            {
                return;
            }

            prototype._albedo = original.Albedo;
            prototype._normalMap = original.Normal;
            prototype._healthyColor = original.Healthy;
            prototype._dryColor = original.Dry;
            prototype._windWaveTintColor = original.Wind;
            Originals.Remove(prototype.Pointer);
        }

        private static readonly string[] Endings = { "_autumn_late", "_spring_early", "_autumn", "_spring", "_summer", "_winter" };

        // "grass01_Atlas_Autumn" -> "grass01_atlas"; null when the name has no season ending
        private static string BaseName(string name)
        {
            var lower = (name ?? "").ToLowerInvariant();
            foreach (var s in Endings)
            {
                if (lower.EndsWith(s, StringComparison.Ordinal) && lower.Length > s.Length)
                {
                    return lower.Substring(0, lower.Length - s.Length);
                }
            }

            return null;
        }

        // the season's picture (or normal map) from the game's own bundles, kept between raids; null: there is none
        private static Texture2D Picture(string key, Look look)
        {
            string name;
            if (look != Look.Summer)
            {
                name = key + look switch
                {
                    Look.Winter => "_winter",
                    Look.Spring => "_spring",
                    Look.EarlySpring => "_spring_early",
                    _ => "_autumn_late",
                };
            }
            else if (!SummerNames.TryGetValue(key, out name))
            {
                name = key;
            }

            if (Pictures.TryGetValue(name, out var have))
            {
                if (have != null)
                {
                    return have;
                }

                if (Said.Contains("picture:" + name))
                {
                    return null;
                }
            }

            Texture2D found = null;
            AssetBundle bundle = null;
            try
            {
                foreach (var folder in Folders)
                {
                    var path = Path.Combine(Bundles, folder, name);
                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    bundle = AssetBundle.LoadFromFile(path);
                    if (bundle == null)
                    {
                        break; // the game has it open itself
                    }

                    foreach (var asset in bundle.LoadAllAssets())
                    {
                        var texture = asset != null ? asset.TryCast<Texture2D>() : null;
                        if (texture != null && string.Equals(texture.name, name, StringComparison.OrdinalIgnoreCase))
                        {
                            found = texture;
                            found.hideFlags = HideFlags.DontUnloadUnusedAsset;
                        }
                    }

                    break;
                }
            }
            catch (Exception e)
            {
                Once("bundle", $"Season grass: can't load {name}: {e.Message}");
            }
            finally
            {
                if (bundle != null)
                {
                    bundle.Unload(false);
                }
            }

            Pictures[name] = found;
            if (found == null)
            {
                Said.Add("picture:" + name); // some normal maps have none for the season: the autumn one fits
            }

            return found;
        }

        private static Color Alpha(Color color, Color from)
        {
            return new Color(color.r, color.g, color.b, from.a);
        }

        private static Color C(float r, float g, float b)
        {
            return new Color(r, g, b, 1f);
        }

        private static void Once(string key, string message)
        {
            if (Said.Add(key))
            {
                Plugin.Log.LogWarning(message);
            }
        }
    }
}
