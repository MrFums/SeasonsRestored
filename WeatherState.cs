using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Profile;

namespace SeasonsRestored;

// Shared by the load class, the patches (static by Harmony's nature) and the route.
internal static class WeatherState
{
    internal static SeasonsRestoredConfig Config = new();
    internal static WeatherConfig? Weather;
    internal static ISptLogger<SeasonsRestoredLoad>? Logger;
    internal static SPTarkov.Server.Core.Services.Server.SeasonalEventService? Events;
    internal static ProfileActivityService? Activity;
    internal static LocationTable? Locations;
    internal static WeatherHelper? Clock; // the raid's own date and time, 7 times as fast as ours

    internal static string Mode = "auto";
    internal static Season FixedSeason = Season.WINTER;

    // custom mode: the user's spans, already split where they cross the new year
    internal static List<(Season Season, int StartMonth, int StartDay, int EndMonth, int EndDay)> CustomSpans = [];

    // random mode: the chances, and the season drawn for the next raid (or the one going on)
    internal static List<(Season Season, double Chance)> Chances = [];
    private static Season _drawn = Season.SUMMER;
    private static readonly HashSet<string> Raiders = []; // who has started a raid in the season drawn
    private static readonly object DrawGate = new();

    // SPT's weather.json forced a season for the whole year, and this mod took that out
    internal static bool ShippedSeasonCleared;

    // The calendar raid dates are moved into: SPT 5.0.0's own seasonDates. Not read from weather.json: the game goes by
    // the date alone, so a mod's or player's own seasonDates (southern hemisphere, ...) don't change what it makes of one.
    internal static readonly List<SeasonDateTimes> VanillaDates =
    [
        Span(Season.SUMMER, 19, 6, 27, 10),
        Span(Season.AUTUMN, 27, 10, 13, 12),
        Span(Season.WINTER, 13, 12, 31, 12),
        Span(Season.WINTER, 1, 1, 9, 1),
        Span(Season.SPRING_EARLY, 9, 1, 20, 3),
        Span(Season.SPRING, 20, 3, 19, 6),
        Span(Season.AUTUMN_LATE, 24, 10, 4, 11),
    ];

    private static SeasonDateTimes Span(Season season, int startDay, int startMonth, int endDay, int endMonth) => new()
    {
        SeasonType = season,
        Name = season.ToString(),
        StartDay = startDay,
        StartMonth = startMonth,
        EndDay = endDay,
        EndMonth = endMonth,
    };

    internal static readonly Dictionary<Season, EffectiveSeason> Seasons = new();

    // season the cached raid forecast was generated for (null: none yet)
    internal static Season? ForecastSeason;

    private static bool _warnedOverride;

    internal static EffectiveSeason For(Season season) =>
        Seasons.TryGetValue(season, out var settings) ? settings : Seasons[Season.SUMMER];

    // Called before SPT resolves the season. In fixed/custom mode this mod owns the season: another mod's
    // overrideSeason (Satellite-SeasonSwitch's route, SVM's ForceSeason) is put back, with one warning.
    internal static Season? OwnedSeason()
    {
        var weather = Weather;
        if (weather == null || Mode == "auto")
        {
            return null;
        }

        Season? wanted = Mode switch
        {
            "fixed" => FixedSeason,
            "random" => _drawn,
            _ => null,
        };
        if (weather.OverrideSeason != wanted)
        {
            if (!_warnedOverride)
            {
                _warnedOverride = true;
                Logger?.Warning($"[SeasonsRestored] Another mod set overrideSeason to {weather.OverrideSeason?.ToString() ?? "none"}; "
                                + "SeasonsRestored's config says which season it is, so it keeps that. Set \"season\" to \"auto\" to let other mods choose.");
            }

            weather.OverrideSeason = wanted;
        }

        return wanted ?? CustomSeason(DateTime.UtcNow);
    }

    internal static void RaidStarted(string player)
    {
        lock (DrawGate)
        {
            Raiders.Add(player);
        }
    }

    // The next raid's season is drawn once a raid is over, so the menu already has it. With several players in a raid
    // the first one out draws; the others stay in the season their raid began with.
    // player: only if this one was in a raid (null: anyone)
    internal static void RaidOver(string? player = null)
    {
        lock (DrawGate)
        {
            if (Mode == "random" && (player == null ? Raiders.Count > 0 : Raiders.Contains(player)))
            {
                Draw();
                Logger?.Info($"[SeasonsRestored] Next raid's season: {_drawn}.");
            }
        }
    }

    internal static void Draw()
    {
        Raiders.Clear();
        _drawn = Pick(Random.Shared.NextDouble());
        if (Weather != null)
        {
            Weather.OverrideSeason = _drawn; // for other mods to read
        }
    }

    // roll: 0 up to 1
    internal static Season Pick(double roll)
    {
        var left = roll * Chances.Sum(c => c.Chance);
        foreach (var (season, chance) in Chances)
        {
            if ((left -= chance) < 0)
            {
                return season;
            }
        }

        return Chances[^1].Season;
    }

    internal static Season CustomSeason(DateTime date)
    {
        var key = date.Month * 100 + date.Day;
        foreach (var span in CustomSpans)
        {
            if (key >= span.StartMonth * 100 + span.StartDay && key <= span.EndMonth * 100 + span.EndDay)
            {
                return span.Season;
            }
        }

        return Season.SUMMER;
    }

    // The season SPT's own calendar gives a date (first match, as SeasonalEventService does), or null.
    internal static Season? VanillaSeasonOf(DateTime date)
    {
        var key = date.Month * 100 + date.Day;
        foreach (var span in VanillaDates)
        {
            if (span.StartMonth is not { } sm || span.StartDay is not { } sd || span.EndMonth is not { } em || span.EndDay is not { } ed)
            {
                continue;
            }

            if (key >= sm * 100 + sd && key <= em * 100 + ed)
            {
                return span.SeasonType;
            }
        }

        return null;
    }

    // Two weeks into the season's first span, this year (as Satellite-SeasonSwitch picks), but always leaving a day of
    // the span after it: the forecast runs into tomorrow, and AUTUMN_LATE is only 12 days long.
    internal static DateTime? DateInside(Season season)
    {
        foreach (var span in VanillaDates)
        {
            if (span.SeasonType == season && span.StartMonth is { } month && span.StartDay is { } day)
            {
                var start = new DateTime(DateTime.UtcNow.Year, month, day);
                var date = start.AddDays(14);
                if (span.EndMonth is { } endMonth && span.EndDay is { } endDay)
                {
                    var last = new DateTime(start.Year, endMonth, endDay).AddDays(-1);
                    if (last >= start && last < date)
                    {
                        date = last;
                    }
                }

                return date;
            }
        }

        return null;
    }
}
