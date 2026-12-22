using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeasonsRestored.Client
{
    // The colour a leaf material multiplies its picture with. 1.3.5 bakes one autumn orange (1, 0.616, 0) into every
    // leaf material: it takes all blue out, so even a snowy or a green picture comes out orange. 4.1 changed it with the
    // season: white in winter, a light grey on every tree and plant in both springs, a darker orange in late autumn, and in
    // summer the values below (all read from 4.1's own materials).
    internal static class SeasonColors
    {
        // summer, "texture without season|material", then "texture" alone; an orange one not listed gets white
        private static readonly Dictionary<string, Color> Summer = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "fern01_atlas", C(0.516f, 0.662f, 0.535f) },
            { "tree01_atlas|Leaves_0_leaf", C(0.801f, 0.719f, 0.719f) },
            { "tree01_atlas|Leaves_1", C(0.801f, 0.719f, 0.719f) },
            { "tree01_atlas|Leaves_2", C(0.801f, 0.719f, 0.719f) },
            { "plant_wolf01_atlas", C(0.919f, 0.919f, 0.919f) },
            { "salvia01_atlas", C(0.853f, 0.853f, 0.853f) },
            { "grass01_atlas", C(0.75f, 0.711f, 0.711f) },
            { "grass03_atlas", C(0.941f, 0.837f, 0.837f) },
            { "grass_last_d|Leaves_2", C(0.813f, 0.853f, 0.79f) },
            { "camomile01_atlas|camomile01", C(0.816f, 0.816f, 0.816f) },
            { "camomile01_atlas|camomile01_lod", C(0.926f, 0.926f, 0.926f) },
            { "chamaenerion01_atlas|chamaenerion", C(1f, 1f, 1f) },
            { "chamaenerion01_atlas|chamaenerion_lod", C(0.559f, 0.559f, 0.559f) },
            { "oduvanchik01_atlas", C(0.735f, 0.735f, 0.735f) },
            { "pine01_atlas", C(0.845f, 1f, 0.816f) },
        };

        private static readonly HashSet<string> Barks = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "americanhollybark", "greenashbark", "chamaenerion01_atlas", "camomile01_atlas", "grass_last_d",
        };

        // The colour for a leaf material whose picture was just changed; false: leave the one it has.
        internal static bool Leaves(Look look, string texture, string material, Color now, out Color wanted)
        {
            wanted = Color.white;
            var orange = IsAutumn(now);
            if (look is Look.Spring or Look.EarlySpring && !texture.StartsWith("privet_hedge", StringComparison.OrdinalIgnoreCase)
                && (orange || Summer.ContainsKey(texture) || Barks.Contains(texture)))
            {
                wanted = C(0.784f, 0.784f, 0.784f);
            }
            else if (look == Look.LateAutumn)
            {
                if (!orange)
                {
                    return false;
                }

                wanted = texture.StartsWith("privet_hedge_2", StringComparison.OrdinalIgnoreCase) ? C(0.745f, 0.548f, 0.12f)
                    : texture.StartsWith("privet_hedge", StringComparison.OrdinalIgnoreCase) ? C(0.896f, 0.635f, 0.059f)
                    : C(0.631f, 0.388f, 0f);
            }
            else if (look == Look.Summer)
            {
                // an instance is called "Leaves_1 (Instance)"
                var name = (material ?? "").Replace(" (Instance)", "");
                if (!Summer.TryGetValue(texture + "|" + name, out wanted) && !Summer.TryGetValue(texture, out wanted))
                {
                    wanted = Color.white;
                    if (!orange)
                    {
                        return false;
                    }
                }
            }
            else if (!orange)
            {
                return false;
            }

            wanted.a = now.a; // some of these shaders use it for something else
            return true;
        }

        private static bool IsAutumn(Color c)
        {
            return c.r > 0.95f && c.g > 0.55f && c.g < 0.68f && c.b < 0.02f;
        }

        private static Color C(float r, float g, float b)
        {
            return new Color(r, g, b, 1f);
        }
    }
}
