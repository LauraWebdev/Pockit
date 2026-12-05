using System.Text.Json;
using System.Text.Json.Serialization;
using Pockit.Core.Api;

namespace Pockit.Core.Cores;

/// <summary>What a check of the AI report found</summary>
public enum AiSignal
{
    Suspected,
    Declared,
    Human,
}

/// <summary>How likely a core was made with AI</summary>
public enum AiUse
{
    Unknown,
    None,
    Likely,
    Used,
}

/// <param name="Check">The group of the check</param>
/// <param name="Name">What was checked</param>
/// <param name="Score">0 to 1: how likely AI was used</param>
/// <param name="Evidence">The reason</param>
public sealed record AiFinding(string Check, string Name, AiSignal Signal, double Score, IReadOnlyList<string> Evidence);

/// <summary>The AI report of one core</summary>
/// <param name="Score">0 to 1: how likely AI was used</param>
/// <param name="CheckedAt">When the checks ran</param>
public sealed record CoreAiReport(double Score, DateTimeOffset? CheckedAt, IReadOnlyList<AiFinding> Findings)
{
    public bool IsDeclared => Findings.Any(f => f.Signal == AiSignal.Declared);

    /// <summary>Sorts a core by AI usage</summary>
    /// <param name="report">The core's report, <see langword="null"/> when the report doesn't list it</param>
    /// <param name="declaredTools">The <c>declare_ai</c> list of the core's release</param>
    public static AiUse Classify(CoreAiReport? report, IReadOnlyList<string>? declaredTools)
    {
        if (declaredTools is { Count: > 0 } || report?.IsDeclared == true || report?.Score >= 1)
        {
            return AiUse.Used;
        }

        return report is null ? AiUse.Unknown : report.Score > 0 ? AiUse.Likely : AiUse.None;
    }
}

/// <summary>Reads the openFPGA AI check</summary>
public sealed class AiCheckClient(CachedApiClient api)
{
    public const string ReportUrl = "https://openfpga-library.github.io/openfpga-ai-check/ai_report.json";

    public static Uri AboutUrl { get; } = new("https://github.com/openfpga-library/openfpga-ai-check");

    public static TimeSpan MaxAge { get; } = TimeSpan.FromDays(1);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new SignalScoreConverter() },
    };

    /// <summary>The reports of all checked cores by core id</summary>
    /// <exception cref="ApiException">Server can't be reached</exception>
    public async Task<ApiResult<IReadOnlyDictionary<string, CoreAiReport>>> GetReportsAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        var result = await api.GetJsonAsync<Dictionary<string, ReportItem?>>(ReportUrl, MaxAge, Options, refresh, cancellationToken: cancellationToken).ConfigureAwait(false);

        // Sort by newest run
        return result.Map<IReadOnlyDictionary<string, CoreAiReport>>(items => items
            .Where(item => item.Value?.OverallScore is not null)
            .Select(item => (Id: item.Key, Report: ToReport(item.Value!)))
            .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.MaxBy(item => item.Report.CheckedAt ?? DateTimeOffset.MinValue).Report,
                StringComparer.OrdinalIgnoreCase));
    }

    private static CoreAiReport ToReport(ReportItem item)
    {
        var findings = (item.Results ?? [])
            .SelectMany(check => (check.Value ?? []).OfType<FindingItem>().Where(f => f.Score is not null)
                .Select(f => new AiFinding(check.Key, f.Name ?? check.Key, f.Score!.Signal, f.Score.Value, f.Output ?? [])))
            .OrderByDescending(f => f.Signal == AiSignal.Declared)
            .ThenByDescending(f => f.Score)
            .ToArray();

        var checkedAt = item.LastRun is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : (DateTimeOffset?)null;
        return new CoreAiReport(Math.Clamp(item.OverallScore!.Value, 0, 1), checkedAt, findings);
    }

    private sealed record ReportItem(long? LastRun, Dictionary<string, List<FindingItem?>?>? Results, double? OverallScore);

    private sealed record FindingItem(string? Name, SignalScore? Score, List<string>? Output);

    private sealed record SignalScore(AiSignal Signal, double Value);

    private sealed class SignalScoreConverter : JsonConverter<SignalScore>
    {
        public override SignalScore? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.String)
            {
                return root.GetString() switch
                {
                    "DeclaredAi" => new SignalScore(AiSignal.Declared, 1),
                    "GuaranteeHuman" => new SignalScore(AiSignal.Human, 0),
                    _ => null,
                };
            }

            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("SuspectedAi", out var value) && value.TryGetDouble(out var score)
                ? new SignalScore(AiSignal.Suspected, Math.Clamp(score, 0, 1))
                : null;
        }

        public override void Write(Utf8JsonWriter writer, SignalScore value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
