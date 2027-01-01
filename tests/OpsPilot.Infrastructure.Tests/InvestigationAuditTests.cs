using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence.Records;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class InvestigationAuditTests : DatabaseTest
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateAndCancel_ShouldSaveOneAuditRowEachWithoutInvestigationText()
    {
        Guid id = (await this.Host.CreatedAsync("Secret title")).Id;

        this.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        await this.Host.CancelAsync(id);

        AuditEventRecord[] rows = await this.AuditAsync();
        Assert.Equal(["Investigation.Created", "Investigation.Cancelled"], rows.Select(x => x.Action));
        Assert.All(rows, row =>
        {
            Assert.Equal(TestHost.WorkspaceOne, row.WorkspaceId);
            Assert.Equal(TestHost.Alice, row.ActorUserId);
            Assert.Equal("Investigation", row.ResourceType);
            Assert.Equal(id, row.ResourceId);
            Assert.Null(row.Metadata);
        });
    }

    [Fact]
    public async Task Create_ShouldNotAudit_WhenRequestIsReplayed()
    {
        await this.Host.CreateAsync(key: "request-1");

        Result<InvestigationDetails> replay = await this.Host.CreateAsync(key: "request-1");

        Assert.IsType<InvestigationDetails>(replay.Value);
        Assert.Single(await this.AuditAsync());
    }

    [Fact]
    public async Task Create_ShouldAuditOnce_WhenSavingIsRetriedAfterConflict()
    {
        await this.Host.CreateAsync(key: "request-1");
        this.Host.Clock.Advance(TimeSpan.FromHours(25));
        this.Host.Saves.BeforeNextSave(() => this.Host.QueryAsync(
            context => context.IdempotencyRecords.ExecuteDeleteAsync(Token)));

        Guid second = Assert.IsType<InvestigationDetails>((await this.Host.CreateAsync(key: "request-1")).Value).Id;

        Assert.Single(await this.AuditAsync(), x => x.ResourceId == second);
        Assert.Equal(2, (await this.AuditAsync()).Length);
    }

    [Fact]
    public async Task Cancel_ShouldAuditOnce_WhenSavingIsRetriedAfterConflict()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        this.Host.Saves.BeforeNextSave(() => this.Host.QueryAsync(context => context.Database.ExecuteSqlRawAsync(
            "UPDATE investigations SET updated_at = updated_at",
            Token
        )));

        await this.Host.CancelAsync(id);

        Assert.Single(await this.AuditAsync(), x => x.Action == "Investigation.Cancelled");
        Assert.Equal(InvestigationStatus.Cancelled, (await this.Host.InvestigationAsync(id)).Status);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("cancel")]
    public async Task FailedSave_ShouldLeaveNoAuditRow(string operation)
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.Host.AsOwnerAsync(context => context.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION reject_change() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'rejected'; END $$;
            CREATE TRIGGER reject_change BEFORE INSERT OR UPDATE ON investigations
                FOR EACH ROW EXECUTE FUNCTION reject_change();
            """,
            Token
        ));

        await Assert.ThrowsAsync<DbUpdateException>(() => operation == "create"
            ? this.Host.CreateAsync()
            : this.Host.CancelAsync(id));

        Assert.Equal("Investigation.Created", Assert.Single(await this.AuditAsync()).Action);
    }

    [Fact]
    public async Task Process_ShouldAuditOnceAsTheWorker_WhenAccessIsRevoked()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.RevokeAsync();
        ClaimedJob job = await this.Host.ClaimedAsync();
        this.Host.Saves.BeforeNextSave(() => this.Host.QueryAsync(context => context.Database.ExecuteSqlRawAsync(
            "UPDATE investigations SET updated_at = updated_at",
            Token
        )));

        await this.Host.RunJobAsync(job);
        await this.Host.RunJobAsync(job);

        AuditEventRecord row = Assert.Single(await this.AuditAsync(), x => x.Action == "Investigation.Cancelled");
        Assert.Equal(AuditActorType.Worker, row.ActorType);
        Assert.Null(row.ActorUserId);
        Assert.Equal(TestHost.WorkspaceOne, row.WorkspaceId);
        Assert.Equal("Investigation", row.ResourceType);
        Assert.Equal(id, row.ResourceId);
        Assert.Contains("AccessRevoked", row.Metadata);
    }

    [Fact]
    public async Task Process_ShouldNotAudit_WhenTheLeaseIsLost()
    {
        await this.Host.CreatedAsync();
        await this.RevokeAsync();
        ClaimedJob job = await this.Host.ClaimedAsync();
        this.Host.Clock.Advance(TestHost.Lease + TimeSpan.FromSeconds(1));
        await this.Host.ClaimedAsync("other");

        await this.Host.RunJobAsync(job);

        Assert.DoesNotContain(await this.AuditAsync(), x => x.Action == "Investigation.Cancelled");
    }

    [Fact]
    public async Task Process_ShouldNotAuditAgain_WhenCancellationWasAlreadyRequested()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        ClaimedJob job = await this.Host.ClaimedAsync();
        await this.Host.CancelAsync(id);
        await this.RevokeAsync();

        await this.Host.RunJobAsync(job);

        AuditEventRecord row = Assert.Single(await this.AuditAsync(), x => x.Action == "Investigation.Cancelled");
        Assert.Equal(AuditActorType.User, row.ActorType);
    }

    private Task RevokeAsync() =>
        this.Host.SeedAsync(new SeedMembership(TestHost.Alice, TestHost.WorkspaceTwo, WorkspaceRole.Member));

    private Task<AuditEventRecord[]> AuditAsync() =>
        this.Host.QueryAsync(context => context.AuditEvents.AsNoTracking()
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToArrayAsync(Token));
}
