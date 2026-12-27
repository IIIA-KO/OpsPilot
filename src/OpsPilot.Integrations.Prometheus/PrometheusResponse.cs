using System.Globalization;
using System.Text.Json;
using OpsPilot.Domain;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Prometheus;

internal static class PrometheusResponse
{
    private const string MetricNameLabel = "__name__";

    public static Result<MetricQueryResult> Parse(JsonElement root, IntegrationLimits limits)
    {
        try
        {
            if (root.GetProperty("status").GetString() != "success")
            {
                return ProviderErrors.InvalidResponse;
            }

            JsonElement data = root.GetProperty("data");
            string? resultType = data.GetProperty("resultType").GetString();
            if (resultType is not ("vector" or "matrix"))
            {
                return ProviderErrors.UnsupportedResult;
            }

            JsonElement result = data.GetProperty("result");
            var series = new List<MetricSeries>();
            foreach (JsonElement item in result.EnumerateArray().Take(limits.MaximumSeries))
            {
                if (item.TryGetProperty("histogram", out _) || item.TryGetProperty("histograms", out _))
                {
                    return ProviderErrors.UnsupportedResult;
                }

                MetricSample[] samples = resultType == "vector"
                    ? [ParseSample(item.GetProperty("value"))]
                    : [.. item.GetProperty("values").EnumerateArray().Select(ParseSample)];
                if (samples.Length > limits.MaximumSamplesPerSeries)
                {
                    return ProviderErrors.QueryLimitExceeded;
                }

                series.Add(ParseSeries(item.GetProperty("metric"), samples));
            }

            return new MetricQueryResult(series, result.GetArrayLength() > limits.MaximumSeries);
        }
        catch (Exception exception) when (exception
            is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            return ProviderErrors.InvalidResponse;
        }
    }

    private static MetricSeries ParseSeries(JsonElement metric, MetricSample[] samples)
    {
        var labels = new Dictionary<string, string>();
        string? name = null;
        foreach (JsonProperty label in metric.EnumerateObject())
        {
            string value = label.Value.GetString() ?? throw new FormatException();
            if (label.Name == MetricNameLabel)
            {
                name = value;
            }
            else
            {
                labels[label.Name] = value;
            }
        }

        return new MetricSeries(name, labels, samples);
    }

    private static MetricSample ParseSample(JsonElement sample)
    {
        if (sample.GetArrayLength() != 2)
        {
            throw new FormatException();
        }

        return new MetricSample(
            DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(sample[0].GetDouble() * 1000)),
            ParseValue(sample[1].GetString())
        );
    }

    private static double ParseValue(string? value) =>
        value switch
        {
            "NaN" => double.NaN,
            "+Inf" or "Inf" => double.PositiveInfinity,
            "-Inf" => double.NegativeInfinity,
            null => throw new FormatException(),
            _ => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture),
        };
}
