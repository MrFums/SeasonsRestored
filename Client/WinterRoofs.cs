using System;
using RenderStackStructure.PrecipitationOcclusionStructure;
using UnityEngine;

namespace SeasonsRestored.Client
{
    // Snow lies where the game's roof map is open to the sky. Every map is saved with two sets of flat roofs for that map:
    // one for the year, and one for winter ("..._DryPlanes_Snow"), a little lower so that snow can lie on the real roofs.
    // Ground Zero's winter set has a gap over the tower with the Fusion, Olive and Oasis signs: it starts 2.7 m further in
    // than the roof beside it and stops below the top of the stairs, so there was snow inside along the west wall and on
    // the upper landings. These are the missing pieces, laid just before the game gathers the set.
    internal static class WinterRoofs
    {
        private const string Group = "Sandbox_DryPlanes_Snow"; // the same in Ground Zero, its high-level one and the tutorial
        private const string Name = "SeasonsRestored roof";

        // from x, to x, from z, to z, height: measured from the map's own walls and ceilings, with some to spare, as the
        // roof map is coarse. They end at the tower's own walls: no snow is lost outdoors.
        private static readonly float[][] Missing =
        {
            new[] { 99.8f, 102.9f, 107.2f, 179f, 33.2f }, // along the west wall: shops, lobby and the stairs by Kyshperski
            new[] { 99.8f, 107f, 167.4f, 179f, 37.6f }, // over those stairs' upper landings; the ceiling is at 38
            new[] { 130.9f, 138.6f, 97.4f, 110.4f, 40.2f }, // over the south stairs' upper landings; the ceiling is at 40.7
        };

        internal static void Mend()
        {
            try
            {
                foreach (var group in Resources.FindObjectsOfTypeAll<PrecipitationObstacleGroup>())
                {
                    if (group != null && group.name == Group && group.transform.Find(Name) == null)
                    {
                        Mend(group);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Ground Zero's winter roofs not mended, some snow may lie indoors: {e.Message}");
            }
        }

        private static void Mend(PrecipitationObstacleGroup group)
        {
            var parent = group.transform;
            GameObject quad = null;
            foreach (var roof in Resources.FindObjectsOfTypeAll<PrecipitationObstacle>())
            {
                if (roof != null && roof.name.StartsWith("Quad", StringComparison.Ordinal) && roof.transform.IsChildOf(parent))
                {
                    quad = roof.gameObject;
                    break;
                }
            }

            if (quad == null)
            {
                Plugin.Log.LogWarning("Ground Zero's winter roofs not found, some snow may lie indoors.");
                return;
            }

            foreach (var r in Missing)
            {
                var piece = UnityEngine.Object.Instantiate(quad, parent);
                piece.name = Name;
                var place = piece.transform;
                place.position = new Vector3((r[0] + r[1]) / 2f, r[4], (r[2] + r[3]) / 2f);
                place.rotation = Quaternion.Euler(90f, 0f, 0f);
                place.localScale = new Vector3(r[1] - r[0], r[3] - r[2], 1f);
            }

            Plugin.Log.LogInfo($"Ground Zero's winter roofs: {Missing.Length} missing pieces laid{(group._mesh != null ? ", but too late for this raid" : "")}.");
        }
    }
}
