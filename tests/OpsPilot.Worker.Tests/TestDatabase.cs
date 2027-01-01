using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.StartAnalysisRun;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CancelInvestigation;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Worker.Tests;

internal sealed record JobRow(
    string Status,
    int Attempts,
    DateTime? LockedUntil,
    string? LockedBy,
    string? LastErrorCode,
    string? LastErrorMessage
);

internal sealed record InvestigationRow(string Status, string? FailureCode, string? FailureMessage);

internal sealed class TestDatabase : IAsyncDisposable, ICurrentUser
{
    public static readonly Guid WorkspaceId = Guid.Parse("0193f0a0-0000-7000-8000-0000000002a1");

    private readonly PostgresDatabase _database;
    private readonly ServiceProvider _services;

    private TestDatabase(PostgresDatabase database)
    {
        this._database = database;
        this._services = new ServiceCollection()
            .AddPersistence()
            .Configure<PersistenceOptions>(options => options.ConnectionString = database.ApplicationConnectionString)
            .AddSingleton(new InvestigationOptions())
            .AddSingleton<ICurrentUser>(this)
            .AddScoped<WorkspaceAuthorization>()
            .AddScoped<CreateInvestigationHandler>()
            .AddScoped<CancelInvestigationHandler>()
            .AddSingleton(new AILimits())
            .AddScoped<StartAnalysisRunHandler>()
            .BuildServiceProvider(validateScopes: true);
    }

    public Guid UserId { get; } = Guid.Parse("0193f0a0-0000-7000-8000-000000000201");

    public string ConnectionString => this._database.ConnectionString;

    public string ApplicationConnectionString => this._database.ApplicationConnectionString;

    public static async Task<TestDatabase> CreateAsync()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        var database = new TestDatabase(await PostgresDatabase.CreateAsync(cancellationToken: cancellationToken));
        await TestAccounts.SeedAsync(
            database.ConnectionString,
            [],
            [new SeedMembership(database.UserId, WorkspaceId, WorkspaceRole.Member)],
            cancellationToken
        );
        await TestIntegrations.SeedAsync(database.ConnectionString, [WorkspaceId], cancellationToken);

        return database;
    }

    public async Task<Guid> CreateInvestigationAsync(string? idempotencyKey = null, params Guid[] otherIntegrationIds)
    {
        await using AsyncServiceScope scope = this._services.CreateAsyncScope();
        DateTimeOffset now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var command = new CreateInvestigationCommand(
            WorkspaceId,
            "High API latency",
            null,
            now.AddHours(-1),
            now,
            [TestIntegrations.IdFor(WorkspaceId), .. otherIntegrationIds],
            idempotencyKey
        );
        Result<InvestigationDetails> result = await scope.ServiceProvider.GetRequiredService<CreateInvestigationHandler>()
            .HandleAsync(command, TestContext.Current.CancellationToken);

        return Assert.IsType<InvestigationDetails>(result.Value).Id;
    }

    public async Task<Guid> StartAnalysisRunAsync(Guid investigationId, Guid providerId)
    {
        await using AsyncServiceScope scope = this._services.CreateAsyncScope();
        Result<AnalysisRunDetails> result = await scope.ServiceProvider.GetRequiredService<StartAnalysisRunHandler>().HandleAsync(
            new StartAnalysisRunCommand(WorkspaceId, investigationId, providerId),
            TestContext.Current.CancellationToken
        );

        return Assert.IsType<AnalysisRunDetails>(result.Value).Id;
    }

    public async Task CancelAsync(Guid investigationId)
    {
        await using AsyncServiceScope scope = this._services.CreateAsyncScope();
        Result<InvestigationDetails> result = await scope.ServiceProvider.GetRequiredService<CancelInvestigationHandler>().HandleAsync(
            new CancelInvestigationCommand(WorkspaceId, investigationId),
            TestContext.Current.CancellationToken
        );
        Assert.IsType<InvestigationDetails>(result.Value);
    }

    public async Task<ClaimedJob> ClaimAndAbandonAsync()
    {
        await using AsyncServiceScope scope = this._services.CreateAsyncScope();
        IJobQueue queue = scope.ServiceProvider.GetRequiredService<IJobQueue>();
        DateTimeOffset past = DateTimeOffset.UtcNow.AddMinutes(-10);

        await this.ExecuteAsync("UPDATE background_jobs SET available_at = now() - interval '1 hour'");
        ClaimedJob job = Assert.IsType<ClaimedJob>(await queue.ClaimAsync(
            "dead-worker",
            TimeSpan.FromSeconds(30),
            past,
            TestContext.Current.CancellationToken
        ));
        JobWriteResult write = await queue.WriteAsync(
            job,
            subject => ProcessingDecisions.Begin(subject, past),
            past,
            TestContext.Current.CancellationToken
        );
        Assert.True(write.LeaseHeld);

        return job;
    }

    public async Task<ClaimedJob?> ClaimAsync()
    {
        await using AsyncServiceScope scope = this._services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IJobQueue>().ClaimAsync(
            "other-worker",
            TimeSpan.FromSeconds(30),
            DateTimeOffset.UtcNow,
            TestContext.Current.CancellationToken
        );
    }

    public async Task<JobRow> JobAsync(Guid investigationId)
    {
        await using NpgsqlConnection connection = await OpenAsync(this.ConnectionString);
        await using var command = new NpgsqlCommand(
            "SELECT status, attempts, locked_until, locked_by, last_error_code, last_error_message FROM background_jobs WHERE investigation_id = @id AND job_type = 'RunInvestigation'",
            connection
        );
        command.Parameters.AddWithValue("id", investigationId);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken));

        return new JobRow(
            reader.GetString(0),
            reader.GetInt32(1),
            reader.IsDBNull(2) ? null : reader.GetDateTime(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5)
        );
    }

    public async Task<InvestigationRow> InvestigationAsync(Guid investigationId)
    {
        await using NpgsqlConnection connection = await OpenAsync(this.ConnectionString);
        await using var command = new NpgsqlCommand(
            "SELECT status, failure_code, failure_message FROM investigations WHERE id = @id",
            connection
        );
        command.Parameters.AddWithValue("id", investigationId);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken));

        return new InvestigationRow(
            reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2)
        );
    }

    public Task WaitForStatusAsync(Guid investigationId, string status) =>
        Wait.UntilAsync(
            async () => (await this.InvestigationAsync(investigationId)).Status == status,
            $"the investigation is {status}"
        );

    public async Task<long> CountAsync(string sql)
    {
        await using NpgsqlConnection connection = await OpenAsync(this.ConnectionString);
        await using var command = new NpgsqlCommand(sql, connection);

        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public async Task ExecuteAsync(string sql)
    {
        await using NpgsqlConnection connection = await OpenAsync(this.ConnectionString);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public async Task SetAvailableAsync(bool available)
    {
        var builder = new NpgsqlConnectionStringBuilder(this.ConnectionString);
        string name = builder.Database!;
        builder.Database = "postgres";
        builder.Pooling = false;

        await using NpgsqlConnection connection = await OpenAsync(builder.ConnectionString);
        await using var command = new NpgsqlCommand($"ALTER DATABASE {name} WITH ALLOW_CONNECTIONS {available}", connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        if (!available)
        {
            command.CommandText = $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{name}'";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        this._database.ClearPools();
    }

    public async ValueTask DisposeAsync()
    {
        await this._services.DisposeAsync();
        await this._database.DisposeAsync();
    }

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        return connection;
    }
}
