using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.DeleteIntegration;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class IntegrationPersistenceTests : DatabaseTest
{
    [Fact]
    public async Task Integration_ShouldBeEqualAfterSaving()
    {
        Integration created = Create(TestHost.WorkspaceOne, "Loki");
        created.ReplaceCredentials(new ProtectedCredentials([1, 2, 3], "7"), TestHost.Start);
        created.RecordTest(succeeded: true, TestHost.Start);
        await this.SaveAsync(created);

        Integration loaded = Assert.IsType<Integration>(await this.LoadAsync(TestHost.WorkspaceOne, created.Id));

        Assert.Equal((created.Name, created.ProviderType, created.BaseUrl), (loaded.Name, loaded.ProviderType, loaded.BaseUrl));
        Assert.Equal((45, "app"), (loaded.Settings.TimeoutSeconds, loaded.Settings.ServiceLabel));
        Assert.Equal([1, 2, 3], loaded.Credentials?.Ciphertext);
        Assert.Equal("7", loaded.Credentials?.KeyVersion);
        Assert.Equal(IntegrationStatus.Active, loaded.Status);
        Assert.Equal(TestHost.Start, loaded.LastValidatedAt);
        Assert.Null(await this.LoadAsync(TestHost.WorkspaceTwo, created.Id));
    }

    [Fact]
    public async Task Name_ShouldBeUniquePerWorkspaceOnly()
    {
        Assert.Equal(SaveOutcome.Saved, await this.SaveAsync(Create(TestHost.WorkspaceOne, "Loki")));
        Assert.Equal(SaveOutcome.Saved, await this.SaveAsync(Create(TestHost.WorkspaceTwo, "Loki")));
        Assert.Equal(SaveOutcome.Conflict, await this.SaveAsync(Create(TestHost.WorkspaceOne, "Loki")));
    }

    [Theory]
    [InlineData("encrypted_credentials = '\\x01'", "ck_integration_credentials")]
    [InlineData("encryption_key_version = '1'", "ck_integration_credentials")]
    [InlineData("status = 'Broken'", "ck_integration_status")]
    [InlineData("provider_type = 'Grafana'", "ck_integration_provider")]
    public async Task Row_ShouldBeRejected_WhenItBreaksARule(string assignment, string constraint)
    {
        await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = $"UPDATE integrations SET {assignment}";

        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
            () => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)
        );

        Assert.Equal(constraint, exception.ConstraintName);
    }

    [Fact]
    public async Task InvestigationIntegration_ShouldBeRejected_WhenIntegrationBelongsToAnotherWorkspace()
    {
        Guid investigationId = (await this.Host.CreatedAsync()).Id;
        await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        foreach (Guid workspaceId in new[] { TestHost.WorkspaceOne, TestHost.WorkspaceTwo })
        {
            await using NpgsqlCommand command = connection.CreateCommand();
            command.CommandText =
                "INSERT INTO investigation_integrations (investigation_id, integration_id, workspace_id) VALUES ($1, $2, $3)";
            command.Parameters.Add(new NpgsqlParameter { Value = investigationId });
            command.Parameters.Add(new NpgsqlParameter { Value = TestIntegrations.IdFor(TestHost.WorkspaceTwo) });
            command.Parameters.Add(new NpgsqlParameter { Value = workspaceId });

            PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
                () => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)
            );
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
        }
    }

    [Fact]
    public async Task DeleteIntegration_ShouldKeepRow_WhenAnInvestigationStartsMeanwhile()
    {
        var admin = Guid.NewGuid();
        await this.Host.SeedAsync([admin], [new SeedMembership(admin, TestHost.WorkspaceOne, WorkspaceRole.Admin)]);
        this.Host.CurrentUser.UserId = admin;
        Integration integration = Create(TestHost.WorkspaceOne, "Loki");
        await this.SaveAsync(integration);
        this.Host.Saves.BeforeNextSave(async () =>
            Assert.IsType<InvestigationDetails>((await this.Host.CreateAsync(integrationIds: [integration.Id])).Value));

        Result<IntegrationDetails> result = await this.Host.RunAsync((IServiceProvider services) =>
        {
            IIntegrationRepository repository = services.GetRequiredService<IIntegrationRepository>();
            var changes = new IntegrationChanges(
                services.GetRequiredService<WorkspaceAuthorization>(),
                services.GetRequiredService<ICurrentUser>(),
                repository,
                services.GetRequiredService<IAuditWriter>(),
                services.GetRequiredService<IUnitOfWork>()
            );

            return new DeleteIntegrationHandler(changes, repository, this.Host.Clock).HandleAsync(
                new DeleteIntegrationCommand(TestHost.WorkspaceOne, integration.Id),
                TestContext.Current.CancellationToken
            );
        });

        Integration row = await this.Host.QueryAsync(context =>
            context.Integrations.SingleAsync(x => x.Id == integration.Id, TestContext.Current.CancellationToken));
        Assert.IsType<IntegrationDetails>(result.Value);
        Assert.NotNull(row.DeletedAt);
    }

    [Fact]
    public async Task DeletedIntegration_ShouldBeHiddenAndFreeItsName()
    {
        Integration deleted = Create(TestHost.WorkspaceOne, "Loki");
        deleted.MarkDeleted(TestHost.Start);
        await this.SaveAsync(deleted);

        IReadOnlyList<Integration> listed = await this.Host.RunAsync((IIntegrationRepository repository) =>
            repository.ListAsync(TestHost.WorkspaceOne, TestContext.Current.CancellationToken));

        Assert.Null(await this.LoadAsync(TestHost.WorkspaceOne, deleted.Id));
        Assert.DoesNotContain(listed, x => x.Id == deleted.Id);
        Assert.Equal(SaveOutcome.Saved, await this.SaveAsync(Create(TestHost.WorkspaceOne, "Loki")));
    }

    [Fact]
    public async Task Save_ShouldThrow_WhenAnotherReferencedRowIsMissing()
    {
        await Assert.ThrowsAsync<DbUpdateException>(() => this.SaveAsync(Create(Guid.NewGuid(), "Loki")));
    }

    [Fact]
    public async Task CreateInvestigation_ShouldReturnUnknownIntegration_WhenItIsDeletedMeanwhile()
    {
        Integration integration = Create(TestHost.WorkspaceOne, "Loki");
        await this.SaveAsync(integration);
        this.Host.Saves.BeforeNextSave(async () =>
        {
            await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using NpgsqlCommand command = connection.CreateCommand();
            command.CommandText = "DELETE FROM integrations WHERE name = 'Loki'";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        });

        Result<InvestigationDetails> result = await this.Host.CreateAsync(integrationIds: [integration.Id]);

        Assert.Equal(InvestigationErrors.UnknownIntegration, Assert.IsType<Error>(result.Value));
        Assert.Empty(await this.Host.QueryAsync(context => context.Investigations.ToListAsync(TestContext.Current.CancellationToken)));
    }

    private static Integration Create(Guid workspaceId, string name) =>
        Assert.IsType<Integration>(Integration.Create(
            workspaceId,
            name,
            IntegrationProviderType.Loki,
            Assert.IsType<HttpEndpoint>(HttpEndpoint.Create("https://loki.example.com", IntegrationErrors.InvalidBaseUrl).Value),
            Assert.IsType<IntegrationSettings>(IntegrationSettings.Create(45, "app", 30, 120).Value),
            TestHost.Start
        ).Value);

    private Task<SaveOutcome> SaveAsync(Integration integration) =>
        this.Host.RunAsync((OpsPilotDbContext context) =>
        {
            context.Integrations.Add(integration);

            return new UnitOfWork(context).SaveChangesAsync(TestContext.Current.CancellationToken);
        });

    private Task<Integration?> LoadAsync(Guid workspaceId, Guid id) =>
        this.Host.RunAsync((IIntegrationRepository repository) =>
            repository.GetAsync(workspaceId, id, TestContext.Current.CancellationToken));
}
