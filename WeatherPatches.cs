using System.Globalization;
using System.Reflection;
using HarmonyLib;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Generators.Weather;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Eft.Weather;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Weather;
using SPTarkov.Server.Core.Services.Server;
using SPTarkov.Server.Core.Services.InRaid;
using EftWeather = SPTarkov.Server.Core.Models.Eft.Weather.Weather;

namespace SeasonsRestored;

// fixed/custom/random mode: this mod decides the season (and keeps other mods' overrideSeason out)
public class ActiveSeasonPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(SeasonalEventService).GetMethod(nameof(SeasonalEventService.GetActiveWeatherSeason));

    [PatchPrefix]
    public static bool Prefix(ref Season __result)
    {
        if (WeatherState.OwnedSeason() is not { } season)
        {
            return true;
        }

        __result = season;
        return false;
    }
}

// random mode: a raid has begun with the season drawn...
public class RaidStartPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(LocationLifecycleService).GetMethod(nameof(LocationLifecycleService.StartLocalRaidAsync));

    [PatchPrefix]
    public static void Prefix(MongoId sessionId) => WeatherState.RaidStarted(sessionId.ToString());
}

// ...and when it is over the next one is drawn. Going on to another map (a transit) is still the same outing.
public class RaidEndPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(LocationLifecycleService).GetMethod(nameof(LocationLifecycleService.EndLocalRaidAsync));

    [PatchPrefix]
    public static void Prefix(EndLocalRaidRequestData request)
    {
        if (request?.Results?.Result != ExitStatus.TRANSIT)
        {
            WeatherState.RaidOver();
        }
    }
}

// The player's game was closed or crashed in a raid, so that raid never ended.
public class GameStartPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(GameController).GetMethod(nameof(GameController.GameStart));

    [PatchPrefix]
    public static void Prefix(MongoId sessionId) => WeatherState.RaidOver(sessionId.ToString());
}

// SUNNY/RAINY/CLOUDY weights per season: SPT's own, unless the config has others or changes the chance of rain
public class PresetWeightsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(WeatherGenerator).GetMethod(nameof(WeatherGenerator.GetWeatherPresetWeightsBySeason));

    [PatchPostfix]
    public static void Postfix(Season currentSeason, ref Dictionary<WeatherPreset, double> __result)
    {
        __result = WeatherState.For(currentSeason).WeightsFrom(__result);
    }
}

// Every generated weather (the menu's /client/weather and each entry of the raid forecast behind
// /client/localGame/weather) passes here: rain, fog, clouds, wind and temperature for its season.
// What the config leaves alone stays exactly as SPT made it.
public class GenerateWeatherPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(WeatherGenerator).GetMethod(nameof(WeatherGenerator.GenerateWeather));

    // Two times in three SPT lets the weather before carry on: a copy, with this mod's rain and fog already in it.
    // Only weather that was newly picked gets those, or they would shrink again with every copy.
    [ThreadStatic] internal static bool Fresh;

    [PatchPrefix]
    public static void Prefix() => Fresh = false;

    [PatchPostfix]
    public static void Postfix(Season currentSeason, EftWeather? previousWeather, EftWeather __result)
    {
        if (__result == null)
        {
            return;
        }

        var season = WeatherState.For(currentSeason);
        if (Fresh)
        {
            Shape(__result, season);
        }

        if (season.Clouds is { } clouds && __result.Cloud is { } cloud)
        {
            __result.Cloud = clouds.Keep(cloud);
        }

        if (season.Temperature is { } temperature)
        {
            __result.Temperature = Temperature(__result, Fresh ? null : previousWeather, temperature);
        }
    }

    // SPT's day and night curve, laid over the season's own range: coldest hour near the lowest, warmest near the highest,
    // and up to 15 % of the range either way. Weather that carries on keeps its distance from the curve.
    private static double Temperature(EftWeather weather, EftWeather? before, Range range)
    {
        // a side left out is SPT's own coldest or warmest
        var spt = WeatherState.Weather?.Weather?.Temperature;
        double min = range.Min ?? Math.Min((spt?.ByInRaidHour?.Min() ?? 11) - (spt?.Variation ?? 5), range.Max ?? double.MaxValue);
        double max = range.Max ?? Math.Max((spt?.ByInRaidHour?.Max() ?? 22) + (spt?.Variation ?? 5), min);
        var span = max - min;
        var warmth = Warmth(weather.Timestamp);
        var temperature = before?.Temperature is { } was
            ? was + span * 0.7 * (warmth - Warmth(before.Timestamp))
            : min + span * (0.15 + 0.7 * warmth + (Random.Shared.NextDouble() - 0.5) * 0.3);
        return Math.Round(Math.Clamp(temperature, min, max), 1);
    }

    // 0 at the coldest hour of SPT's curve, 1 at the warmest
    private static double Warmth(long? timestamp)
    {
        var hours = WeatherState.Weather?.Weather?.Temperature?.ByInRaidHour;
        if (timestamp is not { } at || WeatherState.Clock is not { } clock || hours == null || hours.Count < 24)
        {
            return 0.5;
        }

        double low = hours.Min(), high = hours.Max();
        return high > low ? (hours[clock.GetInRaidTime(at).Hour] - low) / (high - low) : 0.5;
    }

    internal static void Shape(EftWeather weather, EffectiveSeason s)
    {
        if (!s.RainEnabled)
        {
            weather.Rain = 0;
            weather.RainIntensity = 0;
        }
        else if (s.ChangesRain)
        {
            // The game draws rain from "rain" alone: InverseLerp(1, 5, rain) (WeatherCurveBase.ConvertNodes), so SPT's
            // 2 and 3 are a quarter and half of full rain. It never reads "rain_intensity"; that is only kept in step.
            if (weather.Rain is { } rain && rain > 1)
            {
                weather.Rain = Math.Round(1 + 4 * Math.Min((rain - 1) / 4 * s.RainIntensityMultiplier, s.RainMax), 3);
            }

            if (weather.RainIntensity is { } intensity && intensity > 0)
            {
                weather.RainIntensity = Math.Round(Math.Min(intensity * s.RainIntensityMultiplier, s.RainMax), 3);
            }
        }

        if (s.FogClear)
        {
            weather.Fog = 0;
        }
        else if (s.ChangesFog && weather.Fog is { } fog)
        {
            weather.Fog = Math.Round(Math.Min(fog * s.FogMultiplier, s.FogMax), 4);
        }

        // where the clouds are heading; SPT moves them there over the next periods
        if (s.Clouds is { } clouds && weather.SptTargetCloud is { } target)
        {
            weather.SptTargetCloud = clouds.Keep(target);
        }

        if (s.WindSpeed is { } speeds && weather.WindSpeed is { } wind)
        {
            weather.WindSpeed = speeds.Keep(wind);
        }

        if (s.WindGustinessMax is { } calmest && weather.WindGustiness is { } gust)
        {
            weather.WindGustiness = Math.Min(gust, calmest);
        }
    }
}

// Tells newly picked weather from weather that carries on (see GenerateWeatherPatch).
public class FreshWeatherPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(WeatherGenerator).GetMethod("GenerateWeatherByPreset", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    [PatchPostfix]
    public static void Postfix() => GenerateWeatherPatch.Fresh = true;
}

// SPT's forecast is one shared list with no lock: a request that remakes it breaks another that is reading it. So one
// request at a time.
internal static class ForecastGate
{
    private static readonly object Gate = new();

    internal static void Enter(ref bool entered) => Monitor.Enter(Gate, ref entered);

    internal static void Leave(bool entered)
    {
        if (entered)
        {
            Monitor.Exit(Gate);
        }
    }
}

// SPT keeps a 24 h forecast and only adds to its end, so a season change (a new date span, or a season switched at
// runtime) would show for up to a day. Every way to the forecast (the menu's weather, the raid's, another mod's own call)
// comes through here with the season in force: a forecast made for another season is dropped first.
public class ForecastSeasonPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(RaidWeatherService).GetMethod(nameof(RaidWeatherService.GenerateFutureWeatherAndCache));

    [PatchPrefix]
    public static void Prefix(ref Season currentSeason, List<EftWeather> ___WeatherForecast, ref bool __state)
    {
        ForecastGate.Enter(ref __state);
        currentSeason = WeatherState.OwnedSeason() ?? currentSeason;
        if (WeatherState.ForecastSeason is { } cached && cached != currentSeason)
        {
            WeatherState.Logger?.Info($"[SeasonsRestored] Season changed {cached} -> {currentSeason}: raid forecast remade.");
            ___WeatherForecast.Clear();
        }
    }

    [PatchPostfix]
    public static void Postfix(Season currentSeason, List<EftWeather> ___WeatherForecast)
    {
        var made = WeatherState.ForecastSeason != currentSeason;
        WeatherState.ForecastSeason = currentSeason;
        if (made && WeatherState.Config.Debug)
        {
            WeatherLog.Forecast(currentSeason, ___WeatherForecast);
        }
    }

    [PatchFinalizer]
    public static void Finalizer(bool __state) => ForecastGate.Leave(__state);
}

// The raid's forecast: each request gets its own list, as SPT hands out the shared one.
public class RaidForecastPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(RaidWeatherService).GetMethod(nameof(RaidWeatherService.GetUpcomingWeather));

    [PatchPrefix]
    public static void Prefix(ref bool __state) => ForecastGate.Enter(ref __state);

    [PatchPostfix]
    public static void Postfix(ref IEnumerable<EftWeather> __result) => __result = __result.ToList();

    [PatchFinalizer]
    public static void Finalizer(bool __state) => ForecastGate.Leave(__state);
}

// The menu's weather, from the same list.
public class MenuForecastPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        typeof(RaidWeatherService).GetMethod(nameof(RaidWeatherService.GetCurrentWeather));

    [PatchPrefix]
    public static void Prefix(ref bool __state) => ForecastGate.Enter(ref __state);

    [PatchFinalizer]
    public static void Finalizer(bool __state) => ForecastGate.Leave(__state);
}

// The game re-syncs a raid's season from its date a few seconds in (1.3.5 SeasonsReconnectEvent), so when the season
// SPT gives isn't the one its calendar gives today, the dates are moved into the season (time of day kept).
// The game runs the forecast on the raid's own clock, so the raid date and every entry move by the same number of days.
// That clock runs 7 times as fast as ours from the server's start on: a server that has been up for some days has raid
// dates weeks ahead, in another season than the one SPT gives. So it is the raid's date that counts here, not today's.
// Runs last, and on copies: the forecast entries are SPT's cached objects.
public class MenuWeatherDatePatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(WeatherController).GetMethod(nameof(WeatherController.Generate), Type.EmptyTypes);

    [PatchPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(WeatherData __result)
    {
        if (__result?.Season is not { } season || RaidDate.Shift(season) is not { } days)
        {
            return;
        }

        __result.Date = RaidDate.Swap(__result.Date, RaidDate.Today.AddDays(days));
        if (__result.Weather != null)
        {
            __result.Weather = RaidDate.Moved(__result.Weather, days);
        }
    }
}

public class LocalWeatherDatePatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(WeatherController).GetMethod(nameof(WeatherController.GenerateLocal));

    [PatchPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(MongoId sessionId, GetLocalWeatherResponseData __result)
    {
        // A map with fixed weather (Icebreaker) is winter all year and keeps SPT's weather for it. Unlike the maps with
        // seasons it has none saved in it, so the game goes by what is sent here: never summer, whatever the config says.
        var map = WeatherState.Activity?.GetProfileActivityRaidData(sessionId)?.RaidConfiguration?.Location;
        if (__result != null && map != null && WeatherState.Locations?.GetLocation(map)?.Base?.FixedWeatherLocationConfig != null)
        {
            __result.Season = Season.WINTER;
        }

        if (__result?.Season is not { } season || __result.Weather == null || RaidDate.Shift(season) is not { } days)
        {
            return;
        }

        for (var i = 0; i < __result.Weather.Count; i++)
        {
            if (__result.Weather[i] is { } weather)
            {
                __result.Weather[i] = RaidDate.Moved(weather, days);
            }
        }
    }
}

internal static class RaidDate
{
    internal static DateTime Today => WeatherState.Clock?.GetInRaidTime().Date ?? DateTime.UtcNow.Date;

    // days to move dates by: 0 when the raid's date already belongs to the season, tomorrow too (or SPT's calendar has no
    // dates for it), null when moving is off
    internal static int? Shift(Season season)
    {
        if (!WeatherState.Config.Season.MoveRaidDate)
        {
            return null;
        }

        var today = Today;
        var fits = WeatherState.VanillaSeasonOf(today) == season && WeatherState.VanillaSeasonOf(today.AddDays(1)) == season;
        return !fits && WeatherState.DateInside(season) is { } inside ? (inside - today).Days : 0;
    }

    internal static string? Swap(string? text, DateTime date) =>
        string.IsNullOrEmpty(text) || text.Length < 10 ? text : date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + text[10..];

    // from the entry's own timestamp, as Satellite-SeasonSwitch may already have changed its dates
    internal static EftWeather Moved(EftWeather weather, int days) =>
        weather.Timestamp is { } timestamp && WeatherState.Clock is { } clock
            ? weather with
            {
                Date = Swap(weather.Date, DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime.Date.AddDays(days)),
                Time = Swap(weather.Time, clock.GetInRaidTime(timestamp).Date.AddDays(days)),
            }
            : weather;
}

internal static class WeatherLog
{
    internal static void Forecast(Season season, IReadOnlyCollection<EftWeather> forecast)
    {
        if (forecast.Count == 0)
        {
            return;
        }

        var presets = string.Join(" ", forecast.GroupBy(w => w.SptChosenPreset?.ToString() ?? "?").Select(g => $"{g.Key}={g.Count()}"));
        WeatherState.Logger?.Info(
            $"[SeasonsRestored] Forecast for {season}: {forecast.Count} entries, {presets}, "
            + $"fog max {forecast.Max(w => w.Fog ?? 0):0.####}, rain intensity max {forecast.Max(w => w.RainIntensity ?? 0):0.###}, "
            + $"temp {forecast.Min(w => w.Temperature ?? 0):0}..{forecast.Max(w => w.Temperature ?? 0):0} C, "
            + $"rainy {forecast.Count(w => w.Rain > 1)}, their rain {forecast.Where(w => w.Rain > 1).Select(w => w.Rain ?? 0).DefaultIfEmpty(0).Min():0.##} to {forecast.Max(w => w.Rain ?? 0):0.##}, raid dates {forecast.First().Time} to {forecast.Last().Time}");
    }
}
