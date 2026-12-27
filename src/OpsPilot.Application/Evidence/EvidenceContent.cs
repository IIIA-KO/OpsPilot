using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace OpsPilot.Application.Evidence;

internal sealed record LogContent(
    DateTimeOffset Timestamp,
    string? Severity,
    string? Service,
    string Message,
    bool IsMessageCut,
    IReadOnlyDictionary<string, string> Attributes,
    int? LabelsLeftOut
);

internal sealed record MetricContent(
    string? MetricName,
    string Unit,
    IReadOnlyDictionary<string, string> Labels,
    int? LabelsLeftOut,
    ContentTimeRange TimeRange,
    double StepSeconds,
    CalculatedSummary CalculatedSummary
);

internal sealed record ContentTimeRange(DateTimeOffset From, DateTimeOffset To);

internal sealed record CalculatedSummary(
    double Minimum,
    double Maximum,
    DateTimeOffset MaximumAt,
    double Average,
    double First,
    double Last,
    double? ChangePercent,
    int SampleCount,
    int IgnoredSampleCount
);

internal static class EvidenceJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
