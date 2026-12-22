using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SeasonsRestored.Client
{
    // One raid's season: read from the server as the raid loads, and its winter put on once the raid has started.
    internal static class Raid
    {
        internal static bool OnSeasonalMap;
        internal static bool SnowOn;
        internal static bool SnowLies; // snow on the ground and objects: winter's cover, or early spring's patches
        internal static float SnowAmount = 0.6f;
        internal static float RainVisual = 1f;
        internal static bool OnFactory;

        private static IntPtr _world;
        private static bool _inRaid, _started, _snowfallOn;
        private static float _pilesAt = -1f, _nextLog;
        private static int _pilePasses, _errors;

        internal static void Tick()
        {
            var world = Singleton<GameWorld>.Instance;
            var pointer = world == null ? IntPtr.Zero : world.Pointer;
            if (pointer != _world)
            {
                if (_inRaid)
                {
                    Reset();
                }

                _world = pointer;
                if (pointer != IntPtr.Zero)
                {
                    if (world.TryCast<HideoutGameWorld>() != null)
                    {
                        // the hideout has a GameWorld too, but no season; a raid that was called off may have left its own
                        OnSeasonalMap = SnowOn = SnowLies = false;
                        Looks.Wanted = Look.Game;
                        _settings = null;
                    }
                    else
                    {
                        _inRaid = true;
                        Begin();
                    }
                }
            }

            if (!_inRaid)
            {
                return;
            }

            if (!_started)
            {
                // The season goes on while the deploy screen still covers the map: it takes a few tenths of a second,
                // which nobody should feel. The map is all there once the player is.
                var game = Singleton<AbstractGame>.Instance;
                _started = game != null && game.Status == GameStatus.Started;
                if (!_dressed && (_started || world.MainPlayer != null))
                {
                    _dressed = true;
                    Dress();
                }

                if (_started)
                {
                    SummerTerrain.OnRaidStart();
                    GrassLook.OnRaidStart();
                    _pilesAt = SnowOn ? Time.unscaledTime + 15f : -1f; // map parts that came late
                }
            }

            KeepSnowfall();
            if (!_dressed)
            {
                return;
            }

            KeepSnowCover();
            if (SnowOn && _pilesAt >= 0f && Time.unscaledTime >= _pilesAt)
            {
                ShowSnowPiles();
            }

            if ((Plugin.Verbose.Value || (_settings != null && _settings.Debug)) && Time.unscaledTime >= _nextLog)
            {
                _nextLog = Time.unscaledTime + 5f;
                Plugin.Log.LogInfo($"Weather: fog {WeatherPatches.LastFog:0.####} (x{Plugin.FogStrength.Value:0.##}), rain {WeatherPatches.LastRain:0.###}, clouds {WeatherPatches.LastCloudiness:0.##}, snow {(SnowOn ? WeatherPatches.Snowfall.ToString("0.##") : "off")}, drawn rain {PrecipitationController.Intensity:0.##} snow {PrecipitationController.SnowIntensity:0.##}, frame {Time.smoothDeltaTime * 1000f:0.0} ms");
            }
        }

        private static bool _dressed;

        // everything that is done once a raid, and takes a moment
        private static void Dress()
        {
            // a mod may have changed the season as the raid started, after the map began to load
            _settings = null;
            EnsureSettings();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Looks.Apply();
            if (SnowOn)
            {
                ShowSnowPiles();
            }

            Plugin.Log.LogInfo($"Season put on in {watch.ElapsedMilliseconds} ms, {(_started ? "as the raid started" : "before the raid started")}.");
        }

        private static bool _snowCover;

        // snow on roofs and objects, kept up with the cameras; the setting can be switched in a raid
        private static void KeepSnowCover()
        {
            var want = SnowLies && Plugin.SnowOnObjects.Value;
            if (want && !_snowCover)
            {
                _snowCover = true;
                if (SnowCover.Load(SnowCover.DefaultPath))
                {
                    SnowCover.Enable(SnowAmount, drifts: !SnowOn);
                }
            }
            else if (!want && _snowCover)
            {
                _snowCover = false;
                SnowCover.Disable();
            }
            else if (_snowCover)
            {
                SnowCover.Tick();
            }
        }

        // The maps that change with the season in the base game. Every other map keeps its own look whatever the season:
        // Icebreaker (always winter), the infected Factory, the Labs, Labyrinth, Terminal, the tutorial, and maps this mod doesn't know.
        private static readonly HashSet<string> SeasonalMaps = new(StringComparer.OrdinalIgnoreCase)
        {
            "bigmap", "Woods", "Shoreline", "Interchange", "Lighthouse", "RezervBase", "TarkovStreets", "Sandbox", "Sandbox_high",
            "factory4_day", "factory4_night",
        };

        // the map being loaded, or null if it isn't known yet
        private static string Map()
        {
            try
            {
                var world = Singleton<GameWorld>.Instance;
                var id = world != null ? world.LocationId : null;
                if (!string.IsNullOrEmpty(id))
                {
                    return id;
                }

                return TarkovApplication.Exist(out var app) && app != null ? app.CurrentRaidSettings?.SelectedLocation?.Id : null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Can't tell which map this is: {e.Message}");
                return null;
            }
        }

        private static int _gameSeason = -1; // the season the game started this raid with

        // The game starts its own season, as the raid starts: with Fika it is the host's. If that isn't the one read from
        // this player's server, it is the one everybody else sees, so it counts.
        internal static void GameSaysSeason(int season)
        {
            _gameSeason = season;
            if (_settings != null && _settings.FromServer && _settings.Season != season)
            {
                Plugin.Log.LogInfo($"The raid's season is {ServerSettings.SeasonName(season)}, not {ServerSettings.SeasonName(_settings.Season)}.");
                _settings = null;
                _dressed = false;
            }
        }

        private static ServerSettings _settings;
        private static float _settingsAt = -1000f;

        // The server's settings for the raid being loaded: read when first needed (the terrains wake before the
        // GameWorld exists), and again if older than a minute (a new raid).
        internal static void EnsureSettings()
        {
            if (_settings != null && Time.unscaledTime - _settingsAt < 60f)
            {
                return;
            }

            _settings = ServerSettings.Read();
            if (_gameSeason >= 0 && _settings.FromServer)
            {
                _settings.Become(_gameSeason);
            }

            _settingsAt = Time.unscaledTime;
            // where early spring still has snow, it is a full cover
            SnowAmount = _settings.SnowEnabled ? _settings.SnowAmount : Math.Min(1f, _settings.SnowAmount * 1.35f);
            RainVisual = _settings.FromServer ? _settings.RainVisual : 1f;
            var map = Map();
            var seasonal = map != null && SeasonalMaps.Contains(map);
            if (!seasonal)
            {
                RainVisual = 1f;
            }

            seasonal &= Plugin.SeasonLooks.Value && _settings.FromServer;
            OnSeasonalMap = seasonal;
            // Factory's own season is winter or nothing: no melting snow in early spring, and no other looks (as in SPT 4.1)
            OnFactory = map != null && map.StartsWith("factory4", StringComparison.OrdinalIgnoreCase);
            SnowOn = seasonal && _settings.SnowEnabled;
            SnowLies = seasonal && (_settings.SnowEnabled || _settings.SnowPatches && !OnFactory);
            // snow can be switched on by itself in advanced.jsonc: then it is winter to look at, whatever the season
            var look = !seasonal ? Look.Game : SnowOn ? Look.Winter : Looks.For(_settings.Season);
            if (look == Look.Winter && !SnowOn || OnFactory && !SnowOn || !_settings.SummerTextures && look is Look.Summer or Look.Spring)
            {
                look = Look.Game;
            }

            Looks.Wanted = look;
            SummerTerrain.Wanted = look == Look.Summer;
            Plugin.Log.LogInfo($"{map ?? "Unknown map"}{(seasonal ? "" : " left as the game has it")}. Server: {_settings}; snow {(SnowOn ? "on" : SnowLies ? "in patches" : "off")}, look {Looks.Wanted}.");
        }

        private static void Begin()
        {
            EnsureSettings();
            Plugin.Log.LogInfo($"Raid loading: {_settings}.");
        }

        private static void Reset()
        {
            try
            {
                Looks.Restore();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Season textures not taken off: {e.Message}");
            }

            _snowCover = false;
            SnowCover.EndRaid();
            SnowfallOff();
            SummerTerrain.Forget();
            _settings = null;
            _inRaid = _started = _dressed = false;
            OnSeasonalMap = SnowOn = SnowLies = false;
            Looks.Wanted = Look.Game;
            _gameSeason = -1;
            _pilesAt = -1f;
            _pilePasses = 0;
            WeatherPatches.Precipitation = null;
            WeatherPatches.Snowfall = 0f;
        }

        // the camera's falling snow ("Snowfall"), off in the game unless it's winter there
        private static void KeepSnowfall()
        {
            var precipitation = WeatherPatches.Precipitation;
            if (!SnowOn || precipitation == null)
            {
                return;
            }

            var flakes = precipitation._snowFlakes;
            if (flakes == null)
            {
                return;
            }

            if (!flakes.gameObject.activeSelf)
            {
                flakes.gameObject.SetActive(true);
            }

            if (!flakes.enabled)
            {
                flakes.enabled = true;
            }

            if (!_snowfallOn)
            {
                _snowfallOn = true;
                precipitation.ApplySurfaceSnow(true);
                Plugin.Log.LogInfo("Snowfall on.");
            }
        }

        // the falling snow off again, in case the camera lives on into a raid without snow
        private static void SnowfallOff()
        {
            if (!_snowfallOn)
            {
                return;
            }

            _snowfallOn = false;
            try
            {
                var flakes = WeatherPatches.Precipitation?._snowFlakes;
                if (flakes != null)
                {
                    flakes.gameObject.SetActive(false);
                }
            }
            catch (Exception)
            {
                // gone with the raid
            }
        }

        // The maps keep their winter snow piles (hundreds on each) off, in one SNOW_PILES object (SHOW_PILE on Woods)
        // straight under a scene's root object. Only looked for there: going through all the map's objects takes long
        // enough to feel. Once at the start and once more a little later, for map parts that load late.
        private static void ShowSnowPiles()
        {
            _pilePasses++;
            _pilesAt = -1f;
            var shown = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                {
                    continue;
                }

                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root == null)
                    {
                        continue;
                    }

                    foreach (var name in PileNames)
                    {
                        var piles = root.name == name ? root.transform : root.transform.Find(name);
                        if (piles == null || piles.gameObject.activeInHierarchy)
                        {
                            continue;
                        }

                        // Lighthouse keeps its piles in a New Year group that is off as a whole: out of it, so only they show
                        if (piles.parent != null && !root.activeSelf)
                        {
                            piles.SetParent(null, true);
                        }

                        piles.gameObject.SetActive(true);
                        shown++;
                    }
                }
            }

            if (shown > 0 || _pilePasses == 1)
            {
                Plugin.Log.LogInfo($"Snow piles shown: {shown} group(s).");
            }
        }

        private static readonly string[] PileNames = { "SNOW_PILES", "SHOW_PILE" };

        internal static void Fail(Exception e)
        {
            if (_errors++ < 5)
            {
                Plugin.Log.LogError($"SeasonsRestored raid step failed: {e}");
            }
        }
    }
}
