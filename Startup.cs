using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.InRaid;
using SPTarkov.Server.Core.Services.Profile;
using SPTarkov.Server.Core.Services.Server;
using SPTarkov.Server.Core.Utils;
using EftWeather = SPTarkov.Server.Core.Models.Eft.Weather.Weather;

namespace SeasonsRestored;

// First of all, before any other mod: SPT 5.0.0 comes with overrideSeason AUTUMN in weather.json, all year round. Cleared
// here, any season forced from now on (by a mod, a chat command, an event, or another value in weather.json) was meant.
[Injectable(TypePriority = OnLoadOrder.Watermark)]
public class ShippedSeasonLoad(WeatherConfig weatherConfig) : IOnLoad
{
    internal const Season Shipped = Season.AUTUMN;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (weatherConfig.OverrideSeason == Shipped)
        {
            weatherConfig.OverrideSeason = null;
            WeatherState.ShippedSeasonCleared = true;
        }

        return Task.CompletedTask;
    }
}

// After SVM (Preload + 10) and the other PostLoad mods, so the forecast is made again for the season they chose.
[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public class SeasonsRestoredLoad(
    ISptLogger<SeasonsRestoredLoad> logger,
    ModHelper modHelper,
    WeatherConfig weatherConfig,
    SeasonalEventService seasonalEventService,
    RaidWeatherService raidWeatherService,
    WeatherHelper weatherHelper,
    ProfileActivityService profileActivityService,
    LocationTable locationTable
) : IOnLoad
{
    internal static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new FiniteDouble() },
    };

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        WeatherState.Logger = logger;
        WeatherState.Weather = weatherConfig;
        WeatherState.Events = seasonalEventService;
        WeatherState.Clock = weatherHelper;
        WeatherState.Activity = profileActivityService;
        WeatherState.Locations = locationTable;

        var config = ReadConfig();
        WeatherState.Config = config;
        BuildSeasons(config);
        ApplySeasonMode(config.Season);

        new ActiveSeasonPatch().Enable();
        new PresetWeightsPatch().Enable();
        new FreshWeatherPatch().Enable();
        new GenerateWeatherPatch().Enable();
        new ForecastSeasonPatch().Enable();
        new RaidForecastPatch().Enable();
        new MenuForecastPatch().Enable();
        new MenuWeatherDatePatch().Enable();
        new LocalWeatherDatePatch().Enable();
        if (WeatherState.Mode == "random")
        {
            new RaidStartPatch().Enable();
            new RaidEndPatch().Enable();
            new GameStartPatch().Enable();
        }

        // SPT made its raid forecast at GameCallbacks, before this mod: make it again with these settings.
        var forecast = typeof(RaidWeatherService).GetField("WeatherForecast", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(raidWeatherService) as List<EftWeather>;
        forecast?.Clear();
        var season = seasonalEventService.GetActiveWeatherSeason();
        raidWeatherService.GenerateFutureWeatherAndCache(season);

        logger.Info(Summary(config, season));
        return Task.CompletedTask;
    }

    // config.jsonc has the three settings most people want. Everything else is in advanced.jsonc, which only exists if the
    // player makes one (see the README).
    private SeasonsRestoredConfig ReadConfig()
    {
        var folder = Path.Combine(modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()), "config");
        var config = new SeasonsRestoredConfig();
        Read("advanced.jsonc", text => config = Parse(text));
        if (!Read("config.jsonc", text => Lay(text, config)))
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "config.jsonc"), DefaultConfig());
                logger.Warning("[SeasonsRestored] config/config.jsonc was missing: wrote the defaults.");
            }
            catch (Exception e)
            {
                logger.Warning($"[SeasonsRestored] config/config.jsonc is missing and couldn't be written: {e.Message}");
            }
        }

        return config;

        bool Read(string name, Action<string> take)
        {
            var file = Path.Combine(folder, name);
            if (!File.Exists(file))
            {
                name = name[..^1]; // ".json" will do as well
                file = Path.Combine(folder, name);
            }

            if (!File.Exists(file))
            {
                return false;
            }

            try
            {
                take(File.ReadAllText(file));
            }
            catch (Exception e)
            {
                logger.Error($"[SeasonsRestored] config/{name} could not be read ({e.Message}); going on without it.");
            }

            return true;
        }
    }

    // the config.jsonc that ships, kept inside the DLL
    internal static string DefaultConfig()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("config.jsonc")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // config.jsonc's settings, on top of advanced.jsonc's.
    internal void Lay(string text, SeasonsRestoredConfig config)
    {
        using var file = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        foreach (var option in file.RootElement.EnumerateObject())
        {
            var value = option.Value;
            switch (option.Name.ToLowerInvariant())
            {
                case "season" when value.ValueKind == JsonValueKind.String:
                    var name = value.GetString()!.Trim();
                    if (name.Equals("auto", StringComparison.OrdinalIgnoreCase) || name.Length == 0)
                    {
                        break; // by the date, or as advanced.jsonc says
                    }

                    if (name.Equals("random", StringComparison.OrdinalIgnoreCase))
                    {
                        config.Season.Mode = "random";
                    }
                    else if (SeasonNamed(name) is { } season)
                    {
                        config.Season.Mode = "fixed";
                        config.Season.FixedSeason = season.ToString();
                    }
                    else
                    {
                        logger.Warning($"[SeasonsRestored] config.jsonc: there is no season \"{name}\", so it goes by the date. The names are: auto, random, summer, autumn, late autumn, winter, early spring, spring.");
                    }

                    break;
                case "rain" when Number(value) is { } rain:
                    config.RainOften = rain;
                    break;
                case "snow" when Number(value) is { } snow:
                    config.SnowOften = snow;
                    break;
                case "fog" when Number(value) is { } fog:
                    config.Fog.Multiplier *= fog;
                    config.Fog.Clear |= fog <= 0;
                    break;
                case "randomseason" when value.ValueKind == JsonValueKind.Object:
                    config.Season.Random = value.EnumerateObject().Where(chance => Number(chance.Value) != null)
                        .GroupBy(chance => chance.Name).ToDictionary(chance => chance.Key, chance => Number(chance.Last().Value)!.Value);
                    break;
                case "season" or "randomseason" or "rain" or "snow" or "fog":
                    logger.Warning($"[SeasonsRestored] config.jsonc: \"{option.Name}\" can't be {value.GetRawText()}; using the default.");
                    break;
                default:
                    logger.Warning($"[SeasonsRestored] config.jsonc: there is no setting \"{option.Name}\" (ignored). Settings other than season, randomSeason, rain, snow and fog go in advanced.jsonc.");
                    break;
            }
        }

        static double? Number(JsonElement value) =>
            value.ValueKind == JsonValueKind.Number && value.GetDouble() is var number && double.IsFinite(number) ? Math.Max(0, number) : null;
    }

    // "late autumn", "Autumn_Late", "WINTER", ...
    internal static Season? SeasonNamed(string name)
    {
        var words = name.ToUpperInvariant().Split([' ', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Order(StringComparer.Ordinal)) switch
        {
            "SUMMER" => Season.SUMMER,
            "AUTUMN" or "FALL" => Season.AUTUMN,
            "AUTUMN LATE" or "FALL LATE" => Season.AUTUMN_LATE,
            "WINTER" => Season.WINTER,
            "EARLY SPRING" => Season.SPRING_EARLY,
            "SPRING" => Season.SPRING,
            "STORM" => Season.STORM,
            _ => null,
        };
    }

    // advanced.jsonc is laid over the defaults, so an option (or section) left out, or null, keeps its default.
    internal static SeasonsRestoredConfig Parse(string text)
    {
        using var file = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var merged = JsonSerializer.SerializeToNode(new SeasonsRestoredConfig(), ReadOptions)!.AsObject();
        Merge(merged, file.RootElement);
        return merged.Deserialize<SeasonsRestoredConfig>(ReadOptions)!;
    }

    private static void Merge(JsonObject into, JsonElement from)
    {
        foreach (var option in from.EnumerateObject())
        {
            if (option.Value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            // presetWeights and random are one set each: what is left out has no weight
            if (option.Value.ValueKind == JsonValueKind.Object && into[option.Name] is JsonObject child
                && option.Name.ToLowerInvariant() is not ("presetweights" or "random"))
            {
                Merge(child, option.Value);
            }
            else
            {
                into[option.Name] = JsonSerializer.SerializeToNode(option.Value);
            }
        }
    }

    // Combine global and per-season values into one effective set per season.
    private void BuildSeasons(SeasonsRestoredConfig config)
    {
        var defaults = SeasonsRestoredConfig.DefaultSeasons();
        var seasons = new Dictionary<string, SeasonSettings>(config.Seasons ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var name in seasons.Keys.Except(Enum.GetNames<Season>(), StringComparer.OrdinalIgnoreCase))
        {
            logger.Warning($"[SeasonsRestored] Unknown season \"{name}\" in advanced.jsonc \"seasons\" (ignored).");
        }

        var rain = config.Rain ?? new GlobalRain();
        var fog = config.Fog ?? new FogSettings();
        WeatherState.Seasons.Clear();
        foreach (var season in Enum.GetValues<Season>())
        {
            var name = season.ToString();
            var s = seasons.GetValueOrDefault(name) ?? defaults.GetValueOrDefault(name) ?? new SeasonSettings();
            var sRain = s.Rain ?? new SeasonRain();
            var sFog = s.Fog ?? new FogSettings();
            var often = Math.Max(0, RouteData.SnowEnabled(config, season) ? config.SnowOften ?? config.RainOften : config.RainOften);
            var rainOn = rain.Enabled && sRain.Enabled && often > 0;

            Dictionary<WeatherPreset, double>? weights = null;
            if (s.PresetWeights is { Count: > 0 } configured)
            {
                weights = [];
                foreach (var (key, weight) in configured)
                {
                    if (!Enum.TryParse<WeatherPreset>(key, true, out var preset) || !Enum.IsDefined(preset))
                    {
                        logger.Warning($"[SeasonsRestored] {name}: unknown weather preset \"{key}\" in \"presetWeights\" (ignored).");
                    }
                    else if (weight > 0)
                    {
                        weights[preset] = weight;
                    }
                }

                if (weights.Count == 0)
                {
                    logger.Warning($"[SeasonsRestored] {name}: \"presetWeights\" has no weight above 0, so SPT's own chances are used.");
                    weights = null;
                }
            }

            WeatherState.Seasons[season] = new EffectiveSeason
            {
                Season = season,
                Weights = weights,
                RainChance = rainOn ? often * Math.Max(0, rain.ChanceMultiplier) * Math.Max(0, sRain.ChanceMultiplier) : 0,
                RainEnabled = rainOn,
                RainIntensityMultiplier = Math.Max(0, rain.IntensityMultiplier * sRain.IntensityMultiplier),
                RainMax = Math.Clamp(Math.Min(rain.MaxIntensity, sRain.MaxIntensity), 0, 1),
                FogMultiplier = Math.Max(0, fog.Multiplier * sFog.Multiplier),
                FogMax = Math.Max(0, Math.Min(fog.Max, sFog.Max)),
                FogClear = fog.Clear || sFog.Clear,
                Clouds = Ordered(s.Clouds, -1, 1),
                WindSpeed = Ordered(s.WindSpeed, 0, double.MaxValue),
                WindGustinessMax = s.WindGustinessMax is { } gusts ? Math.Max(0, gusts) : null,
                Temperature = Ordered(s.Temperature, double.MinValue, double.MaxValue),
            };
        }
    }

    // min and max the right way round, both within the limits; null when neither is given
    private static Range? Ordered(Range? range, double lowest, double highest)
    {
        if (range?.Min == null && range?.Max == null)
        {
            return null;
        }

        double? min = range.Min is { } low ? Math.Clamp(low, lowest, highest) : null;
        double? max = range.Max is { } high ? Math.Clamp(high, lowest, highest) : null;
        return min > max ? new Range { Min = max, Max = min } : new Range { Min = min, Max = max };
    }

    private static bool TrySeason(string? text, out Season season) => Enum.TryParse(text, true, out season) && Enum.IsDefined(season);

    private void ApplySeasonMode(SeasonControl control)
    {
        var mode = (control.Mode ?? "auto").Trim().ToLowerInvariant();
        if (mode is not ("auto" or "fixed" or "custom" or "random"))
        {
            logger.Warning($"[SeasonsRestored] Unknown season mode \"{control.Mode}\"; using \"auto\".");
            mode = "auto";
        }

        if (mode == "fixed")
        {
            if (TrySeason(control.FixedSeason, out var fixedSeason))
            {
                WeatherState.FixedSeason = fixedSeason;
                weatherConfig.OverrideSeason = fixedSeason;
            }
            else
            {
                logger.Warning($"[SeasonsRestored] Unknown fixedSeason \"{control.FixedSeason}\"; using \"auto\".");
                mode = "auto";
            }
        }
        else if (mode == "random")
        {
            WeatherState.Chances = Chances(control.Random);
            WeatherState.Draw();
        }
        else if (mode == "custom")
        {
            var spans = new List<(Season, int, int, int, int)>();
            foreach (var range in control.Dates ?? [])
            {
                if (range == null)
                {
                    continue;
                }

                if (!TrySeason(range.Season, out var season) || !Valid(range.StartMonth, range.StartDay) || !Valid(range.EndMonth, range.EndDay))
                {
                    logger.Warning($"[SeasonsRestored] Skipped a bad custom date range ({range.Season} {range.StartDay}/{range.StartMonth}-{range.EndDay}/{range.EndMonth}).");
                    continue;
                }

                // a range across the new year (e.g. 13/12 to 9/1) becomes two
                if (range.StartMonth * 100 + range.StartDay > range.EndMonth * 100 + range.EndDay)
                {
                    spans.Add((season, range.StartMonth, range.StartDay, 12, 31));
                    spans.Add((season, 1, 1, range.EndMonth, range.EndDay));
                }
                else
                {
                    spans.Add((season, range.StartMonth, range.StartDay, range.EndMonth, range.EndDay));
                }
            }

            if (spans.Count == 0)
            {
                logger.Warning("[SeasonsRestored] Season mode \"custom\" has no usable dates; using \"auto\".");
                mode = "auto";
            }
            else
            {
                WeatherState.CustomSpans = spans;
                // For other mods to read. 29/2 goes in as 28/2: SPT makes a date of these in the current year.
                weatherConfig.SeasonDates = spans.Select(s => new SeasonDateTimes
                {
                    SeasonType = s.Item1,
                    Name = s.Item1.ToString(),
                    StartMonth = s.Item2,
                    StartDay = Math.Min(s.Item3, DateTime.DaysInMonth(2023, s.Item2)),
                    EndMonth = s.Item4,
                    EndDay = Math.Min(s.Item5, DateTime.DaysInMonth(2023, s.Item4)),
                }).ToList();
                weatherConfig.OverrideSeason = null;
            }
        }
        else if (weatherConfig.OverrideSeason is { } forced)
        {
            logger.Info($"[SeasonsRestored] {forced} is forced (by weather.json or another mod) and stays.");
        }
        else if (WeatherState.ShippedSeasonCleared)
        {
            logger.Info($"[SeasonsRestored] SPT's weather.json forces {ShippedSeasonLoad.Shipped} all year; this mod goes by the date instead. For one season all year, set \"season\" in config.jsonc.");
        }

        WeatherState.Mode = mode;
    }

    private List<(Season, double)> Chances(Dictionary<string, double>? wanted)
    {
        var chances = new List<(Season, double)>();
        foreach (var (name, chance) in wanted ?? [])
        {
            if (SeasonNamed(name) is not { } season)
            {
                logger.Warning($"[SeasonsRestored] randomSeason: there is no season \"{name}\" (ignored).");
            }
            else if (chance > 0)
            {
                chances.Add((season, chance));
            }
        }

        if (chances.Count == 0)
        {
            logger.Warning("[SeasonsRestored] randomSeason has no season with a chance above 0; using the default chances.");
            return SeasonControl.DefaultChances().Select(c => (SeasonNamed(c.Key)!.Value, c.Value)).ToList();
        }

        return chances;
    }

    private static bool Valid(int month, int day) => month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2024, month);

    private static string Summary(SeasonsRestoredConfig config, Season season)
    {
        var s = WeatherState.For(season);
        var mode = WeatherState.Mode switch
        {
            "fixed" => $"fixed {WeatherState.FixedSeason}",
            "random" => $"random every raid: {string.Join(", ", WeatherState.Chances.Select(c => FormattableString.Invariant($"{c.Season} {100 * c.Chance / WeatherState.Chances.Sum(o => o.Chance):0.#} %")))}",
            "custom" => $"custom dates ({WeatherState.CustomSpans.Count} spans)",
            _ => "auto",
        };

        var falls = RouteData.SnowEnabled(config, season) ? "snow" : "rain";
        FormattableString[] changes =
        [
            .. s.Weights != null ? new FormattableString[] { $"weather chances {string.Join(" / ", s.Weights.Select(w => $"{w.Key} {w.Value.ToString("0.##", CultureInfo.InvariantCulture)}"))}" } : [],
            .. s.RainEnabled && s.RainChance != 1 ? new FormattableString[] { $"{falls} chance x{s.RainChance:0.##}" } : [],
            .. !s.RainEnabled ? new FormattableString[] { $"no {falls}" } : s.ChangesRain ? [$"{falls} x{s.RainIntensityMultiplier:0.##} max {s.RainMax:0.##}"] : [],
            .. s.FogClear ? new FormattableString[] { $"no fog" } : s.ChangesFog ? [$"fog x{s.FogMultiplier:0.##} max {s.FogMax:0.####}"] : [],
            .. s.Clouds is { } clouds ? new FormattableString[] { $"clouds {clouds.Min:0.##}..{clouds.Max:0.##}" } : [],
            .. s.WindSpeed is { } wind ? new FormattableString[] { $"wind {wind.Min:0.##}..{wind.Max:0.##}" } : [],
            .. s.WindGustinessMax is { } gusts ? new FormattableString[] { $"gusts max {gusts:0.##}" } : [],
            .. s.Temperature is { } temperature ? new FormattableString[] { $"temperature {temperature.Min:0.#}..{temperature.Max:0.#} C" } : [],
        ];
        var weather = changes.Length == 0 ? "SPT's own" : string.Join(", ", changes.Select(FormattableString.Invariant));
        return $"[SeasonsRestored] {new ModMetadata().Version} loaded: season {season} ({mode}), weather: {weather}, snow {(RouteData.SnowEnabled(config, season) ? "on" : "off")}.";
    }
}

// GET /seasonsrestored/config: what the client plugin needs, for the season in force now.
[Injectable]
public class SeasonsRestoredRouter(JsonUtil jsonUtil, SeasonalEventService seasonalEventService) : StaticRouter(jsonUtil, [
    new RouteAction<EmptyRequestData>("/seasonsrestored/config", (_, _, _, _, _) =>
        new ValueTask<string>(RouteData.Json(seasonalEventService.GetActiveWeatherSeason())))
]);

internal static class RouteData
{
    private static readonly JsonSerializerOptions WriteOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal static bool SnowEnabled(SeasonsRestoredConfig config, Season season) =>
        config.Snow?.EnabledValue ?? season == Season.WINTER;

    // early spring: the last of the snow lies about in patches, and what falls is rain
    private static bool SnowPatches(SeasonsRestoredConfig config, Season season) =>
        season == Season.SPRING_EARLY && config.Snow?.EnabledValue == null;

    internal static string Json(Season season)
    {
        var config = WeatherState.Config;
        var s = WeatherState.For(season);
        return JsonSerializer.Serialize(new
        {
            season = (int)season,
            snow = new { enabled = SnowEnabled(config, season), patches = SnowPatches(config, season), amount = Math.Clamp(config.Snow?.Amount ?? 0, 0, 1) },
            fog = new { multiplier = s.FogMultiplier, max = s.FogMax, clear = s.FogClear },
            rain = new { visualMultiplier = Math.Max(0, config.Rain?.VisualMultiplier ?? 1) },
            summerTextures = config.SummerTextures,
            debug = config.Debug,
        }, WriteOptions);
    }
}
