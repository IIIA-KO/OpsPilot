using OpsPilot.Application.Authorization;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CancelInvestigation;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Investigations.GetInvestigation;
using OpsPilot.Application.Investigations.ListInvestigations;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class ApplicationHarness
{
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 14, 30, 0, TimeSpan.Zero);

    public FakeCurrentUser CurrentUser { get; } = new();

    public FakeMembershipReader Memberships { get; } = new();

    public FakeInvestigationRepository Repository { get; } = new();

    public FakeIntegrationRepository Integrations { get; } = new();

    public FakeJobScheduler Scheduler { get; } = new();

    public FakeIdempotencyStore Idempotency { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public FakeAuditWriter Audit { get; } = new();

    public InvestigationOptions Options { get; init; } = new();

    public Guid JoinWorkspace(WorkspaceRole role)
    {
        var workspaceId = Guid.NewGuid();
        this.Memberships.Add(workspaceId, this.CurrentUser.UserId, role);
        return workspaceId;
    }

    public Integration AddIntegration(Guid workspaceId, string name = "Prometheus")
    {
        Integration integration = Assert.IsType<Integration>(Integration.Create(
            workspaceId,
            name,
            IntegrationProviderType.Prometheus,
            Assert.IsType<HttpEndpoint>(HttpEndpoint.Create("https://prometheus.test.invalid", IntegrationErrors.InvalidBaseUrl).Value),
            Assert.IsType<IntegrationSettings>(IntegrationSettings.Create(null, null, 30, 120).Value),
            Now
        ).Value);
        this.Integrations.Add(integration);

        return integration;
    }

    public WorkspaceAuthorization Authorization() => new(this.CurrentUser, this.Memberships);

    public CreateInvestigationHandler CreateHandler() =>
        new(
            this.Authorization(),
            this.CurrentUser,
            this.Repository,
            this.Integrations,
            this.Scheduler,
            this.Idempotency,
            this.Audit,
            this.UnitOfWork,
            this.Options,
            new FixedTimeProvider(Now)
        );

    public CancelInvestigationHandler CancelHandler() =>
        new(
            this.Authorization(),
            this.CurrentUser,
            this.Repository,
            this.Audit,
            this.UnitOfWork,
            new FixedTimeProvider(Now)
        );

    public GetInvestigationHandler GetHandler() => new(this.Authorization(), this.Repository);

    public ListInvestigationsHandler ListHandler() => new(this.Authorization(), this.Repository, this.Options);
}
