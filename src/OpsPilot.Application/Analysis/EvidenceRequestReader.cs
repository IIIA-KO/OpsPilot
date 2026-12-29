using System.Text.Json;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.Analysis;

internal sealed record RequestedList(IReadOnlyList<RequestedEvidence> Items, int DroppedCount);

// Reads leniently: a request that breaks the rules must still be stored as rejected, so it cannot fail the whole answer.
internal static class EvidenceRequestReader
{
    // Null when the text is not an answer at all.
    public static RequestedList? Read(string text, int maximumCount)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("requests", out JsonElement requests)
                || requests.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            return new RequestedList(
                [
                    .. requests.EnumerateArray().Take(maximumCount).Select(x => new RequestedEvidence(
                        Text(x, "signal"),
                        Text(x, "service")?.Trim(),
                        Time(x, "from"),
                        Time(x, "to"),
                        Text(x, "reason")
                    )),
                ],
                Math.Max(0, requests.GetArrayLength() - maximumCount)
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement request, string name)
    {
        try
        {
            return request.ValueKind == JsonValueKind.Object
                && request.TryGetProperty(name, out JsonElement value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
        }
        // Half of a surrogate pair.
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // Without an offset the time is UTC, as the prompt says, and never the time zone of this machine.
    private static DateTimeOffset? Time(JsonElement request, string name)
    {
        if (Text(request, name) is null || !request.GetProperty(name).TryGetDateTime(out DateTime time))
        {
            return null;
        }

        return time.Kind == DateTimeKind.Unspecified
            ? new DateTimeOffset(time, TimeSpan.Zero)
            : new DateTimeOffset(time.ToUniversalTime());
    }
}
