using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class AnalysisTests : DatabaseTest
{
    private Guid _providerId;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private StubAIProvider Provider => this.Host.Provider;

    [Fact]
    public async Task Analyze_ShouldStoreTheResultAndExactlyWhatWasSent()
    {
        Guid id = await this.CollectedAsync();

        ProcessingResult result = await this.AnalyzeAsync();

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Equal(InvestigationStatus.Completed, (await this.Host.InvestigationAsync(id)).Status);
        AIRequest sent = Assert.Single(this.Provider.Requests);
        Assert.Equal(AnalysisPrompt.Instructions, sent.Instructions);
        AnalysisRequest request = Assert.Single(await this.RequestsAsync(id));
        Assert.Equal(Assert.Single(sent.Messages).Text, request.Context);
        Assert.Equal(["E1", "E2", "E3"], StubAIProvider.EvidenceNames(sent));
        Assert.Equal(3, request.EvidenceIds.Distinct().Count());
        Assert.Equal(new AnalysisOrigin("Stub", "stub-model", AnalysisPrompt.Version, this._providerId, "Provider stub-model"), request.Origin);
        InvestigationResult stored = Assert.IsType<InvestigationResult>(await this.ResultAsync(id));
        Assert.Equal((1, "1.2", 100, 20), (stored.Version, stored.SchemaVersion, stored.InputTokens, stored.OutputTokens));
        Assert.Equal((3, 3), (stored.IncludedEvidenceCount, stored.TotalEvidenceCount));
        Assert.Equal(request.Origin, stored.Origin);
        LikelyCause cause = Assert.IsType<LikelyCause>(AnalysisDetails.FromResult(stored).RcaDraft.LikelyCause);
        Assert.Equal("Slow database", cause.Title);
        Assert.Equal(request.EvidenceIds, cause.SupportingEvidenceIds);
    }

    [Fact]
    public async Task Analyze_ShouldSendNothing_WhenTheWorkspaceDidNotAllowIt()
    {
        Guid id = await this.CollectedAsync(consent: false);

        await this.AnalyzeAsync();

        Assert.Equal(AnalysisErrors.NotEnabled.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
        Assert.Empty(this.Provider.Requests);
        Assert.Empty(await this.RequestsAsync(id));
        Assert.Equal(3, await this.EvidenceCountAsync(id));
    }

    [Fact]
    public async Task Retry_ShouldAnalyzeWithTheKeptEvidence_AfterTheWorkspaceAllowsIt()
    {
        Guid id = await this.CollectedAsync(consent: false);
        await this.AnalyzeAsync();
        this.Host.Telemetry.TakeQueries();
        await this.ConsentAsync(true);
        this.Host.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.IsType<InvestigationDetails>((await this.Host.RetryAsync(id)).Value);
        ProcessingResult result = await this.Host.RunInvestigationAsync();

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Empty(this.Host.Telemetry.TakeQueries());
        Assert.NotNull(await this.ResultAsync(id));
    }

    [Fact]
    public async Task Analyze_ShouldNotAskAgain_WhenTheWorkspaceWithdrawsItsConsentMeanwhile()
    {
        Guid id = await this.CollectedAsync();
        this.Provider.Answer = async (_, _) =>
        {
            await this.ConsentAsync(false);

            return StubAIProvider.Completion("not JSON");
        };

        await this.AnalyzeAsync();

        Assert.Single(this.Provider.Requests);
        Assert.Equal(AnalysisErrors.NotEnabled.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
    }

    [Fact]
    public async Task Analyze_ShouldNeitherSendNorRecord_WhenConsentIsWithdrawnWhileItWaitsForASlot()
    {
        Guid id = await this.CollectedAsync();
        ClaimedJob job = await this.Host.ClaimedAsync();
        await this.Host.RunAsync(async (AnalysisSlots slots) =>
        {
            Assert.True(await slots.TryTakeAsync(TimeSpan.Zero, Token));
            Assert.True(await slots.TryTakeAsync(TimeSpan.Zero, Token));
            Task<ProcessingResult> waiting = this.Host.RunJobAsync(job);
            await Task.Delay(200, Token);
            Assert.False(waiting.IsCompleted);

            await this.ConsentAsync(false);
            slots.Release();

            return await waiting;
        });

        Assert.Empty(this.Provider.Requests);
        Assert.Empty(await this.RequestsAsync(id));
        Assert.Equal(AnalysisErrors.NotEnabled.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
    }

    [Fact]
    public async Task Analyze_ShouldRedactStoredEvidenceAgain_BeforeItIsSent()
    {
        Guid id = await this.CollectedAsync();
        int changed = await this.ExecuteAsync("""
            UPDATE evidence
            SET summary = 'Error from api: token=late-sec',
                content = '{{"message":"token=late-secret failed","attributes":{{"n":"token=late-secret"}},"list":["token=late-secret"],"calculatedSummary":{{"maximum":1.50}}}}'
            WHERE signal = 'ErrorRate'
            """);
        Assert.Equal(1, changed);

        await this.AnalyzeAsync();

        AnalysisRequest request = Assert.Single(await this.RequestsAsync(id));
        Assert.Equal(Assert.Single(this.Provider.Requests).Messages[0].Text, request.Context);
        Assert.DoesNotContain("late-sec", request.Context, StringComparison.Ordinal);
        Assert.Contains("token=[REDACTED] failed", request.Context, StringComparison.Ordinal);
        Assert.Equal(3, request.EvidenceIds.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8001)]
    public async Task Analyze_ShouldNotAskForACorrection_WhenTheAnswerIsEmptyOrFarTooLong(int length)
    {
        Guid id = await this.CollectedAsync();
        this.Provider.Answer = (_, _) =>
            Task.FromResult<Result<AICompletion>>(StubAIProvider.Completion(new string('x', length)));

        await this.AnalyzeAsync();

        Assert.Single(this.Provider.Requests);
        Assert.Equal(AnalysisErrors.InvalidOutput.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
    }

    [Fact]
    public async Task Analyze_ShouldAskOnceForACorrection_WhenTheAnswerIsInvalid()
    {
        Guid id = await this.CollectedAsync();
        this.Provider.Answer = (request, _) => Task.FromResult<Result<AICompletion>>(StubAIProvider.Completion(
            this.Provider.Requests.Count == 1
                ? StubAIProvider.Report("E99")
                : StubAIProvider.Report(StubAIProvider.EvidenceNames(request))
        ));

        ProcessingResult result = await this.AnalyzeAsync();

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Equal(2, this.Provider.Requests.Count);
        IReadOnlyList<AIMessage> repair = this.Provider.Requests.Last().Messages;
        Assert.Equal([AIRole.User, AIRole.Assistant, AIRole.User], repair.Select(x => x.Role));
        Assert.Contains("$.findings[0].evidenceIds: cites E99, which is not in the evidence array", repair[2].Text, StringComparison.Ordinal);
        InvestigationResult stored = Assert.IsType<InvestigationResult>(await this.ResultAsync(id));
        Assert.Equal((200, 40), (stored.InputTokens, stored.OutputTokens));
    }

    [Fact]
    public async Task Analyze_ShouldFailWithoutAResult_WhenTheCorrectionIsInvalidToo()
    {
        Guid id = await this.CollectedAsync();
        this.Provider.Answer = (_, _) =>
            Task.FromResult<Result<AICompletion>>(StubAIProvider.Completion("sentinel-model-output"));

        ProcessingResult result = await this.AnalyzeAsync();

        Assert.Equal(ProcessingOutcome.Failed, result.Outcome);
        Assert.Equal(2, this.Provider.Requests.Count);
        InvestigationFailure failure = Assert.IsType<InvestigationFailure>((await this.Host.InvestigationAsync(id)).Failure);
        Assert.Equal(AnalysisErrors.InvalidOutput.Code, failure.Code);
        Assert.DoesNotContain("sentinel", failure.Message, StringComparison.Ordinal);
        Assert.Null(await this.ResultAsync(id));
        Assert.Single(await this.RequestsAsync(id));
    }

    [Theory]
    [InlineData(AIFinishReason.Truncated, "Analysis.Truncated")]
    [InlineData(AIFinishReason.Refused, "Analysis.Refused")]
    public async Task Analyze_ShouldFailAtOnce_WhenTheModelStopsEarly(AIFinishReason reason, string code)
    {
        Guid id = await this.CollectedAsync();
        this.Provider.Answer = (_, _) => Task.FromResult<Result<AICompletion>>(StubAIProvider.Completion("{", reason));

        await this.AnalyzeAsync();

        Assert.Single(this.Provider.Requests);
        Assert.Equal(code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
    }

    [Fact]
    public async Task Analyze_ShouldWaitAsLongAsTheProviderAsksAndThenNameTheReason()
    {
        Guid id = await this.CollectedAsync();
        this.Provider.Answer = (_, _) => Task.FromResult<Result<AICompletion>>(
            new ThrottledError(AIProviderErrors.RateLimited, TimeSpan.FromSeconds(90)));

        ProcessingResult first = await this.AnalyzeAsync();
        BackgroundJob waiting = await this.Host.JobAsync(JobType.AnalyzeInvestigation);
        this.Host.Clock.Advance(TimeSpan.FromSeconds(90));
        ProcessingResult last = await this.AnalyzeAsync();

        Assert.Equal(ProcessingOutcome.RetryScheduled, first.Outcome);
        Assert.Equal(TestHost.Start.AddSeconds(90), waiting.AvailableAt);
        Assert.Equal(ProcessingOutcome.Failed, last.Outcome);
        Assert.Equal(AIProviderErrors.RateLimited.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
        Assert.Equal(2, (await this.RequestsAsync(id)).Count);
    }

    [Fact]
    public async Task Analyze_ShouldStoreNoResult_WhenInvestigationIsCancelledDuringTheCall()
    {
        Guid id = await this.CollectedAsync();
        this.Provider.Answer = async (request, _) =>
        {
            Assert.IsType<InvestigationDetails>((await this.Host.CancelAsync(id)).Value);

            return StubAIProvider.Completion(StubAIProvider.Report(StubAIProvider.EvidenceNames(request)));
        };

        ProcessingResult result = await this.AnalyzeAsync();

        Assert.Equal(ProcessingOutcome.Cancelled, result.Outcome);
        Assert.Equal(InvestigationStatus.Cancelled, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Null(await this.ResultAsync(id));
    }

    [Fact]
    public async Task Analyze_ShouldSendNothing_WhenInvestigationIsCancelledBeforeTheCall()
    {
        Guid id = await this.CollectedAsync();
        ClaimedJob job = await this.Host.ClaimedAsync();
        await this.Host.CancelAsync(id);

        ProcessingResult result = await this.Host.RunJobAsync(job);

        Assert.Equal(ProcessingOutcome.Cancelled, result.Outcome);
        Assert.Empty(this.Provider.Requests);
        Assert.Empty(await this.RequestsAsync(id));
    }

    [Fact]
    public async Task Analyze_ShouldKeepOneResult_WhenAnotherWorkerTookTheJobDuringTheCall()
    {
        Guid id = await this.CollectedAsync();
        ProcessingResult? other = null;
        this.Provider.Answer = async (request, _) =>
        {
            if (this.Provider.Requests.Count == 1)
            {
                this.Host.Clock.Advance(TestHost.Lease);
                other = await this.Host.RunJobAsync(await this.Host.ClaimedAsync("other"));
            }

            return StubAIProvider.Completion(StubAIProvider.Report(StubAIProvider.EvidenceNames(request)));
        };

        ProcessingResult result = await this.AnalyzeAsync();

        Assert.Equal(ProcessingOutcome.Completed, other?.Outcome);
        Assert.Equal(ProcessingOutcome.LeaseLost, result.Outcome);
        Assert.Equal(1, await this.Host.QueryAsync(x => x.InvestigationResults.CountAsync(y => y.InvestigationId == id, Token)));
    }

    [Fact]
    public async Task Analyze_ShouldFailWithoutAskingTheModel_WhenThereIsNoEvidence()
    {
        Guid id = await this.CollectedAsync();
        await this.Host.QueryAsync(x => x.Evidence.ExecuteDeleteAsync(Token));

        await this.AnalyzeAsync();

        Assert.Empty(this.Provider.Requests);
        Assert.Equal(AnalysisErrors.NoEvidence.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
    }

    [Fact]
    public async Task Cleanup_ShouldRemoveWhatWasSentTogetherWithTheEvidenceAndKeepTheResult()
    {
        Guid id = await this.CollectedAsync();
        await this.AnalyzeAsync();
        this.Host.Clock.Advance(TimeSpan.FromDays(2));

        Assert.True(await this.CleanAsync() > 0);

        Assert.Empty(await this.RequestsAsync(id));
        Assert.Equal(0, await this.EvidenceCountAsync(id));
        Assert.NotNull(await this.ResultAsync(id));
    }

    [Fact]
    public async Task Cleanup_ShouldRemoveWhatWasSent_WhenNoEvidenceIsLeft()
    {
        Guid id = await this.CollectedAsync();
        await this.AnalyzeAsync();
        await this.Host.QueryAsync(x => x.Evidence.ExecuteDeleteAsync(Token));
        await this.Host.QueryAsync(x => x.EvidenceCollections.ExecuteDeleteAsync(Token));

        Assert.Equal(1, await this.CleanAsync());
        Assert.Empty(await this.RequestsAsync(id));
    }

    [Fact]
    public async Task Repository_ShouldNotReturnAnalysisOfAnotherWorkspace()
    {
        Guid id = await this.CollectedAsync();
        await this.AnalyzeAsync();
        Guid requestId = Assert.Single(await this.RequestsAsync(id)).Id;

        await this.Host.RunAsync(async (IAnalysisRepository repository) =>
        {
            Assert.NotNull(await repository.GetRequestAsync(TestHost.WorkspaceOne, id, requestId, Token));
            Assert.Equal(3, Assert.Single(await repository.ListRequestsAsync(TestHost.WorkspaceOne, id, Token)).EvidenceCount);
            Assert.Null(await repository.GetRequestAsync(TestHost.WorkspaceTwo, id, requestId, Token));
            Assert.Null(await repository.GetRequestAsync(TestHost.WorkspaceOne, Guid.NewGuid(), requestId, Token));
            Assert.Empty(await repository.ListRequestsAsync(TestHost.WorkspaceTwo, id, Token));
            Assert.Null(await repository.GetResultAsync(TestHost.WorkspaceTwo, id, null, Token));

            return true;
        });
    }

    [Theory]
    [InlineData("analysis_requests")]
    [InlineData("investigation_results")]
    public async Task Database_ShouldRejectAnalysisOfAnInvestigationInAnotherWorkspace(string table)
    {
        await this.CollectedAsync();
        await this.AnalyzeAsync();

        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() =>
            this.ExecuteAsync($"UPDATE {table} SET workspace_id = '{TestHost.WorkspaceTwo}'"));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
    }

    [Fact]
    public async Task Database_ShouldRejectASecondResultWithTheSameVersion()
    {
        Guid id = await this.CollectedAsync();
        await this.AnalyzeAsync();

        DbUpdateException exception = await Assert.ThrowsAsync<DbUpdateException>(() => this.Host.QueryAsync(context =>
        {
            context.InvestigationResults.Add(StubAIProvider.Result(TestHost.WorkspaceOne, id, TestHost.Start));

            return context.SaveChangesAsync(Token);
        }));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task Consent_ShouldBeOffAtFirstAndReportOnlyRealChanges()
    {
        await this.Host.RunAsync(async (IWorkspaceAISettings settings) =>
        {
            Assert.False((await settings.GetAsync(TestHost.WorkspaceOne, Token)).AnalysisEnabled);
            Assert.False(await settings.SetAnalysisEnabledAsync(TestHost.WorkspaceOne, false, Token));
            Assert.True(await settings.SetAnalysisEnabledAsync(TestHost.WorkspaceOne, true, Token));

            return true;
        });
    }

    [Fact]
    public async Task Consent_ShouldConflict_WhenSomeoneElseMadeTheSameChangeMeanwhile()
    {
        SaveOutcome outcome = await this.Host.RunAsync(async (IServiceProvider services) =>
        {
            IWorkspaceAISettings settings = services.GetRequiredService<IWorkspaceAISettings>();
            Assert.True(await settings.SetAnalysisEnabledAsync(TestHost.WorkspaceOne, true, Token));
            await this.ConsentAsync(true);

            return await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Token);
        });

        Assert.NotEqual(SaveOutcome.Saved, outcome);
    }

    [Fact]
    public async Task Context_ShouldHoldNoSecretOfTheTelemetry()
    {
        await this.CollectedAsync();
        await this.AnalyzeAsync();

        using var context = JsonDocument.Parse(Assert.Single(this.Provider.Requests).Messages[0].Text);

        Assert.DoesNotContain("hunter2", context.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    private async Task<Guid> CollectedAsync(bool consent = true)
    {
        this.Host.Telemetry.IsUsed = true;
        this.Host.UseProvider = true;
        await this.ConsentAsync(consent);
        this._providerId = await this.Host.AddProviderAsync();
        await this.Host.SetDefaultProviderAsync(this._providerId);
        Guid id = (await this.Host.CreatedAsync("Slow API, password=hunter2")).Id;
        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);

        return id;
    }

    private async Task<ProcessingResult> AnalyzeAsync() => await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

    private Task<int> ConsentAsync(bool enabled) =>
        this.ExecuteAsync($"UPDATE workspaces SET ai_analysis_enabled = {enabled} WHERE id = '{TestHost.WorkspaceOne}'");

    private Task<int> CleanAsync() =>
        this.Host.RunAsync((IEvidenceRepository x) =>
            x.RemoveOfFinishedInvestigationsAsync(TestHost.Start.AddDays(1), [], Token));

    private Task<int> EvidenceCountAsync(Guid id) =>
        this.Host.QueryAsync(x => x.Evidence.CountAsync(y => y.InvestigationId == id, Token));

    private Task<List<AnalysisRequest>> RequestsAsync(Guid id) =>
        this.Host.QueryAsync(x => x.AnalysisRequests.AsNoTracking().Where(y => y.InvestigationId == id).ToListAsync(Token));

    private Task<InvestigationResult?> ResultAsync(Guid id) =>
        this.Host.RunAsync((IAnalysisRepository x) => x.GetResultAsync(TestHost.WorkspaceOne, id, null, Token));

    private Task<int> ExecuteAsync(string sql) =>
        this.Host.QueryAsync(context => context.Database.ExecuteSqlRawAsync(sql, Token));
}
