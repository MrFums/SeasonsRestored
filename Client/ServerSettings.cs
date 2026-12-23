using System;
using System.Text.Json;
using SPTushonka.Common.Http;

namespace SeasonsRestored.Client
{
    // What the server mod says (GET /seasonsrestored/config), read once a raid: the season, and whether it snows.
    internal sealed class ServerSettings
    {
        internal int Season = -1;
        internal bool SnowEnabled;
        internal bool SnowPatches;
        internal float SnowAmount = 1f; // 1: the game's own
        internal float RainVisual = 1f;
        internal bool SummerTextures = true;
        internal bool Debug;
        internal bool FromServer;

        internal const int Winter = 2;
        internal const int EarlySpring = 5;

        // the raid turned out to have another season than the server gave
        internal void Become(int season)
        {
            if (season != Season)
            {
                Season = season;
                SnowEnabled = season == Winter;
                SnowPatches = season == EarlySpring;
            }
        }

        internal static ServerSettings Read()
        {
            var settings = new ServerSettings();
            try
            {
                var json = RequestHandler.GetJson("/seasonsrestored/config");
                if (string.IsNullOrEmpty(json))
                {
                    Plugin.Log.LogWarning("The server didn't answer /seasonsrestored/config: is the SeasonsRestored server mod installed? Raids stay as the game has them.");
                    return settings;
                }

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("season", out var season) || season.ValueKind != JsonValueKind.Number)
                {
                    // SPT answers an address it doesn't know with an error object, not with nothing
                    Plugin.Log.LogWarning("The server has no /seasonsrestored/config: is the SeasonsRestored server mod installed? Raids stay as the game has them.");
                    return settings;
                }

                settings.Season = season.GetInt32();

                if (root.TryGetProperty("snow", out var snow) && snow.ValueKind == JsonValueKind.Object)
                {
                    if (snow.TryGetProperty("enabled", out var enabled) && (enabled.ValueKind == JsonValueKind.True || enabled.ValueKind == JsonValueKind.False))
                    {
                        settings.SnowEnabled = enabled.GetBoolean();
                    }

                    settings.SnowPatches = snow.TryGetProperty("patches", out var patches) && patches.ValueKind == JsonValueKind.True;
                    if (snow.TryGetProperty("amount", out var amount) && amount.ValueKind == JsonValueKind.Number)
                    {
                        settings.SnowAmount = Math.Clamp((float)amount.GetDouble(), 0f, 1f);
                    }
                }

                if (root.TryGetProperty("rain", out var rain) && rain.ValueKind == JsonValueKind.Object
                    && rain.TryGetProperty("visualMultiplier", out var visual) && visual.ValueKind == JsonValueKind.Number)
                {
                    settings.RainVisual = Math.Clamp((float)visual.GetDouble(), 0f, 3f);
                }

                if (root.TryGetProperty("summerTextures", out var summer) && summer.ValueKind == JsonValueKind.False)
                {
                    settings.SummerTextures = false;
                }

                if (root.TryGetProperty("debug", out var debug) && debug.ValueKind == JsonValueKind.True)
                {
                    settings.Debug = true;
                }

                settings.FromServer = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't read the server's season settings: {e.GetBaseException().Message}");
            }

            return settings;
        }

        public override string ToString()
        {
            return FromServer
                ? $"season {SeasonName(Season)}, snow {(SnowEnabled ? "on " + SnowAmount.ToString("0.##") : SnowPatches ? "in patches" : "off")}, rain look x{RainVisual:0.##}"
                : "no server settings";
        }

        internal static string SeasonName(int season)
        {
            return season switch
            {
                0 => "Summer",
                1 => "Autumn",
                2 => "Winter",
                3 => "Spring",
                4 => "Late autumn",
                5 => "Early spring",
                6 => "Storm",
                _ => "unknown",
            };
        }
    }
}
