using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ChangeAISettings;
using OpsPilot.Application.Analysis.GetAISettings;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Analysis;

public sealed class AISettingsHandlerTests : IWorkspaceAISettings
{
    private readonly ApplicationHarness _harness = new();
    private readonly HashSet<Guid> _enabled = [];
    private readonly HashSet<Guid> _asking = [];
    private readonly Dictionary<Guid, Guid> _defaults = [];
    private readonly FakeAIProviderRepository _providers = new();

    [Theory]
    [InlineData(WorkspaceRole.Owner)]
    [InlineData(WorkspaceRole.Admin)]
    public async Task Change_ShouldAuditEveryRealChangeOnce(WorkspaceRole role)
    {
        Guid workspaceId = this._harness.JoinWorkspace(role);

        Assert.Equal(new AISettings(true, null), (await this.ChangeAsync(workspaceId, true)).Value);
        Assert.Equal(new AISettings(true, null), (await this.ChangeAsync(workspaceId, true)).Value);
        Assert.Equal(new AISettings(false, null), (await this.ChangeAsync(workspaceId, false)).Value);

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

        Assert.Equal(AnalysisErrors.SettingsRequired, (await this.ChangeAsync(workspaceId, null)).Value);
    }

    [Fact]
    public async Task Change_ShouldSwitchEvidenceRequestsAloneAndAuditIt()
    {
        Guid workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Admin);

        Assert.Equal(new AISettings(false, null, true), (await this.ChangeAsync(workspaceId, null, asking: true)).Value);
        Assert.Equal(new AISettings(false, null, true), (await this.ChangeAsync(workspaceId, null, asking: true)).Value);
        Assert.Equal(new AISettings(true, null, true), (await this.ChangeAsync(workspaceId, true)).Value);
        Assert.Equal(new AISettings(true, null, false), (await this.ChangeAsync(workspaceId, null, asking: false)).Value);

        Assert.Equal(
            ["Workspace.AIEvidenceRequestsEnabled", "Workspace.AIAnalysisEnabled", "Workspace.AIEvidenceRequestsDisabled"],
            this._harness.Audit.Entries.Select(x => x.Action)
        );
    }

    [Fact]
    public async Task Get_ShouldAnswerMembersOnly()
    {
        Guid workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Viewer);
        var handler = new GetAISettingsHandler(this._harness.Authorization(), this);

        Assert.Equal(new AISettings(false, null), (await handler.HandleAsync(new(workspaceId), CancellationToken.None)).Value);
        Assert.IsType<Error>((await handler.HandleAsync(new(Guid.NewGuid()), CancellationToken.None)).Value);
    }

    [Fact]
    public async Task Change_ShouldSetTheDefaultProviderAndKeepTheSwitch()
    {
        Guid workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Admin);
        Guid own = this.AddProvider(workspaceId);
        Guid foreign = this.AddProvider(Guid.NewGuid());

        Assert.Equal(new AISettings(false, own), (await this.ChangeAsync(workspaceId, null, own)).Value);
        Assert.Equal(new AISettings(false, own), (await this.ChangeAsync(workspaceId, null, own)).Value);
        Assert.Equal(AIProviderConnectionErrors.NotFound, (await this.ChangeAsync(workspaceId, true, foreign)).Value);

        AuditEntry entry = Assert.Single(this._harness.Audit.Entries);
        Assert.Equal("Workspace.DefaultAIProviderChanged", entry.Action);
        Assert.Equal(own.ToString(), entry.Metadata?["providerId"]);
        Assert.Empty(this._enabled);
    }

    Task<AISettings> IWorkspaceAISettings.GetAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        Task.FromResult(new AISettings(
            this._enabled.Contains(workspaceId),
            this._defaults.TryGetValue(workspaceId, out Guid providerId) ? providerId : null,
            this._asking.Contains(workspaceId)
        ));

    Task<bool> IWorkspaceAISettings.SetEvidenceRequestsEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken) =>
        Task.FromResult(enabled ? this._asking.Add(workspaceId) : this._asking.Remove(workspaceId));

    Task<bool> IWorkspaceAISettings.SetDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken)
    {
        bool changed = !this._defaults.TryGetValue(workspaceId, out Guid current) || current != providerId;
        this._defaults[workspaceId] = providerId;

        return Task.FromResult(changed);
    }

    Task IWorkspaceAISettings.ClearDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<bool> IWorkspaceAISettings.SetAnalysisEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken) =>
        Task.FromResult(enabled ? this._enabled.Add(workspaceId) : this._enabled.Remove(workspaceId));

    private Guid AddProvider(Guid workspaceId)
    {
        AIProviderConnection provider = Assert.IsType<AIProviderConnection>(AIProviderConnection.Create(
            workspaceId,
            "Claude",
            AIProviderKind.Anthropic,
            Assert.IsType<HttpEndpoint>(
                HttpEndpoint.Create("https://ai.example.com", AIProviderConnectionErrors.InvalidBaseUrl).Value),
            "model",
            AIProviderLimits.Of(60, 32_000, 16_000),
            ApplicationHarness.Now
        ).Value);
        this._providers.Add(provider);

        return provider.Id;
    }

    private Task<Result<AISettings>> ChangeAsync(Guid workspaceId, bool? enabled, Guid? providerId = null, bool? asking = null) =>
        new ChangeAISettingsHandler(
            this._harness.Authorization(),
            this._harness.CurrentUser,
            this,
            this._providers,
            this._harness.Audit,
            this._harness.UnitOfWork
        ).HandleAsync(new ChangeAISettingsCommand(workspaceId, enabled, providerId, asking), CancellationToken.None);
}
