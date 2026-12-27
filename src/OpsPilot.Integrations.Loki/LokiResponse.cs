using System.Globalization;
using System.Text.Json;
using OpsPilot.Domain;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Loki;

internal static class LokiResponse
{
    public static bool IsSuccess(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("status", out JsonElement status)
        && status.ValueKind == JsonValueKind.String
        && status.ValueEquals("success");

    public static Result<LogQueryResult> Parse(JsonElement root, int limit)
    {
        if (!IsSuccess(root))
        {
            return ProviderErrors.InvalidResponse;
        }

        try
        {
            JsonElement data = root.GetProperty("data");
            if (data.GetProperty("resultType").GetString() != "streams")
            {
                return ProviderErrors.UnsupportedResult;
            }

            var entries = new List<(long Nanoseconds, LogEntry Entry)>();
            foreach (JsonElement stream in data.GetProperty("result").EnumerateArray())
            {
                JsonElement values = stream.GetProperty("values");
                // Loki was asked for one more than the limit and never sends more than that.
                if (entries.Count + values.GetArrayLength() > limit + 1)
                {
                    return ProviderErrors.QueryLimitExceeded;
                }

                Dictionary<string, string> labels = ParseLabels(stream.GetProperty("stream"));
                entries.AddRange(values.EnumerateArray().Select(value => ParseEntry(value, labels)));
            }

            // Loki orders entries only within a stream.
            LogEntry[] ordered = [.. entries.OrderBy(x => x.Nanoseconds).Take(limit).Select(x => x.Entry)];

            return new LogQueryResult(ordered, entries.Count > limit);
        }
        catch (Exception exception) when (exception
            is KeyNotFoundException
            or InvalidOperationException
            or FormatException
            or OverflowException
            or IndexOutOfRangeException
            or ArgumentException)
        {
            return ProviderErrors.InvalidResponse;
        }
    }

    private static Dictionary<string, string> ParseLabels(JsonElement stream) =>
        stream.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString() ?? throw new FormatException());

    private static (long Nanoseconds, LogEntry Entry) ParseEntry(JsonElement value, Dictionary<string, string> labels)
    {
        long nanoseconds = long.Parse(
            value[0].GetString() ?? throw new FormatException(),
            NumberStyles.None,
            CultureInfo.InvariantCulture
        );
        string message = value[1].GetString() ?? throw new FormatException();

        return (
            nanoseconds,
            new LogEntry(DateTimeOffset.UnixEpoch.AddTicks(nanoseconds / TimeSpan.NanosecondsPerTick), message, labels)
        );
    }
}
