using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CancelInvestigation;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Investigations;

public sealed class CancelInvestigationHandlerTests
{
    private readonly ApplicationHarness _harness = new();

    [Theory]
    [InlineData(WorkspaceRole.Owner, true, true)]
    [InlineData(WorkspaceRole.Admin, true, true)]
    [InlineData(WorkspaceRole.Member, true, true)]
    [InlineData(WorkspaceRole.Viewer, true, false)]
    [InlineData(WorkspaceRole.Owner, false, true)]
    [InlineData(WorkspaceRole.Admin, false, true)]
    [InlineData(WorkspaceRole.Member, false, false)]
    [InlineData(WorkspaceRole.Viewer, false, false)]
    public async Task Cancel_ShouldFollowRoleAndOwnership(WorkspaceRole role, bool own, bool allowed)
    {
        Guid workspaceId = this._harness.JoinWorkspace(role);
        Investigation investigation = this.Add(workspaceId, own ? this._harness.CurrentUser.UserId : Guid.NewGuid());

        Result<InvestigationDetails> result = await this.CancelAsync(workspaceId, investigation.Id);

        if (allowed)
        {
            Assert.IsType<InvestigationDetails>(result.Value);
            AuditEntry entry = Assert.Single(this._harness.Audit.Entries);
            Assert.Equal("Investigation.Cancelled", entry.Action);
            Assert.Equal(this._harness.CurrentUser.UserId, entry.ActorUserId);
            Assert.Equal(workspaceId, entry.WorkspaceId);
            Assert.Equal(investigation.Id, entry.ResourceId);
            Assert.Null(entry.Metadata);
        }
        else
        {
            Assert.Equal(WorkspaceErrors.AccessDenied, result.Value);
            Assert.Null(investigation.CancellationRequestedAt);
            Assert.Empty(this._harness.Audit.Entries);
        }
    }

    [Fact]
    public async Task Cancel_ShouldReturnWorkspaceNotFound_WhenUserIsNotMember()
    {
        var workspaceId = Guid.NewGuid();
        Investigation investigation = this.Add(workspaceId, Guid.NewGuid());

        Result<InvestigationDetails> result = await this.CancelAsync(workspaceId, investigation.Id);

        Assert.Equal(WorkspaceErrors.NotFound, result.Value);
    }

    [Fact]
    public async Task Cancel_ShouldReturnInvestigationNotFound_WhenItBelongsToAnotherWorkspace()
    {
        Guid workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Owner);
        Investigation investigation = this.Add(Guid.NewGuid(), Guid.NewGuid());

        Result<InvestigationDetails> result = await this.CancelAsync(workspaceId, investigation.Id);

        Assert.Equal(InvestigationErrors.NotFound, result.Value);
    }

    [Fact]
    public async Task Cancel_ShouldAuditOnce_WhenRequestIsRepeated()
    {
        Guid workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Member);
        Investigation investigation = this.Add(workspaceId, this._harness.CurrentUser.UserId);
        investigation.StartEvidenceCollection(ApplicationHarness.Now);

        await this.CancelAsync(workspaceId, investigation.Id);
        Result<InvestigationDetails> repeated = await this.CancelAsync(workspaceId, investigation.Id);

        Assert.IsType<InvestigationDetails>(repeated.Value);
        Assert.Single(this._harness.Audit.Entries);
    }

    private Investigation Add(Guid workspaceId, Guid createdByUserId)
    {
        Investigation investigation = Assert.IsType<Investigation>(Investigation.Create(
            workspaceId,
            createdByUserId,
            "High API latency",
            null,
            ApplicationHarness.Now.AddHours(-1),
            ApplicationHarness.Now,
            [Guid.NewGuid()],
            TimeSpan.FromHours(24),
            ApplicationHarness.Now
        ).Value);
        this._harness.Repository.Add(investigation);

        return investigation;
    }

    private Task<Result<InvestigationDetails>> CancelAsync(Guid workspaceId, Guid investigationId) =>
        this._harness.CancelHandler().HandleAsync(
            new CancelInvestigationCommand(workspaceId, investigationId),
            TestContext.Current.CancellationToken
        );
}
