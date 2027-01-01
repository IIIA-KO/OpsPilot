using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class EvidenceTests : DatabaseTest
{
    private static readonly EvidenceSignal[] MetricSignals =
        [EvidenceSignal.RequestRate, EvidenceSignal.ErrorRate, EvidenceSignal.Latency];

    private static readonly Guid Prometheus = TestIntegrations.IdFor(TestHost.WorkspaceOne);

    private FakeTelemetry Telemetry => this.Host.Telemetry;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Process_ShouldStoreEvidenceOfEverySourceWithItsOrigin()
    {
        (Guid id, Guid loki) = await this.CreateAsync();

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        EvidenceItem[] items = await this.ItemsAsync(id);
        Assert.Equal(4, items.Length);
        Assert.All(items, x => Assert.Equal(TestHost.WorkspaceOne, x.WorkspaceId));
        Assert.All(items, x => Assert.Equal(TestHost.Start, x.CollectedAt));
        Assert.All(items, x => Assert.Equal(TestHost.Start.AddHours(-1), x.EventTimestamp));
        Assert.Equal(3, items.Count(x => x.Type == EvidenceType.Metric && x.SourceIntegrationId == Prometheus));
        EvidenceItem log = Assert.Single(items, x => x.Type == EvidenceType.Log);
        Assert.Equal(loki, log.SourceIntegrationId);
        Assert.Equal("Loki", log.Source);
        Assert.Equal("Log from api: login failed, password=[REDACTED]", log.Summary);
        Assert.DoesNotContain("hunter2", log.Content, StringComparison.Ordinal);
        EvidenceCollection[] collections = await this.CollectionsAsync(id);
        Assert.Equal(4, collections.Length);
        Assert.All(collections, x => Assert.Equal((CollectionOutcome.Collected, 1), (x.Outcome, x.ItemCount)));
        Assert.Equal("logql", collections.Single(x => x.Signal == EvidenceSignal.ErrorLogs).Query);
    }

    [Fact]
    public async Task Process_ShouldAskOnlyForWhatIsMissing_WhenASourceFailsForAMoment()
    {
        (Guid id, _) = await this.CreateAsync();
        this.FailLogs(ProviderErrors.Unavailable);

        ProcessingResult first = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        Guid[] kept = [.. (await this.ItemsAsync(id)).Select(x => x.Id)];
        this.Telemetry.TakeQueries();
        this.Telemetry.Answer = (_, _) => Task.FromResult<Error?>(null);
        this.Host.Clock.Advance(TimeSpan.FromSeconds(5));
        ProcessingResult second = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.RetryScheduled, first.Outcome);
        Assert.Equal(3, kept.Length);
        Assert.Equal(ProcessingOutcome.Completed, second.Outcome);
        Assert.Equal([EvidenceSignal.ErrorLogs], this.Telemetry.TakeQueries());
        Guid[] all = [.. (await this.ItemsAsync(id)).Select(x => x.Id)];
        Assert.Equal(4, all.Length);
        Assert.Superset(kept.ToHashSet(), all.ToHashSet());
        Assert.All(await this.CollectionsAsync(id), x => Assert.Null(x.ErrorCode));
    }

    [Theory]
    [InlineData(2, 5)]
    [InlineData(90, 90)]
    [InlineData(86400, 300)]
    public async Task Process_ShouldWaitAsLongAsTheSourceAsks(int retryAfterSeconds, int expectedSeconds)
    {
        await this.CreateAsync();
        this.FailLogs(new ThrottledError(ProviderErrors.RateLimited, TimeSpan.FromSeconds(retryAfterSeconds)));

        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(TestHost.Start.AddSeconds(expectedSeconds), (await this.Host.JobAsync()).AvailableAt);
    }

    [Fact]
    public async Task Process_ShouldContinueWithAGap_WhenASourceStillFailsOnTheLastAttempt()
    {
        (Guid id, _) = await this.CreateAsync();
        this.FailLogs(ProviderErrors.Unavailable);

        ProcessingResult result = await this.RunAllAttemptsAsync();

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Equal(3, (await this.Host.JobAsync()).Attempts);
        Assert.Equal(3, (await this.ItemsAsync(id)).Length);
        EvidenceCollection gap = Assert.Single(await this.CollectionsAsync(id), x => x.Outcome == CollectionOutcome.Failed);
        Assert.Equal(ProviderErrors.Unavailable.Code, gap.ErrorCode);
        Assert.Equal(ProviderErrors.Unavailable.Description, gap.ErrorMessage);
        InvestigationContext context = await this.ContextAsync(id);
        Assert.True(context.IsIncomplete);
        Assert.Contains("ErrorLogs from Loki", context.Json, StringComparison.Ordinal);
        Assert.Contains("is missing", context.Json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Process_ShouldContinueWithAGap_WhenASourceNeverAnswersOnTheLastAttempt()
    {
        (Guid id, _) = await this.CreateAsync();
        this.FailLogs(ProviderErrors.Unavailable);
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        this.Host.Clock.Advance(TimeSpan.FromSeconds(5));
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        this.Host.Clock.Advance(TimeSpan.FromSeconds(10));
        this.Telemetry.Answer = async (_, cancellationToken) =>
        {
            this.Host.Clock.Advance(TimeSpan.FromSeconds(481));
            await Task.Delay(Timeout.Infinite, cancellationToken);

            return null;
        };

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        EvidenceCollection gap = Assert.Single(await this.CollectionsAsync(id), x => x.Outcome == CollectionOutcome.Failed);
        Assert.Equal(ProviderErrors.Timeout.Code, gap.ErrorCode);
    }

    [Fact]
    public async Task Process_ShouldContinueAtOnce_WhenAFailureIsPermanent()
    {
        (Guid id, _) = await this.CreateAsync();
        this.Telemetry.Answer = (signal, _) =>
            Task.FromResult<Error?>(signal == EvidenceSignal.ErrorLogs ? null : ProviderErrors.Unauthorized);

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Equal([EvidenceSignal.RequestRate, EvidenceSignal.ErrorLogs], this.Telemetry.TakeQueries());
        EvidenceCollection[] gaps = [.. (await this.CollectionsAsync(id)).Where(x => x.Outcome == CollectionOutcome.Failed)];
        Assert.Equal(MetricSignals, gaps.Select(x => x.Signal).Order());
        Assert.All(gaps, x => Assert.Equal(ProviderErrors.Unauthorized.Code, x.ErrorCode));
    }

    [Fact]
    public async Task Process_ShouldFailAndAskAgainAfterRetryByUser_WhenEverySourceFails()
    {
        (Guid id, _) = await this.CreateAsync();
        this.Telemetry.Answer = (_, _) => Task.FromResult<Error?>(ProviderErrors.Unauthorized);

        ProcessingResult failed = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Failed, failed.Outcome);
        Assert.Equal(EvidenceErrors.NoSourceAvailable.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
        this.Telemetry.TakeQueries();
        this.Telemetry.Answer = (_, _) => Task.FromResult<Error?>(null);
        Assert.IsType<InvestigationDetails>((await this.Host.RetryAsync(id)).Value);

        ProcessingResult retried = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Completed, retried.Outcome);
        Assert.Equal(4, this.Telemetry.TakeQueries().Length);
        Assert.Equal(4, (await this.ItemsAsync(id)).Length);
        Assert.All(await this.CollectionsAsync(id), x => Assert.Equal(CollectionOutcome.Collected, x.Outcome));
    }

    [Theory]
    [InlineData("status = 'Disabled'", "Integrations.Disabled")]
    [InlineData("deleted_at = now()", "Integrations.NotFound")]
    [InlineData("encrypted_credentials = '\\x01', encryption_key_version = '1'", "Integrations.CredentialsUnavailable")]
    public async Task Process_ShouldNotAskASourceThatMayNotBeUsed(string change, string code)
    {
        (Guid id, Guid loki) = await this.CreateAsync();
        await this.ExecuteAsync($"UPDATE integrations SET {change} WHERE id = '{loki}'");

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Equal(MetricSignals, this.Telemetry.TakeQueries());
        Assert.Equal(code, (await this.CollectionsAsync(id)).Single(x => x.Outcome == CollectionOutcome.Failed).ErrorCode);
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Error")]
    public async Task Process_ShouldAskASourceWhoseLastTestDidNotSucceed(string status)
    {
        (Guid id, Guid loki) = await this.CreateAsync();
        await this.ExecuteAsync($"UPDATE integrations SET status = '{status}' WHERE id = '{loki}'");

        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(4, (await this.ItemsAsync(id)).Length);
    }

    [Fact]
    public async Task Process_ShouldNotStoreEvidence_WhenInvestigationIsCancelledMeanwhile()
    {
        (Guid id, _) = await this.CreateAsync();
        this.Telemetry.Answer = async (signal, _) =>
        {
            if (signal == EvidenceSignal.ErrorLogs)
            {
                Assert.IsType<InvestigationDetails>((await this.Host.CancelAsync(id)).Value);
            }

            return null;
        };

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Cancelled, result.Outcome);
        Assert.Empty(await this.ItemsAsync(id));
        Assert.Empty(await this.CollectionsAsync(id));
    }

    [Fact]
    public async Task Process_ShouldNotStoreEvidence_WhenInvestigationIsCancelledDuringTheWrite()
    {
        (Guid id, _) = await this.CreateAsync();
        this.Telemetry.Answer = (signal, _) =>
        {
            if (signal == EvidenceSignal.Latency)
            {
                this.Host.Saves.BeforeNextSave(async () =>
                    Assert.IsType<InvestigationDetails>((await this.Host.CancelAsync(id)).Value));
            }

            return Task.FromResult<Error?>(null);
        };

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Cancelled, result.Outcome);
        Assert.Empty(await this.ItemsAsync(id));
    }

    [Fact]
    public async Task Process_ShouldStopAskingASource_WhenItIsDisabledMeanwhile()
    {
        (Guid id, _) = await this.CreateAsync();
        this.Telemetry.Answer = async (signal, _) =>
        {
            if (signal == EvidenceSignal.RequestRate)
            {
                await this.ExecuteAsync($"UPDATE integrations SET status = 'Disabled' WHERE id = '{Prometheus}'");
            }

            return null;
        };

        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal([EvidenceSignal.RequestRate, EvidenceSignal.ErrorLogs], this.Telemetry.TakeQueries());
        Assert.Equal(2, (await this.CollectionsAsync(id)).Count(x => x.ErrorCode == "Integrations.Disabled"));
    }

    [Fact]
    public async Task Process_ShouldAskASourceOnlyOncePerAttempt_WhenItTimesOut()
    {
        await this.CreateAsync();
        this.Telemetry.Answer = (_, _) => Task.FromResult<Error?>(ProviderErrors.Timeout);

        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal([EvidenceSignal.RequestRate, EvidenceSignal.ErrorLogs], this.Telemetry.TakeQueries());
    }

    [Fact]
    public async Task ListSelected_ShouldNotReturnIntegrationsOfAnotherWorkspace()
    {
        Assert.Empty(await this.Host.RunAsync((IIntegrationRepository x) =>
            x.ListSelectedAsync(TestHost.WorkspaceTwo, [Prometheus], Token)));
    }

    [Fact]
    public async Task Process_ShouldNotStoreEvidence_WhenAnotherWorkerTookTheJob()
    {
        (Guid id, _) = await this.CreateAsync();
        this.Telemetry.Answer = async (signal, _) =>
        {
            if (signal == EvidenceSignal.ErrorLogs)
            {
                this.Host.Clock.Advance(TestHost.Lease);
                await this.Host.ClaimedAsync("other");
            }

            return null;
        };

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.LeaseLost, result.Outcome);
        Assert.Empty(await this.ItemsAsync(id));
        Assert.Empty(await this.CollectionsAsync(id));
    }

    [Fact]
    public async Task ListItems_ShouldUseTheOrderOfThePage_WhenTheRowsAreStoredInAnotherOrder()
    {
        (Guid id, _) = await this.CreateAsync();
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        await this.ExecuteAsync(
            "WITH moved AS (DELETE FROM evidence RETURNING *) INSERT INTO evidence SELECT * FROM moved ORDER BY id DESC");

        IReadOnlyList<EvidenceItem> items =
            await this.Host.RunAsync((IEvidenceRepository x) => x.ListItemsAsync(TestHost.WorkspaceOne, id, Token));
        IReadOnlyList<EvidenceSummary> page =
            await this.Host.RunAsync((IEvidenceRepository x) => x.ListSummariesAsync(TestHost.WorkspaceOne, id, Token));

        Assert.Equal(4, items.Count);
        Assert.Equal(page.Select(x => x.Id), items.Select(x => x.Id));
    }

    [Fact]
    public async Task Repository_ShouldNotReturnEvidenceOfAnotherWorkspace()
    {
        (Guid id, _) = await this.CreateAsync();
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Empty(await this.Host.RunAsync((IEvidenceRepository x) => x.ListItemsAsync(TestHost.WorkspaceTwo, id, Token)));
        Assert.Empty(await this.Host.RunAsync((IEvidenceRepository x) => x.ListCollectionsAsync(TestHost.WorkspaceTwo, id, Token)));
        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() =>
            this.ExecuteAsync($"UPDATE evidence SET workspace_id = '{TestHost.WorkspaceTwo}'"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
    }

    [Theory]
    [InlineData(EvidenceType.Log)]
    [InlineData(EvidenceType.Metric)]
    [InlineData(EvidenceType.Trace)]
    [InlineData(EvidenceType.Event)]
    [InlineData(EvidenceType.Context)]
    public async Task Database_ShouldStoreEveryEvidenceType(EvidenceType type)
    {
        (Guid id, _) = await this.CreateAsync();
        await this.Host.QueryAsync(async context =>
        {
            context.Evidence.Add(new EvidenceItem(
                TestHost.WorkspaceOne, id, null, type, null, "Test", null, "{}", null, TestHost.Start));

            return await context.SaveChangesAsync(Token);
        });

        EvidenceItem stored = Assert.Single(await this.ItemsAsync(id));
        Assert.Equal((type, null, null), (stored.Type, stored.Signal, stored.EventTimestamp));
        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() =>
            this.ExecuteAsync("UPDATE evidence SET evidence_type = 'Other'"));
        Assert.Equal("ck_evidence_type", exception.ConstraintName);
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("Failed")]
    [InlineData("Cancelled")]
    public async Task Cleanup_ShouldRemoveOnlyEvidenceOfInvestigationsFinishedBeforeTheCutoff(string status)
    {
        (Guid old, _) = await this.CreateAsync();
        await this.Host.RunInvestigationAsync();
        Guid recent = (await this.CreateAsync("second")).Id;
        await this.Host.RunInvestigationAsync();
        Guid running = (await this.CreateAsync("third")).Id;
        await this.Host.RunInvestigationAsync();
        string failure = status == "Failed" ? ", failure_code = 'Some.Code', failure_message = 'Some text'" : "";
        await this.ExecuteAsync($"""
            UPDATE investigations SET status = '{status}', updated_at = updated_at - interval '2 days'{failure} WHERE id = '{old}';
            UPDATE investigations SET status = 'Analyzing', updated_at = updated_at - interval '2 days' WHERE id = '{running}'
            """);

        int removed = await this.CleanAsync();

        Assert.Equal(8, removed);
        Assert.Empty(await this.ItemsAsync(old));
        Assert.Empty(await this.CollectionsAsync(old));
        Assert.Equal(4, (await this.ItemsAsync(recent)).Length);
        Assert.Equal(4, (await this.ItemsAsync(running)).Length);
        Assert.Equal(old, (await this.Host.InvestigationAsync(old)).Id);
        Assert.Equal(0, await this.CleanAsync());
    }

    private Task<int> CleanAsync() =>
        this.Host.RunAsync((IEvidenceRepository x) =>
            x.RemoveOfFinishedInvestigationsAsync(TestHost.Start.AddDays(-1), [], Token));

    private async Task<(Guid Id, Guid Loki)> CreateAsync(string name = "first")
    {
        this.Telemetry.IsUsed = true;
        Integration loki = Assert.IsType<Integration>(Integration.Create(
            TestHost.WorkspaceOne,
            $"Loki {name}",
            IntegrationProviderType.Loki,
            Assert.IsType<HttpEndpoint>(HttpEndpoint.Create("https://loki.test.invalid", IntegrationErrors.InvalidBaseUrl).Value),
            Assert.IsType<IntegrationSettings>(IntegrationSettings.Create(null, null, 30, 120).Value),
            TestHost.Start
        ).Value);
        await this.Host.QueryAsync(async context =>
        {
            context.Integrations.Add(loki);

            return await context.SaveChangesAsync(Token);
        });
        InvestigationDetails created = Assert.IsType<InvestigationDetails>(
            (await this.Host.CreateAsync(integrationIds: [Prometheus, loki.Id])).Value
        );

        return (created.Id, loki.Id);
    }

    private void FailLogs(Error error) =>
        this.Telemetry.Answer = (signal, _) =>
            Task.FromResult(signal == EvidenceSignal.ErrorLogs ? error : null);

    private async Task<ProcessingResult> RunAllAttemptsAsync()
    {
        while (true)
        {
            ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
            if (result.Outcome != ProcessingOutcome.RetryScheduled)
            {
                return result;
            }

            this.Host.Clock.Advance(TimeSpan.FromMinutes(5));
        }
    }

    private Task<EvidenceItem[]> ItemsAsync(Guid id) =>
        this.Host.QueryAsync(context => context.Evidence.AsNoTracking()
            .Where(x => x.InvestigationId == id)
            .ToArrayAsync(Token));

    private Task<EvidenceCollection[]> CollectionsAsync(Guid id) =>
        this.Host.QueryAsync(context => context.EvidenceCollections.AsNoTracking()
            .Where(x => x.InvestigationId == id)
            .ToArrayAsync(Token));

    private async Task<InvestigationContext> ContextAsync(Guid id)
    {
        var details = InvestigationDetails.FromInvestigation(await this.Host.InvestigationAsync(id));

        return await this.Host.RunAsync((InvestigationContextBuilder x) => x.BuildAsync(details, int.MaxValue, Token));
    }

    private Task<int> ExecuteAsync(string sql) =>
        this.Host.QueryAsync(context => context.Database.ExecuteSqlRawAsync(sql, Token));
}
