using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeasonsRestored.Client
{
    // SeasonsRestored's game side. The server mod (SeasonsRestored) decides the season and makes the weather; this plugin
    // shows it: falling snow in winter in place of rain, and the fog and rain turned up or down.
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(FikaHeadless, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        public const string Guid = "com.fums.seasonsrestored";
        public const string Name = "Fums-SeasonsRestored";
        public const string Version = "1.0.3";
        private const string FikaHeadless = "com.fika.headless";

        // where the texture packs and the snow shader are: packs/ next to this DLL
        internal static string Packs { get; private set; }

        internal static new ManualLogSource Log;

        internal static ConfigEntry<bool> SeasonLooks;
        internal static ConfigEntry<bool> SnowOnObjects;
        internal static ConfigEntry<float> FogStrength;
        internal static ConfigEntry<float> RainStrength;
        internal static ConfigEntry<float> SnowfallStrength;
        internal static ConfigEntry<bool> Verbose;

        public override void Load()
        {
            Log = base.Log;

            SeasonLooks = Config.Bind("Seasons Restored", "Show the seasons", true,
                "On: raids look like their season, with snow in winter and green in summer. Off: always autumn, as the game comes. The season itself is chosen in the server mod's config.jsonc. Counts from the next raid.");
            SnowOnObjects = Config.Bind("Seasons Restored", "Snow on everything", true,
                "In winter, snow on roads, roofs, cars and other objects, not only on the ground.");
            FogStrength = Config.Bind("Seasons Restored", "Fog", 1f,
                new ConfigDescription("0: no fog. 1: normal. 2: twice as thick.", new AcceptableValueRange<float>(0f, 2f)));
            RainStrength = Config.Bind("Seasons Restored", "Rain", 1f,
                new ConfigDescription("How hard the rain looks. 0: none to see. 1: normal. 2: twice as hard.", new AcceptableValueRange<float>(0f, 2f)));
            SnowfallStrength = Config.Bind("Seasons Restored", "Snowfall", 1f,
                new ConfigDescription("How hard the snow falls. 0: none to see. 1: normal. 5: even light snow comes down as hard as the game can draw it.", new AcceptableValueRange<float>(0f, 5f)));
            SplitRainAndSnowfall();
            Verbose = Config.Bind("Seasons Restored", "Log weather", false,
                new ConfigDescription("For finding faults: log the weather every few seconds in a raid.", null, new ConfigurationManagerAttributes { IsAdvanced = true }));

            // a Fika headless client draws nothing anyone sees
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || IL2CPPChainloader.Instance.Plugins.ContainsKey(FikaHeadless))
            {
                Log.LogInfo($"{Name} {Version}: headless, nothing to show.");
                return;
            }

            var folder = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
            Packs = Path.Combine(string.IsNullOrEmpty(folder) ? Path.Combine(BepInEx.Paths.PluginPath, "SeasonsRestored") : folder, "packs");
            var harmony = new Harmony(Guid);
            WeatherPatches.Apply(harmony);
            GameSeason.Patch(harmony);
            SummerTerrain.Patch(harmony);
            GrassLook.Patch(harmony);
            Looks.Load();
            AddComponent<Ticker>();
            Log.LogInfo($"{Name} {Version} loaded.");
        }

        // 1.0.1 had one setting for both: whoever changed it keeps their value for each, and the old one goes from the file
        private void SplitRainAndSnowfall()
        {
            var both = Config.Bind("Seasons Restored", "Rain and snowfall", 1f);
            var value = both.Value;
            Config.Remove(both.Definition);
            if (value != 1f)
            {
                RainStrength.Value = value;
                SnowfallStrength.Value = value;
            }

            Config.Save();
        }

        // the plugin's frames: the raid's winter put on as it starts
        public sealed class Ticker : MonoBehaviour
        {
            public Ticker(IntPtr pointer) : base(pointer)
            {
            }

            private void Update()
            {
                try
                {
                    Raid.Tick();
                }
                catch (Exception e)
                {
                    Raid.Fail(e);
                }
            }
        }
    }

    // read by the F12 settings menu (ConfigurationManager), by name
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? IsAdvanced;
    }
}
