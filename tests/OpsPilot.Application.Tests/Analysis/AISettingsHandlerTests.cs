using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ChangeAISettings;
using OpsPilot.Application.Analysis.GetAISettings;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Analysis;

public sealed class AISettingsHandlerTests : IWorkspaceAISettings
{
    private readonly ApplicationHarness _harness = new();
    private readonly HashSet<Guid> _enabled = [];

    [Theory]
    [InlineData(WorkspaceRole.Owner)]
    [InlineData(WorkspaceRole.Admin)]
    public async Task Change_ShouldAuditEveryRealChangeOnce(WorkspaceRole role)
    {
        Guid workspaceId = this._harness.JoinWorkspace(role);

        Assert.Equal(new AISettings(true), (await this.ChangeAsync(workspaceId, true)).Value);
        Assert.Equal(new AISettings(true), (await this.ChangeAsync(workspaceId, true)).Value);
        Assert.Equal(new AISettings(false), (await this.ChangeAsync(workspaceId, false)).Value);

        Assert.Equal(
            ["Workspace.AIAnalysisEnabled", "Workspace.AIAnalysisDisabled"],
            this._harness.Audit.Entries.Select(x => x.Action)
        );
        Assert.All(this._harness.Audit.Entries, x => Assert.Equal(
            (workspaceId, this._harness.CurrentUser.UserId),
            (x.WorkspaceId, x.ActorUserId)
        ));
    }

    [Theory]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Viewer)]
    public async Task Change_ShouldBeDenied_WhenUserIsNotOwnerOrAdmin(WorkspaceRole role)
    {
        Guid workspaceId = this._harness.JoinWorkspace(role);

        Assert.Equal(WorkspaceErrors.AccessDenied, (await this.ChangeAsync(workspaceId, true)).Value);
        Assert.Empty(this._enabled);
        Assert.Empty(this._harness.Audit.Entries);
    }

    [Fact]
    public async Task Change_ShouldRequireAValue()
    {
        Guid workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Owner);

        Assert.Equal(AnalysisErrors.EnabledRequired, (await this.ChangeAsync(workspaceId, null)).Value);
    }

    [Fact]
    public async Task Get_ShouldAnswerMembersOnly()
    {
        Guid workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Viewer);
        var handler = new GetAISettingsHandler(this._harness.Authorization(), this);

        Assert.Equal(new AISettings(false), (await handler.HandleAsync(new(workspaceId), CancellationToken.None)).Value);
        Assert.IsType<Error>((await handler.HandleAsync(new(Guid.NewGuid()), CancellationToken.None)).Value);
    }

    Task<bool> IWorkspaceAISettings.IsAnalysisEnabledAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        Task.FromResult(this._enabled.Contains(workspaceId));

    Task<bool> IWorkspaceAISettings.SetAnalysisEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken) =>
        Task.FromResult(enabled ? this._enabled.Add(workspaceId) : this._enabled.Remove(workspaceId));

    private Task<Result<AISettings>> ChangeAsync(Guid workspaceId, bool? enabled) =>
        new ChangeAISettingsHandler(
            this._harness.Authorization(),
            this._harness.CurrentUser,
            this,
            this._harness.Audit,
            this._harness.UnitOfWork
        ).HandleAsync(new ChangeAISettingsCommand(workspaceId, enabled), CancellationToken.None);
}
