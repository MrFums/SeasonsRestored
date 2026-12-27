using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace SeasonsRestored;

// config/advanced.jsonc: every option there is, described in the README's "Advanced settings". Most people only need
// config/config.jsonc, whose settings are laid on top of these.
// As it ships, nothing here changes SPT's own weather: an option that is null (or left out) keeps SPT's value.
public class SeasonsRestoredConfig
{
    public SeasonControl Season { get; set; } = new();
    public GlobalRain Rain { get; set; } = new();
    public FogSettings Fog { get; set; } = new();
    public SnowSettings Snow { get; set; } = new();
    public bool SummerTextures { get; set; } = true;
    public bool Debug { get; set; }

    // config.jsonc's "rain" and "snow": how often it does. A config.jsonc from before 1.0.3 has no "snow", and its "rain" counts for both.
    [JsonIgnore]
    public double RainOften { get; set; } = 1;
    [JsonIgnore]
    public double? SnowOften { get; set; }

    public Dictionary<string, SeasonSettings> Seasons { get; set; } = DefaultSeasons();

    public static Dictionary<string, SeasonSettings> DefaultSeasons() =>
        Enum.GetNames<Season>().ToDictionary(name => name, _ => new SeasonSettings(), StringComparer.OrdinalIgnoreCase);
}

public class SeasonControl
{
    // "auto": SPT's own dates (weather.json); "fixed": always FixedSeason; "custom": the Dates below; "random": a new one
    // every raid, by the chances in Random
    public string Mode { get; set; } = "auto";
    public string FixedSeason { get; set; } = "WINTER";
    public List<SeasonDateRange> Dates { get; set; } = DefaultDates();
    public Dictionary<string, double> Random { get; set; } = DefaultChances();

    // A forced season (fixed/custom, or another mod's override) also moves the date in weather replies into that
    // season, as the game re-syncs a raid's season from its date a few seconds in.
    public bool MoveRaidDate { get; set; } = true;

    // how likely each season is in "random" mode, against the others (they needn't add up to 100)
    public static Dictionary<string, double> DefaultChances() => new()
    {
        ["SUMMER"] = 40,
        ["SPRING"] = 35,
        ["AUTUMN"] = 10,
        ["AUTUMN_LATE"] = 5,
        ["SPRING_EARLY"] = 5,
        ["WINTER"] = 5,
    };

    // the days each season has with SPT 5.0.0's own dates (which overlap: the first match counts)
    public static List<SeasonDateRange> DefaultDates() =>
    [
        new() { Season = "WINTER", StartDay = 14, StartMonth = 12, EndDay = 9, EndMonth = 1 },
        new() { Season = "SPRING_EARLY", StartDay = 10, StartMonth = 1, EndDay = 20, EndMonth = 3 },
        new() { Season = "SPRING", StartDay = 21, StartMonth = 3, EndDay = 18, EndMonth = 6 },
        new() { Season = "SUMMER", StartDay = 19, StartMonth = 6, EndDay = 27, EndMonth = 10 },
        new() { Season = "AUTUMN", StartDay = 28, StartMonth = 10, EndDay = 13, EndMonth = 12 },
    ];
}

public class SeasonDateRange
{
    public string Season { get; set; } = "SUMMER";
    public int StartDay { get; set; } = 1;
    public int StartMonth { get; set; } = 1;
    public int EndDay { get; set; } = 31;
    public int EndMonth { get; set; } = 12;
}

public class GlobalRain
{
    public bool Enabled { get; set; } = true;
    public double IntensityMultiplier { get; set; } = 1;
    public double ChanceMultiplier { get; set; } = 1;
    public double MaxIntensity { get; set; } = 1;

    // client only: how strong rain looks
    public double VisualMultiplier { get; set; } = 1;
}

public class SeasonRain
{
    public bool Enabled { get; set; } = true;
    public double IntensityMultiplier { get; set; } = 1;
    public double ChanceMultiplier { get; set; } = 1;
    public double MaxIntensity { get; set; } = 1;
}

public class FogSettings
{
    public double Multiplier { get; set; } = 1;
    public double Max { get; set; } = 1;
    public bool Clear { get; set; }
}

public class SnowSettings
{
    // true, false or "auto" (on in WINTER only)
    public JsonElement Enabled { get; set; } = JsonDocument.Parse("\"auto\"").RootElement.Clone();
    public double Amount { get; set; } = 1;

    [JsonIgnore]
    public bool? EnabledValue => Enabled.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when bool.TryParse(Enabled.GetString(), out var on) => on,
        _ => null,
    };
}

public class Range
{
    // null: no limit on that side
    public double? Min { get; set; }
    public double? Max { get; set; }

    internal double Keep(double value) => Math.Min(Math.Max(value, Min ?? double.MinValue), Max ?? double.MaxValue);
}

public class SeasonSettings
{
    public Dictionary<string, double>? PresetWeights { get; set; }
    public SeasonRain Rain { get; set; } = new();
    public FogSettings Fog { get; set; } = new();
    public Range? Clouds { get; set; }
    public Range? WindSpeed { get; set; }
    public double? WindGustinessMax { get; set; }
    public Range? Temperature { get; set; }
}

// A number too big for a double reads as infinity, which breaks the maths and can't be sent as JSON: refuse it.
public sealed class FiniteDouble : JsonConverter<double>
{
    public override double Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.GetDouble() is var value && double.IsFinite(value) ? value : throw new JsonException("The number is too big.");

    public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options) => writer.WriteNumberValue(value);
}

// What one season ends up with once the global and per-season values are combined. null: SPT's own value.
public sealed class EffectiveSeason
{
    public required Season Season { get; init; }
    public required Dictionary<WeatherPreset, double>? Weights { get; init; }
    public required double RainChance { get; init; }
    public required bool RainEnabled { get; init; }
    public required double RainIntensityMultiplier { get; init; }
    public required double RainMax { get; init; }
    public required double FogMultiplier { get; init; }
    public required double FogMax { get; init; }
    public required bool FogClear { get; init; }
    public required Range? Clouds { get; init; }
    public required Range? WindSpeed { get; init; }
    public required double? WindGustinessMax { get; init; }
    public required Range? Temperature { get; init; }

    public bool ChangesRain => !RainEnabled || RainIntensityMultiplier != 1 || RainMax < 1;
    public bool ChangesFog => FogClear || FogMultiplier != 1 || FogMax < 1;

    // The chances SPT picks its next weather from: SPT's own (or another mod's), unless this mod's config changes them.
    public Dictionary<WeatherPreset, double> WeightsFrom(Dictionary<WeatherPreset, double> spt)
    {
        if (Weights == null && RainChance == 1)
        {
            return spt;
        }

        var weights = new Dictionary<WeatherPreset, double>(Weights ?? spt);
        if (weights.TryGetValue(WeatherPreset.RAINY, out var rainy))
        {
            weights[WeatherPreset.RAINY] = rainy * RainChance;
        }

        foreach (var none in weights.Where(w => w.Value <= 0).Select(w => w.Key).ToList())
        {
            weights.Remove(none);
        }

        if (weights.Count == 0)
        {
            return new() { [WeatherPreset.SUNNY] = 1 };
        }

        // Scaled to add up to 100: SPT takes 1 off a preset's weight each time it is picked, which would even out
        // small weights (0.4, 0.1, 0.5) to a third each. SPT's own weights stay on SPT's scale.
        if (Weights != null)
        {
            var total = weights.Values.Sum();
            foreach (var preset in weights.Keys.ToList())
            {
                weights[preset] = weights[preset] / total * 100;
            }
        }

        return weights;
    }
}
