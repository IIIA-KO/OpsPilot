using System.Text;
using System.Text.Json;
using OpsPilot.Application.Evidence;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.Tests.Evidence;

public sealed class EvidenceCollectorTests
{
    [Fact]
    public async Task Collect_ShouldAskForEveryFixedSignalWithServiceAndRangeUpToNow()
    {
        var harness = new EvidenceHarness(serviceName: "payment-api");

        await harness.CollectAsync();

        Assert.Equal(
            [EvidenceSignal.RequestRate, EvidenceSignal.ErrorRate, EvidenceSignal.Latency, EvidenceSignal.ErrorLogs],
            harness.Queries.Select(x => x.Signal).Order()
        );
        Assert.All(harness.Queries, x =>
        {
            Assert.Equal("payment-api", x.ServiceName);
            Assert.Equal("service", x.ServiceLabel);
            Assert.Equal(EvidenceHarness.Now.AddHours(-1), x.TimeRange.Start);
            Assert.Equal(EvidenceHarness.Now, x.TimeRange.End);
        });
        Assert.All(harness.Collections, x => Assert.Equal(CollectionOutcome.NoData, x.Outcome));
    }

    [Fact]
    public async Task Collect_ShouldNormalizeLogs()
    {
        var harness = new EvidenceHarness
        {
            Entries = _ =>
            [
                EvidenceHarness.Log("it broke", ("service", "api"), ("level", "ERR")),
                EvidenceHarness.Log("no level", ("detected_level", "strange")),
            ],
        };

        await harness.CollectAsync();

        EvidenceItem first = harness.Items[0];
        var content = JsonElement.Parse(first.Content);
        Assert.Equal(EvidenceType.Log, first.Type);
        Assert.Equal(EvidenceSignal.ErrorLogs, first.Signal);
        Assert.Equal("Prometheus", first.Source);
        Assert.Equal("Error from api: it broke", first.Summary);
        Assert.Equal(EvidenceHarness.Now.AddMinutes(-5), first.EventTimestamp);
        Assert.Equal(EvidenceHarness.Now, first.CollectedAt);
        Assert.Equal("Error", content.GetProperty("severity").GetString());
        Assert.Equal("api", content.GetProperty("service").GetString());
        Assert.Equal("ERR", content.GetProperty("attributes").GetProperty("level").GetString());
        Assert.False(content.GetProperty("isMessageCut").GetBoolean());
        Assert.False(JsonElement.Parse(harness.Items[1].Content).TryGetProperty("severity", out _));
        Assert.Equal("Log from unknown service: no level", harness.Items[1].Summary);
    }

    [Fact]
    public async Task Collect_ShouldSummarizeMetricsWithoutUnusableValues()
    {
        var harness = new EvidenceHarness
        {
            Series = query => query.Signal switch
            {
                EvidenceSignal.RequestRate => [EvidenceHarness.Metric("api", 2, double.NaN, 6, 4)],
                EvidenceSignal.ErrorRate => [EvidenceHarness.Metric("api", 0, 3)],
                _ => [EvidenceHarness.Metric("api", double.NaN, double.PositiveInfinity)],
            },
        };

        await harness.CollectAsync();

        JsonElement rate = Summary(harness, EvidenceSignal.RequestRate);
        Assert.Equal(2, rate.GetProperty("minimum").GetDouble());
        Assert.Equal(6, rate.GetProperty("maximum").GetDouble());
        Assert.Equal(EvidenceHarness.Now.AddMinutes(-2), rate.GetProperty("maximumAt").GetDateTimeOffset());
        Assert.Equal(4, rate.GetProperty("average").GetDouble());
        Assert.Equal(100, rate.GetProperty("changePercent").GetDouble());
        Assert.Equal(3, rate.GetProperty("sampleCount").GetInt32());
        Assert.Equal(1, rate.GetProperty("ignoredSampleCount").GetInt32());
        Assert.False(Summary(harness, EvidenceSignal.ErrorRate).TryGetProperty("changePercent", out _));
        Assert.Equal(CollectionOutcome.NoData, harness.Collections.Single(x => x.Signal == EvidenceSignal.Latency).Outcome);
    }

    [Fact]
    public async Task Collect_ShouldRemoveSecretsBeforeCutting()
    {
        const string Secret = "hunter2-secret-value";
        string longMessage = $"{new string('x', 1000 - 20)} password={Secret} {new string('y', 2000)}";
        var harness = new EvidenceHarness
        {
            Options = new EvidenceOptions { MaximumSingleEvidenceItemBytes = 1024 },
            Entries = _ =>
            [
                EvidenceHarness.Log(longMessage),
                EvidenceHarness.Log(
                    "Cookie: session=hunter2-secret-value",
                    ("authorization", Secret),
                    ("url", $"https://user:{Secret}@db/x"),
                    ("nul", $"pass\0word={Secret}")
                ),
            ],
            Series = _ =>
            [
                EvidenceHarness.Metric("api", 1) with
                {
                    Labels = new Dictionary<string, string> { ["api_key"] = Secret, ["service"] = $"token={Secret}" },
                },
            ],
        };

        await harness.CollectAsync();

        Assert.Equal(5, harness.Items.Count);
        Assert.All(harness.Items, x =>
        {
            Assert.DoesNotContain("hunter2", x.Content, StringComparison.Ordinal);
            Assert.DoesNotContain("hunter2", x.Summary, StringComparison.Ordinal);
            Assert.DoesNotContain("\\u0000", x.Content, StringComparison.Ordinal);
            Assert.InRange(Encoding.UTF8.GetByteCount(x.Content), 1, 1024);
        });
        EvidenceItem cut = harness.Items.Single(x => x.Summary!.Contains("xxx", StringComparison.Ordinal));
        Assert.True(JsonElement.Parse(cut.Content).GetProperty("isMessageCut").GetBoolean());
        Assert.InRange(Encoding.UTF8.GetByteCount(cut.Content), 1000, 1024);
    }

    [Fact]
    public async Task Collect_ShouldLeaveItemOut_WhenItIsOutsideTheRangeOrDoesNotFit()
    {
        var harness = new EvidenceHarness
        {
            Options = new EvidenceOptions { MaximumSingleEvidenceItemBytes = 1024 },
            Entries = _ =>
            [
                EvidenceHarness.Log("outside the range") with { Timestamp = DateTimeOffset.UnixEpoch },
                EvidenceHarness.Log("labels do not fit", ("big", new string('b', 1000)), ("bigger", new string('c', 1000))),
                EvidenceHarness.Log("fine"),
            ],
        };

        await harness.CollectAsync();

        Assert.Equal("Log from unknown service: fine", Assert.Single(harness.Items).Summary);
        EvidenceCollection logs = harness.Collections.Single(x => x.Signal == EvidenceSignal.ErrorLogs);
        Assert.Equal(2, logs.WithheldCount);
        Assert.Contains(
            "2 item(s) were left out",
            (await harness.ContextAsync()).Json,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Collect_ShouldWithholdItem_WhenRemovingItsSecretsTimesOut()
    {
        var harness = new EvidenceHarness
        {
            Entries = _ =>
            [
                EvidenceHarness.Log(string.Concat(Enumerable.Repeat("token=[\"", 150_000))),
                EvidenceHarness.Log("fine"),
            ],
        };

        await harness.CollectAsync();

        Assert.Equal("Log from unknown service: fine", Assert.Single(harness.Items).Summary);
        Assert.Equal(1, harness.Collections.Single(x => x.Signal == EvidenceSignal.ErrorLogs).WithheldCount);
    }

    [Fact]
    public async Task Collect_ShouldStopAndSayTheResultIsCut_WhenRemovingSecretsTakesTooLong()
    {
        var harness = new EvidenceHarness
        {
            Options = new EvidenceOptions { MaximumRedactionSecondsPerQuery = 0 },
            Entries = _ => [EvidenceHarness.Log("never cleaned, so never stored")],
        };

        await harness.CollectAsync();

        Assert.Empty(harness.Items);
        Assert.True(harness.Collections.Single(x => x.Signal == EvidenceSignal.ErrorLogs).IsTruncated);
    }

    [Fact]
    public async Task Collect_ShouldKeepServiceAndHideSensitiveLabels_WhenThereAreTooManyLabels()
    {
        (string, string)[] labels =
        [
            .. Enumerable.Range(0, 60).Select(x => ($"a{x:00}", "x")),
            ("service", "api"),
            ("a.pass\0word", "plain-secret"),
            ("a.long", new string('l', 10_001)),
        ];
        var harness = new EvidenceHarness { Entries = _ => [EvidenceHarness.Log("it broke", labels)] };

        await harness.CollectAsync();

        EvidenceItem item = Assert.Single(harness.Items);
        Assert.Equal("Log from api: it broke", item.Summary);
        Assert.DoesNotContain("plain-secret", item.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("lll", item.Content, StringComparison.Ordinal);
        Assert.Equal(13, JsonElement.Parse(item.Content).GetProperty("labelsLeftOut").GetInt32());
    }

    [Fact]
    public async Task Collect_ShouldStayWithinTotalLimits_WhenEverySourceReturnsTooMuch()
    {
        var harness = new EvidenceHarness(integrations: 3)
        {
            Options = new EvidenceOptions
            {
                MaximumLogEntries = 30,
                MaximumEvidenceItems = 66,
                MaximumEvidencePayloadBytes = 40_000,
                MaximumSingleEvidenceItemBytes = 1024,
            },
            Entries = limit => [.. Enumerable.Range(0, limit + 1).Select(x => EvidenceHarness.Log($"{x} {new string('m', 5000)}"))],
            Series = _ => [.. Enumerable.Range(0, 200).Select(x => EvidenceHarness.Metric($"service-{x}", x))],
        };

        await harness.CollectAsync();

        Assert.InRange(harness.Items.Count, 1, 66);
        Assert.InRange(harness.Items.Count(x => x.Type == EvidenceType.Log), 1, 30);
        Assert.InRange(harness.Items.Sum(x => Encoding.UTF8.GetByteCount(x.Content)), 1, 40_000);
        Assert.Equal(12, harness.Collections.Count);
        Assert.All(harness.Collections, x =>
        {
            Assert.True(x.IsTruncated);
            Assert.True(x.ItemCount > 0);
        });
        Assert.Contains(harness.Items, x => x.Summary!.Contains("service-199", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Context_ShouldBeTheSame_WhenEvidenceIsReadInAnotherOrder()
    {
        var harness = new EvidenceHarness(integrations: 2, serviceName: "api")
        {
            Entries = _ => [EvidenceHarness.Log("one"), EvidenceHarness.Log("two"), EvidenceHarness.Log("three")],
            Series = _ => [EvidenceHarness.Metric("api", 1), EvidenceHarness.Metric("db", 2)],
        };
        await harness.CollectAsync();

        InvestigationContext first = await harness.ContextAsync();
        harness.Items.Reverse();
        harness.Collections.Reverse();
        InvestigationContext second = await harness.ContextAsync();

        Assert.Equal(first.Json, second.Json);
        Assert.Equal(harness.Items.Count, first.EvidenceIds.Count);
        var context = JsonElement.Parse(first.Json);
        Assert.Equal(harness.Details.Id, context.GetProperty("investigation").GetProperty("id").GetGuid());
        Assert.Equal(
            Enumerable.Range(1, harness.Items.Count).Select(x => $"E{x}"),
            context.GetProperty("evidence").EnumerateArray().Select(x => x.GetProperty("id").GetString())
        );
        Assert.Equal(harness.Items.Where(x => x.Type == EvidenceType.Metric).Select(x => x.Id).ToHashSet(), first.MetricIds);
        Assert.False(first.IsIncomplete);
        Assert.All(
            context.GetProperty("evidence").EnumerateArray().Zip(first.EvidenceIds),
            x => Assert.Equal(harness.Items.Single(y => y.Id == x.Second).Summary, x.First.GetProperty("summary").GetString())
        );
        Assert.DoesNotContain("hunter2", first.Json, StringComparison.Ordinal);
        Assert.Contains("\"impact\":\"Customers wait, ", first.Json, StringComparison.Ordinal);
        Assert.Equal(8, context.GetProperty("collectionMetadata").GetProperty("sources").GetArrayLength());
        Assert.Equal(8, context.GetProperty("collectionMetadata").GetProperty("limitations").GetArrayLength());
        Assert.Contains("before the incident window ended", first.Json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Context_ShouldHideLabel_WhenItWasStoredBeforeItsNameCountedAsSensitive()
    {
        var harness = new EvidenceHarness();
        harness.Items.Add(new EvidenceItem(
            harness.Details.WorkspaceId,
            harness.Details.Id,
            harness.Details.IntegrationIds[0],
            EvidenceType.Log,
            EvidenceSignal.ErrorLogs,
            "Loki",
            "Error from api: failed",
            """{"message":"failed","attributes":{"region":"eu","session_id":"9f8e7d6c"}}""",
            EvidenceHarness.Now,
            EvidenceHarness.Now
        ));

        InvestigationContext context = await harness.ContextAsync();

        Assert.Contains("\"session_id\":\"[REDACTED]\"", context.Json, StringComparison.Ordinal);
        Assert.Contains("\"region\":\"eu\"", context.Json, StringComparison.Ordinal);
        Assert.DoesNotContain("9f8e7d6c", context.Json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Context_ShouldStayWithinItsLimitAndSayWhatIsMissing()
    {
        var harness = new EvidenceHarness
        {
            Options = new EvidenceOptions { MaximumContextCharacters = 40_000 },
            Entries = limit => [.. Enumerable.Range(0, limit).Select(x => EvidenceHarness.Log($"{x} {new string('<', 500)}"))],
            Series = query => query.Signal == EvidenceSignal.Latency ? [] : [EvidenceHarness.Metric("api", 1)],
        };
        await harness.CollectAsync();

        InvestigationContext context = await harness.ContextAsync();

        Assert.InRange(context.Json.Length, 30_000, 40_000);
        Assert.True(context.IsIncomplete);
        Assert.InRange(context.EvidenceIds.Count, 1, harness.Items.Count - 1);
        Assert.Equal(harness.Items.Count, context.TotalEvidenceCount);
        Assert.Contains(
            $"{harness.Items.Count - context.EvidenceIds.Count} of {harness.Items.Count} evidence items were left out",
            context.Json,
            StringComparison.Ordinal
        );
        Assert.Contains("Latency from Prometheus", context.Json, StringComparison.Ordinal);
        Assert.Superset(
            harness.Items.Where(x => x.Type == EvidenceType.Metric).Select(x => x.Id).ToHashSet(),
            context.EvidenceIds.ToHashSet()
        );
    }

    [Fact]
    public async Task Context_ShouldKeepTheWorstSeries_WhenManyHealthyOnesDoNotFit()
    {
        var harness = new EvidenceHarness
        {
            Options = new EvidenceOptions { MaximumContextCharacters = 40_000, MaximumEvidenceItems = 1000 },
            Series = query => query.Signal == EvidenceSignal.ErrorRate
                ?
                [
                    .. Enumerable.Range(0, 150).Select(x => EvidenceHarness.Metric($"healthy-{x}", 0, 0, 0)),
                    EvidenceHarness.Metric("broken", 0, 0, 7),
                ]
                : [],
        };
        await harness.CollectAsync();

        InvestigationContext context = await harness.ContextAsync();

        Assert.InRange(context.EvidenceIds.Count, 1, harness.Items.Count - 1);
        Assert.Contains("ErrorRate of broken", context.Json, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultLimits_ShouldBeValid()
    {
        Assert.True(new EvidenceOptions().IsValid);
    }

    private static JsonElement Summary(EvidenceHarness harness, EvidenceSignal signal) =>
        JsonElement.Parse(harness.Items.Single(x => x.Signal == signal).Content).GetProperty("calculatedSummary");
}
