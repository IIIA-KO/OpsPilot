using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.DeleteAIProvider;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ChooseMainResult;
using OpsPilot.Application.Analysis.StartAnalysisRun;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class AIProviderTests : DatabaseTest
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private StubAIProvider First => this.Host.Models.First;

    private StubAIProvider Second => this.Host.Models.Second;

    [Fact]
    public async Task Analyze_ShouldFailWithoutSendingAnything_WhenThereIsNoDefaultProvider()
    {
        await this.Host.AddProviderAsync();
        Guid id = await this.CollectedAsync(null);

        await this.RunNextAsync();

        await this.AssertFailedAsync(id, AnalysisErrors.NotConfigured);
        this.AssertNothingWasSent();
    }

    [Fact]
    public async Task Analyze_ShouldSendNothingToAnyProvider_WhenOnlyAnotherOneHasConsent()
    {
        Guid withoutConsent = await this.Host.AddProviderAsync(consent: false);
        await this.Host.AddProviderAsync("second-model");
        Guid id = await this.CollectedAsync(withoutConsent);

        await this.RunNextAsync();

        await this.AssertFailedAsync(id, AnalysisErrors.NotConsented);
        this.AssertNothingWasSent();
    }

    [Fact]
    public async Task Analyze_ShouldNeverCallAnotherProvider_WhenEveryAttemptFails()
    {
        Guid first = await this.Host.AddProviderAsync();
        await this.Host.AddProviderAsync("second-model");
        Guid id = await this.CollectedAsync(first);
        this.First.Answer = (_, _) => Task.FromResult<Result<AICompletion>>(AIProviderErrors.Unavailable);

        Assert.Equal(ProcessingOutcome.RetryScheduled, (await this.RunNextAsync()).Outcome);
        this.Host.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(ProcessingOutcome.Failed, (await this.RunNextAsync()).Outcome);

        await this.AssertFailedAsync(id, AIProviderErrors.Unavailable);
        Assert.Equal(2, this.First.Requests.Count);
        Assert.Empty(this.Second.Requests);
    }

    [Fact]
    public async Task Analyze_ShouldKeepTheProviderOfTheJob_WhenTheDefaultChangesBetweenAttempts()
    {
        Guid first = await this.Host.AddProviderAsync();
        Guid second = await this.Host.AddProviderAsync("second-model");
        await this.CollectedAsync(first);
        this.First.Answer = (_, _) => Task.FromResult<Result<AICompletion>>(AIProviderErrors.Unavailable);
        await this.RunNextAsync();

        await this.Host.SetDefaultProviderAsync(second);
        this.Host.Clock.Advance(TimeSpan.FromMinutes(30));
        await this.RunNextAsync();

        Assert.Equal(2, this.First.Requests.Count);
        Assert.Empty(this.Second.Requests);
    }

    [Theory]
    [InlineData("consent", "Analysis.NotConsented")]
    [InlineData("address", "Analysis.ProviderChanged")]
    [InlineData("deleted", "Analysis.ProviderDeleted")]
    public async Task Analyze_ShouldNotAskForACorrection_WhenTheProviderChangesDuringTheFirstCall(string change, string code)
    {
        Guid provider = await this.Host.AddProviderAsync();
        Guid id = await this.CollectedAsync(provider);
        this.First.Answer = async (_, _) =>
        {
            await this.Host.ChangeProviderAsync(provider, x => Change(x, change));

            return StubAIProvider.Completion("not JSON");
        };

        await this.RunNextAsync();

        Assert.Single(this.First.Requests);
        Assert.Equal(code, (await this.Host.InvestigationAsync(id)).Failure?.Code);
    }

    [Fact]
    public async Task Analyze_ShouldSendNothing_WhenTheOperatorNoLongerAllowsTheAddress()
    {
        Guid id = await this.CollectedAsync(await this.Host.AddProviderAsync());
        this.Host.Models.AllowsAddresses = false;

        await this.RunNextAsync();

        await this.AssertFailedAsync(id, AIProviderConnectionErrors.EndpointNotAllowed);
        this.AssertNothingWasSent();
    }

    [Fact]
    public async Task Analyze_ShouldStayBelowTheLimitsOfTheOperator()
    {
        Guid provider = await this.Host.AddProviderAsync(limits: AIProviderLimits.Of(3000, 32_000, 100_000));
        await this.CollectedAsync(provider);

        await this.RunNextAsync();

        AIProviderSettings settings = Assert.Single(this.Host.Models.Connections);
        Assert.Equal((TimeSpan.FromSeconds(300), 32_000), (settings.Timeout, settings.MaximumOutputTokens));
    }

    [Fact]
    public async Task Rerun_ShouldKeepBothResultsOfTheSameEvidence_WhenASecondProviderIsAsked()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        int queries = this.Host.Telemetry.TakeQueries().Length;

        AnalysisRunDetails started = Assert.IsType<AnalysisRunDetails>((await this.StartAsync(id, second)).Value);
        Assert.Equal(ProcessingOutcome.Completed, (await this.RunNextAsync()).Outcome);

        Assert.True(queries > 0);
        Assert.Empty(this.Host.Telemetry.TakeQueries());
        Assert.Equal(
            Assert.Single(this.First.Requests).Messages[0].Text,
            Assert.Single(this.Second.Requests).Messages[0].Text
        );
        IReadOnlyList<InvestigationResult> results = await this.ResultsAsync(id);
        Assert.Equal([(1, "stub-model"), (2, "second-model")], results.Select(x => (x.Version, x.Origin.Model)));
        AnalysisRun run = Assert.Single(await this.RunsAsync(id));
        Assert.Equal((started.Id, AnalysisRunStatus.Completed, 2), (run.Id, run.Status, run.ResultVersion));
        Investigation investigation = await this.Host.InvestigationAsync(id);
        Assert.Equal((InvestigationStatus.Completed, null), (investigation.Status, investigation.MainResultVersion));
        Assert.Equal(1, await this.AuditsAsync("Investigation.AnalysisRequested", id));
    }

    [Fact]
    public async Task Rerun_ShouldFailAlone_WhenItsProviderKeepsFailing()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        this.Second.Answer = (_, _) => Task.FromResult<Result<AICompletion>>(AIProviderErrors.Unavailable);
        await this.StartAsync(id, second);

        await this.RunNextAsync();
        this.Host.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(ProcessingOutcome.Failed, (await this.RunNextAsync()).Outcome);

        AnalysisRun run = Assert.Single(await this.RunsAsync(id));
        Assert.Equal((AnalysisRunStatus.Failed, AIProviderErrors.Unavailable.Code), (run.Status, run.FailureCode));
        await this.AssertUntouchedAsync(id);
        Assert.Single(this.First.Requests);
    }

    [Fact]
    public async Task Rerun_ShouldFailAlone_WhenItsWorkerDiesOnTheLastAttempt()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        await this.StartAsync(id, second);
        for (int i = 0; i < 2; i++)
        {
            await this.Host.ClaimedAsync();
            this.Host.Clock.Advance(TestHost.Lease + TimeSpan.FromSeconds(1));
        }

        Assert.Equal(1, await this.Host.SweepAsync());

        AnalysisRun run = Assert.Single(await this.RunsAsync(id));
        Assert.Equal((AnalysisRunStatus.Failed, InvestigationErrors.ProcessingInterrupted.Code), (run.Status, run.FailureCode));
        await this.AssertUntouchedAsync(id);
    }

    [Fact]
    public async Task Rerun_ShouldSendNothing_WhenTheUserLosesAccessMeanwhile()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        await this.StartAsync(id, second);
        await this.Host.QueryAsync(x => x.Memberships.Where(y => y.UserId == TestHost.Alice).ExecuteDeleteAsync(Token));

        await this.RunNextAsync();

        Assert.Empty(this.Second.Requests);
        Assert.Equal(ProcessingDecisions.AccessRevokedCode, Assert.Single(await this.RunsAsync(id)).FailureCode);
        await this.AssertUntouchedAsync(id);
    }

    [Fact]
    public async Task Start_ShouldRefuse_WhenTheProviderOrTheInvestigationDoesNotAllowIt()
    {
        (Guid id, Guid first, Guid second) = await this.AnalyzedAsync();
        Guid withoutConsent = await this.Host.AddProviderAsync("third-model", consent: false);
        await this.Host.SeedAsync(
            new SeedMembership(TestHost.Alice, TestHost.WorkspaceOne, WorkspaceRole.Member),
            new SeedMembership(TestHost.Alice, TestHost.WorkspaceTwo, WorkspaceRole.Member)
        );
        Guid foreign = await this.Host.AddProviderAsync(workspaceId: TestHost.WorkspaceTwo);
        Guid queued = (await this.Host.CreatedAsync("Other")).Id;

        Assert.Equal(AnalysisErrors.ProviderRequired, (await this.StartAsync(id, null)).Value);
        Assert.Equal(AIProviderConnectionErrors.NotFound, (await this.StartAsync(id, foreign)).Value);
        Assert.Equal(AnalysisErrors.ConsentMissing, (await this.StartAsync(id, withoutConsent)).Value);
        Assert.Equal(AnalysisErrors.NotCompleted, (await this.StartAsync(queued, first)).Value);
        Assert.Equal(InvestigationErrors.NotFound, (await this.StartAsync(id, foreign, TestHost.WorkspaceTwo)).Value);
        Assert.IsType<AnalysisRunDetails>((await this.StartAsync(id, second)).Value);
        Assert.Equal(AnalysisErrors.RunInProgress, (await this.StartAsync(id, first)).Value);

        Assert.Single(await this.RunsAsync(id));
    }

    [Fact]
    public async Task Start_ShouldRefuse_WhenAnalysisIsDisabledOrTheEvidenceIsGone()
    {
        (Guid id, Guid first, _) = await this.AnalyzedAsync();

        await this.EnableAsync(false);
        Assert.Equal(AnalysisErrors.Disabled, (await this.StartAsync(id, first)).Value);
        await this.EnableAsync(true);
        await this.Host.QueryAsync(x => x.Evidence.ExecuteDeleteAsync(Token));
        Assert.Equal(AnalysisErrors.EvidenceRemoved, (await this.StartAsync(id, first)).Value);

        Assert.Empty(await this.RunsAsync(id));
    }

    [Fact]
    public async Task Start_ShouldCountFailedRunsTowardsTheMaximum()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        this.Second.Answer = (_, _) => Task.FromResult<Result<AICompletion>>(AIProviderErrors.Unauthorized);
        for (int i = 0; i < 3; i++)
        {
            Assert.IsType<AnalysisRunDetails>((await this.StartAsync(id, second)).Value);
            await this.RunNextAsync();
        }

        Assert.Equal(AnalysisErrors.LimitReached(4), (await this.StartAsync(id, second)).Value);
        Assert.Equal(3, this.Second.Requests.Count);
    }

    [Fact]
    public async Task Start_ShouldCreateOneRun_WhenTwoPeopleAskAtTheSameTime()
    {
        (Guid id, Guid first, Guid second) = await this.AnalyzedAsync();
        Result<AnalysisRunDetails>? other = null;
        this.Host.Saves.BeforeNextSave(async () => other = await this.StartAsync(id, second));

        Result<AnalysisRunDetails> late = await this.StartAsync(id, first);

        Assert.IsType<AnalysisRunDetails>(other?.Value);
        Assert.Equal(AnalysisErrors.RunInProgress, late.Value);
        Assert.Single(await this.RunsAsync(id));
    }

    [Fact]
    public async Task Start_ShouldRefuse_WhenTheCleanupRemovesTheEvidenceAtTheSameTime()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        this.Host.Saves.BeforeNextSave(async () => Assert.True(await this.CleanAsync() > 0));

        Result<AnalysisRunDetails> late = await this.StartAsync(id, second);

        Assert.Equal(AnalysisErrors.EvidenceRemoved, late.Value);
        Assert.Empty(await this.RunsAsync(id));
    }

    [Fact]
    public async Task Cleanup_ShouldKeepTheEvidence_WhileARunWaits()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        await this.StartAsync(id, second);

        Assert.Equal(0, await this.CleanAsync());
        Assert.Equal(ProcessingOutcome.Completed, (await this.RunNextAsync()).Outcome);
        Assert.True(await this.CleanAsync() > 0);
    }

    [Fact]
    public async Task ChooseMainResult_ShouldChangeOnlyThePointerAndBeAudited()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        await this.StartAsync(id, second);
        await this.RunNextAsync();
        DateTimeOffset updatedAt = (await this.Host.InvestigationAsync(id)).UpdatedAt;
        this.Host.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(2, Assert.IsType<AnalysisDetails>((await this.ChooseAsync(id, 2)).Value).Version);
        await this.ChooseAsync(id, 2);
        Assert.Equal(AnalysisErrors.ResultNotFound, (await this.ChooseAsync(id, 3)).Value);

        Investigation investigation = await this.Host.InvestigationAsync(id);
        Assert.Equal((2, updatedAt), (investigation.MainResultVersion, investigation.UpdatedAt));
        Assert.Equal(1, await this.AuditsAsync("Investigation.MainResultChosen", id));
    }

    [Fact]
    public async Task Delete_ShouldWipeTheKeyAndLeaveNoDefault()
    {
        (Guid id, Guid first, _) = await this.AnalyzedAsync();
        await this.Host.ChangeProviderAsync(first, x => x.SetApiKey(new ProtectedCredentials([1, 2, 3], "1"), TestHost.Start));
        await this.Host.QueryAsync(x => x.Memberships
            .Where(y => y.UserId == TestHost.Alice)
            .ExecuteUpdateAsync(y => y.SetProperty(z => z.Role, WorkspaceRole.Owner), Token));

        Result<AIProviderDetails> deleted = await this.Host.RunAsync((DeleteAIProviderHandler handler) =>
            handler.HandleAsync(new DeleteAIProviderCommand(TestHost.WorkspaceOne, first), Token));

        Assert.IsType<AIProviderDetails>(deleted.Value);
        AIProviderConnection row = await this.Host.QueryAsync(x => x.AIProviders.SingleAsync(y => y.Id == first, Token));
        Assert.Null(row.ApiKey);
        Assert.False(row.HasConsent);
        Assert.Equal(
            new AISettings(true, null),
            await this.Host.RunAsync((IWorkspaceAISettings x) => x.GetAsync(TestHost.WorkspaceOne, Token))
        );
        Assert.Equal("Provider stub-model", Assert.Single(await this.ResultsAsync(id)).Origin.ConnectionName);
        Assert.Equal(AIProviderConnectionErrors.NotFound, (await this.StartAsync(id, first)).Value);
    }

    [Theory]
    [InlineData("UPDATE workspaces SET default_ai_provider_id = '{0}' WHERE id = '0193f0a0-0000-7000-8000-0000000001a1'")]
    [InlineData("UPDATE background_jobs SET ai_provider_id = '{0}'")]
    public async Task Database_ShouldRejectAProviderOfAnotherWorkspace(string sql)
    {
        await this.Host.CreatedAsync();
        Guid foreign = await this.Host.AddProviderAsync(workspaceId: TestHost.WorkspaceTwo);

        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() =>
            this.Host.QueryAsync(x => x.Database.ExecuteSqlRawAsync(sql.Replace("{0}", foreign.ToString(), StringComparison.Ordinal), Token)));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
    }

    [Fact]
    public async Task Run_ShouldFailAtOnce_WhenTheModelIsTooSlow()
    {
        (Guid id, _, Guid second) = await this.AnalyzedAsync();
        Assert.IsType<AnalysisRunDetails>((await this.StartAsync(id, second)).Value);
        this.Second.Answer = (_, _) => Task.FromResult<Result<AICompletion>>(AIProviderErrors.Timeout);

        await this.RunNextAsync();

        Assert.Equal(AIProviderErrors.Timeout.Code, Assert.Single(await this.RunsAsync(id)).FailureCode);
        await this.AssertUntouchedAsync(id);
    }

    private static void Change(AIProviderConnection provider, string change)
    {
        switch (change)
        {
            case "consent":
                provider.WithdrawConsent(TestHost.Start);
                break;
            case "deleted":
                provider.MarkDeleted(TestHost.Start);
                break;
            default:
                provider.Update(
                    provider.Name,
                    Assert.IsType<HttpEndpoint>(
                        HttpEndpoint.Create("https://other.example.com", AIProviderConnectionErrors.InvalidBaseUrl).Value),
                    provider.Model,
                    provider.Limits,
                    null,
                    TestHost.Start
                );
                // Even new consent is for the new address, not for the one that the running analysis uses.
                provider.GrantConsent(TestHost.Alice, TestHost.Start);
                break;
        }
    }

    private async Task<Guid> CollectedAsync(Guid? defaultProvider)
    {
        this.Host.Telemetry.IsUsed = true;
        this.Host.UseProvider = true;
        await this.EnableAsync(true);
        await this.Host.SetDefaultProviderAsync(defaultProvider);
        Guid id = (await this.Host.CreatedAsync()).Id;
        Assert.Equal(ProcessingOutcome.Completed, (await this.RunNextAsync()).Outcome);

        return id;
    }

    private async Task<(Guid Id, Guid First, Guid Second)> AnalyzedAsync()
    {
        Guid first = await this.Host.AddProviderAsync();
        Guid second = await this.Host.AddProviderAsync("second-model");
        Guid id = await this.CollectedAsync(first);
        Assert.Equal(ProcessingOutcome.Completed, (await this.RunNextAsync()).Outcome);

        return (id, first, second);
    }

    private async Task<ProcessingResult> RunNextAsync() => await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

    private Task<Result<AnalysisRunDetails>> StartAsync(Guid id, Guid? providerId, Guid? workspaceId = null) =>
        this.Host.RunAsync((StartAnalysisRunHandler handler) =>
            handler.HandleAsync(new StartAnalysisRunCommand(workspaceId ?? TestHost.WorkspaceOne, id, providerId), Token));

    private Task<Result<AnalysisDetails>> ChooseAsync(Guid id, int version) =>
        this.Host.RunAsync((ChooseMainResultHandler handler) =>
            handler.HandleAsync(new ChooseMainResultCommand(TestHost.WorkspaceOne, id, version), Token));

    private Task<IReadOnlyList<InvestigationResult>> ResultsAsync(Guid id) =>
        this.Host.RunAsync((IAnalysisRepository x) => x.ListResultsAsync(TestHost.WorkspaceOne, id, Token));

    private Task<IReadOnlyList<AnalysisRun>> RunsAsync(Guid id) =>
        this.Host.RunAsync((IAnalysisRepository x) => x.ListRunsAsync(TestHost.WorkspaceOne, id, Token));

    private Task<int> AuditsAsync(string action, Guid resourceId) =>
        this.Host.QueryAsync(x => x.AuditEvents.CountAsync(y => y.Action == action && y.ResourceId == resourceId, Token));

    private Task<int> EnableAsync(bool enabled) =>
        this.Host.QueryAsync(x => x.Workspaces
            .Where(y => y.Id == TestHost.WorkspaceOne)
            .ExecuteUpdateAsync(y => y.SetProperty(z => z.AIAnalysisEnabled, enabled), Token));

    private Task<int> CleanAsync() =>
        this.Host.RunAsync((IEvidenceRepository x) =>
            x.RemoveOfFinishedInvestigationsAsync(TestHost.Start.AddDays(1), [], Token));

    private async Task AssertFailedAsync(Guid id, Error error) =>
        Assert.Equal(error.Code, (await this.Host.InvestigationAsync(id)).Failure?.Code);

    private async Task AssertUntouchedAsync(Guid id)
    {
        Investigation investigation = await this.Host.InvestigationAsync(id);
        Assert.Equal(InvestigationStatus.Completed, investigation.Status);
        Assert.Null(investigation.Failure);
        Assert.Equal(1, Assert.Single(await this.ResultsAsync(id)).Version);
    }

    private void AssertNothingWasSent()
    {
        Assert.Empty(this.First.Requests);
        Assert.Empty(this.Second.Requests);
    }
}
