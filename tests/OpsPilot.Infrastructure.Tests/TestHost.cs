using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.DeleteAIProvider;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ChooseMainResult;
using OpsPilot.Application.Analysis.StartAnalysisRun;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CancelInvestigation;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Investigations.RetryInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

internal sealed class TestHost : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 20, 14, 30, 0, TimeSpan.Zero);
    public static readonly Guid Alice = Guid.Parse("0193f0a0-0000-7000-8000-000000000101");
    public static readonly Guid Bob = Guid.Parse("0193f0a0-0000-7000-8000-000000000103");
    public static readonly Guid WorkspaceOne = Guid.Parse("0193f0a0-0000-7000-8000-0000000001a1");
    public static readonly Guid WorkspaceTwo = Guid.Parse("0193f0a0-0000-7000-8000-0000000001a2");
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(120);

    private readonly PostgresDatabase _database;
    private readonly ServiceProvider _services;

    private TestHost(PostgresDatabase database)
    {
        this._database = database;
        this._services = new ServiceCollection()
            .AddPersistence()
            .AddAccountAccess()
            .AddAccountProvisioning()
            .AddSingleton<IPasswordHasher<UserRecord>>(this.Hasher)
            .AddSingleton<TimeProvider>(this.Clock)
            .Configure<PersistenceOptions>(options => options.ConnectionString = database.ApplicationConnectionString)
            .ConfigureDbContext<OpsPilotDbContext>(options => options.AddInterceptors(this.Saves, this.Commands))
            .AddSingleton(new InvestigationOptions())
            .AddSingleton(new SensitiveDataRedactor([]))
            .AddSingleton(this.CurrentUser)
            .AddSingleton<ICurrentUser>(this.CurrentUser)
            .AddSingleton(new IntegrationLimits())
            .AddSingleton(new EvidenceOptions())
            .AddSingleton(new JobOptions { MaximumConcurrentJobsPerWorkspace = 1000, AnalysisMaximumAttempts = 2 })
            .AddSingleton<ICredentialProtector>(this.Telemetry)
            .AddSingleton<IntegrationConnector>()
            .AddSingleton(new IntegrationProviderRegistry([this.Telemetry.Metrics, this.Telemetry.Logs]))
            .AddLogging()
            .AddSingleton(new EvidenceRequestOptions())
            .AddScoped<EvidenceCollector>()
            .AddScoped<InvestigationContextBuilder>()
            .AddSingleton(new AILimits { MaximumConcurrentRequests = 2, MaximumAnalysesPerInvestigation = 4 })
            .AddSingleton<IApiKeyProtector>(this.Models)
            .AddSingleton<IAIEndpointPolicy>(this.Models)
            .AddSingleton<IAIProviderFactory>(this.Models)
            .AddSingleton<AIProviderConnector>()
            .AddSingleton<AnalysisSlots>()
            .AddScoped<AnalysisCalls>()
            .AddScoped<EvidenceRequester>()
            .AddScoped<InvestigationAnalyzer>()
            .AddScoped<InvestigationSteps>()
            .AddScoped<IInvestigationSteps>(services => new MixedSteps(
                this.Telemetry.IsUsed ? services.GetRequiredService<InvestigationSteps>() : this.Steps,
                this.UseProvider ? services.GetRequiredService<InvestigationSteps>() : this.Steps
            ))
            .AddScoped<WorkspaceAuthorization>()
            .AddScoped<CreateInvestigationHandler>()
            .AddScoped<CancelInvestigationHandler>()
            .AddScoped<RetryInvestigationHandler>()
            .AddScoped<ProcessInvestigationHandler>()
            .AddScoped<StartAnalysisRunHandler>()
            .AddScoped<ChooseMainResultHandler>()
            .AddScoped<AIProviderChanges>()
            .AddScoped<DeleteAIProviderHandler>()
            .BuildServiceProvider(validateScopes: true);
    }

    public ControllableTimeProvider Clock { get; } = new(Start);

    public TestCurrentUser CurrentUser { get; } = new() { UserId = Alice };

    public TestSteps Steps { get; } = new();

    public FakeTelemetry Telemetry { get; } = new();

    // Off for tests about collection and jobs, which need no analysis.
    public bool UseProvider { get; set; }

    public FakeModels Models { get; } = new();

    public StubAIProvider Provider => this.Models.First;

    public SaveHook Saves { get; } = new();

    public CommandCounter Commands { get; } = new();

    public HookedPasswordHasher Hasher { get; } = new();

    public string ConnectionString => this._database.ConnectionString;

    public static async Task<TestHost> CreateAsync()
    {
        PostgresDatabase database = await PostgresDatabase.CreateAsync(cancellationToken: TestContext.Current.CancellationToken);
        var host = new TestHost(database);
        await host.SeedAsync(
            new SeedMembership(Alice, WorkspaceOne, WorkspaceRole.Member),
            new SeedMembership(Bob, WorkspaceTwo, WorkspaceRole.Member)
        );
        await TestIntegrations.SeedAsync(
            host.ConnectionString,
            [WorkspaceOne, WorkspaceTwo],
            TestContext.Current.CancellationToken
        );

        return host;
    }

    public Task SeedAsync(params SeedMembership[] memberships) => this.SeedAsync([], memberships);

    public Task SeedAsync(Guid[] userIds, SeedMembership[] memberships) =>
        TestAccounts.SeedAsync(this.ConnectionString, userIds, memberships, TestContext.Current.CancellationToken);

    public async Task<T> RunAsync<TService, T>(Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using AsyncServiceScope scope = this._services.CreateAsyncScope();

        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public Task<T> QueryAsync<T>(Func<OpsPilotDbContext, Task<T>> query) => this.RunAsync(query);

    // The host runs with the role of the API, which may not change the schema.
    public async Task<T> AsOwnerAsync<T>(Func<OpsPilotDbContext, Task<T>> action)
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddPersistence()
            .Configure<PersistenceOptions>(options => options.ConnectionString = this.ConnectionString)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();

        return await action(scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>());
    }

    public Task<Result<InvestigationDetails>> CreateAsync(
        string title = "High API latency",
        string? key = null,
        Guid? workspaceId = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        Guid[]? integrationIds = null
    )
    {
        var command = new CreateInvestigationCommand(
            workspaceId ?? WorkspaceOne,
            title,
            null,
            from ?? Start.AddHours(-1),
            to ?? Start,
            integrationIds ?? [TestIntegrations.IdFor(workspaceId ?? WorkspaceOne)],
            key
        );

        return this.RunAsync((CreateInvestigationHandler handler) =>
            handler.HandleAsync(command, TestContext.Current.CancellationToken));
    }

    public async Task<InvestigationDetails> CreatedAsync(string title = "High API latency") =>
        Assert.IsType<InvestigationDetails>((await this.CreateAsync(title)).Value);

    public Task<Result<InvestigationDetails>> CancelAsync(Guid investigationId) =>
        this.RunAsync((CancelInvestigationHandler handler) => handler.HandleAsync(
            new CancelInvestigationCommand(WorkspaceOne, investigationId),
            TestContext.Current.CancellationToken
        ));

    public Task<Result<InvestigationDetails>> RetryAsync(Guid investigationId) =>
        this.RunAsync((RetryInvestigationHandler handler) => handler.HandleAsync(
            new RetryInvestigationCommand(WorkspaceOne, investigationId),
            TestContext.Current.CancellationToken
        ));

    public Task<Guid> AddProviderAsync(
        string model = "stub-model",
        bool consent = true,
        Guid? workspaceId = null,
        AIProviderLimits? limits = null
    ) =>
        this.QueryAsync(async context =>
        {
            AIProviderConnection provider = Assert.IsType<AIProviderConnection>(AIProviderConnection.Create(
                workspaceId ?? WorkspaceOne,
                $"Provider {model}",
                AIProviderKind.OpenAICompatible,
                Assert.IsType<HttpEndpoint>(
                    HttpEndpoint.Create($"https://{model}.example.com", AIProviderConnectionErrors.InvalidBaseUrl).Value),
                model,
                limits ?? AIProviderLimits.Of(240, 32_000, 1000),
                Start
            ).Value);
            if (consent)
            {
                provider.GrantConsent(Alice, Start);
            }

            context.AIProviders.Add(provider);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);

            return provider.Id;
        });

    public Task ChangeProviderAsync(Guid id, Action<AIProviderConnection> change) =>
        this.QueryAsync(async context =>
        {
            change(await context.AIProviders.SingleAsync(x => x.Id == id, TestContext.Current.CancellationToken));

            return await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

    public Task SetDefaultProviderAsync(Guid? id) =>
        this.QueryAsync(context => context.Workspaces
            .Where(x => x.Id == WorkspaceOne)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.DefaultAIProviderId, id), TestContext.Current.CancellationToken));

    public Task<ClaimedJob?> ClaimAsync(string worker = "worker") =>
        this.RunAsync((IJobQueue queue) =>
            queue.ClaimAsync(worker, Lease, this.Clock.GetUtcNow(), TestContext.Current.CancellationToken));

    public async Task<ClaimedJob> ClaimedAsync(string worker = "worker") =>
        Assert.IsType<ClaimedJob>(await this.ClaimAsync(worker));

    public Task<JobWriteResult> WriteAsync(ClaimedJob job, Func<JobSubject, DateTimeOffset, JobDisposition> decide) =>
        this.RunAsync((IJobQueue queue) => queue.WriteAsync(
            job,
            subject => decide(subject, this.Clock.GetUtcNow()),
            this.Clock.GetUtcNow(),
            TestContext.Current.CancellationToken
        ));

    public Task<ProcessingResult> RunJobAsync(ClaimedJob job) =>
        this.HandleJobAsync(job, CancellationToken.None, TestContext.Current.CancellationToken);

    // The collection and then, when it succeeds, the analysis.
    public async Task<ProcessingResult> RunInvestigationAsync()
    {
        ProcessingResult collected = await this.RunJobAsync(await this.ClaimedAsync());

        return collected.Outcome == ProcessingOutcome.Completed
            ? await this.RunJobAsync(await this.ClaimedAsync())
            : collected;
    }

    public Task<ProcessingResult> HandleJobAsync(
        ClaimedJob job,
        CancellationToken interruption,
        CancellationToken shutdown
    ) =>
        this.RunAsync((ProcessInvestigationHandler handler) => handler.HandleAsync(job, interruption, shutdown));

    public Task<int> SweepAsync() =>
        this.RunAsync((IJobQueue queue) =>
            queue.SweepExhaustedAsync(this.Clock.GetUtcNow(), TestContext.Current.CancellationToken));

    public Task<Investigation> InvestigationAsync(Guid id) =>
        this.QueryAsync(context => context.Investigations.AsNoTracking()
            .Include(x => x.Integrations)
            .SingleAsync(x => x.Id == id, TestContext.Current.CancellationToken));

    public Task<BackgroundJob[]> JobsAsync() =>
        this.QueryAsync(context => context.Jobs.AsNoTracking()
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToArrayAsync(TestContext.Current.CancellationToken));

    public async Task<BackgroundJob> JobAsync(JobType type = JobType.RunInvestigation) =>
        Assert.Single(await this.JobsAsync(), x => x.JobType == type);

    public async ValueTask DisposeAsync()
    {
        await this._services.DisposeAsync();
        await this._database.DisposeAsync();
    }
}

// Two models by name, so that a test sees which one gets the evidence.
internal sealed class FakeModels : IApiKeyProtector, IAIEndpointPolicy, IAIProviderFactory
{
    public StubAIProvider First { get; } = new();

    public StubAIProvider Second { get; } = new() { Model = "second-model" };

    public ConcurrentQueue<AIProviderSettings> Connections { get; } = new();

    public bool AllowsAddresses { get; set; } = true;

    public IAIProvider Create(AIProviderSettings settings)
    {
        this.Connections.Enqueue(settings);

        return settings.Model == this.Second.Model ? this.Second : this.First;
    }

    public bool AllowsConfiguration(HttpEndpoint endpoint) => this.AllowsAddresses;

    public Result<ProtectedCredentials> Protect(CredentialOwner owner, string apiKey) =>
        new ProtectedCredentials(Encoding.UTF8.GetBytes(apiKey), "1");

    public Result<string> Unprotect(CredentialOwner owner, ProtectedCredentials apiKey) =>
        Encoding.UTF8.GetString(apiKey.Ciphertext);
}

internal sealed class TestCurrentUser : ICurrentUser
{
    public Guid UserId { get; set; }
}

internal sealed class TestSteps : IInvestigationSteps
{
    public Func<CancellationToken, Task<Result>> Collect { get; set; } = Succeed;

    public Func<ClaimedJob, CancellationToken, Task<Result<InvestigationResult>>> Analyze { get; set; } =
        (job, _) => Task.FromResult<Result<InvestigationResult>>(
            StubAIProvider.Result(job.WorkspaceId, job.InvestigationId, TestHost.Start));

    public int Collections { get; private set; }

    public Task<Result> CollectEvidenceAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        this.Collections++;
        return this.Collect(cancellationToken);
    }

    public Task<Result<InvestigationResult>> AnalyzeAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    ) => this.Analyze(job, cancellationToken);

    public static Task<Result> Succeed(CancellationToken cancellationToken) => Task.FromResult<Result>(new Success());
}

internal sealed class MixedSteps(IInvestigationSteps collection, IInvestigationSteps analysis) : IInvestigationSteps
{
    public Task<Result> CollectEvidenceAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    ) => collection.CollectEvidenceAsync(investigation, job, cancellationToken);

    public Task<Result<InvestigationResult>> AnalyzeAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    ) => analysis.AnalyzeAsync(investigation, job, cancellationToken);
}

internal sealed class SaveHook : SaveChangesInterceptor
{
    private Func<Task>? _next;

    public void BeforeNextSave(Func<Task> action) => this._next = action;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        if (Interlocked.Exchange(ref this._next, null) is { } action)
        {
            await action();
        }

        return result;
    }
}
