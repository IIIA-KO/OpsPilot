using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.ReplaceCredentials;
using OpsPilot.Application.Integrations.TestIntegration;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Tests.Integrations;

public sealed class IntegrationHandlerTests
{
    private readonly ApplicationHarness _harness = new();
    private readonly FakeProtector _protector = new();
    private readonly FakeProvider _provider = new();
    private readonly Guid _workspaceId;
    private readonly Integration _integration;

    public IntegrationHandlerTests()
    {
        this._workspaceId = this._harness.JoinWorkspace(WorkspaceRole.Admin);
        this._integration = this._harness.AddIntegration(this._workspaceId);
    }

    [Theory]
    [InlineData("https://moved.test.invalid", false)]
    [InlineData("https://prometheus.test.invalid", true)]
    public async Task ReplaceCredentials_ShouldNotSendSecretToANewAddress_WhenItMovedMeanwhile(string address, bool replaced)
    {
        var unitOfWork = new ConflictOnce(() => this.Move(address));
        var handler = new ReplaceCredentialsHandler(this.Changes(unitOfWork), this._protector, TimeProvider.System);

        Result<IntegrationDetails> result = await handler.HandleAsync(
            new ReplaceCredentialsCommand(
                this._workspaceId,
                this._integration.Id,
                new CredentialsInput(CredentialsInput.BearerToken, "token", null, null)
            ),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(replaced, result is IntegrationDetails);
        Assert.Equal(replaced ? null : ConcurrencyErrors.ConcurrentUpdate, result.Value as Error);
        Assert.All(this._protector.Owners, x => Assert.Equal("https://prometheus.test.invalid", x.BaseUrl));
    }

    [Fact]
    public async Task Test_ShouldNotChangeStatus_WhenNoRequestWasSent()
    {
        this._provider.Health = ProviderErrors.Busy;

        ConnectionTest result = await this.TestAsync();

        Assert.Equal(ProviderErrors.Busy, result.Failure);
        Assert.Equal(IntegrationStatus.Pending, this._integration.Status);
        Assert.Null(this._integration.LastValidatedAt);
        Assert.Equal(0, this._harness.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Test_ShouldNotCallProvider_WhenCredentialsCannotBeRead()
    {
        this._integration.ReplaceCredentials(new ProtectedCredentials([1], "1"), ApplicationHarness.Now);

        ConnectionTest result = await this.TestAsync();

        Assert.Equal(ProviderErrors.CredentialsUnavailable, result.Failure);
        Assert.Equal(IntegrationStatus.Error, this._integration.Status);
        Assert.Equal(0, this._provider.Calls);
    }

    private async Task<ConnectionTest> TestAsync()
    {
        var handler = new TestIntegrationHandler(
            this.Changes(this._harness.UnitOfWork),
            this._harness.Integrations,
            new IntegrationConnector(this._protector),
            new IntegrationProviderRegistry([this._provider]),
            this._harness.UnitOfWork,
            new IntegrationLimits(),
            TimeProvider.System
        );

        return Assert.IsType<ConnectionTest>((await handler.HandleAsync(
            new TestIntegrationCommand(this._workspaceId, this._integration.Id),
            TestContext.Current.CancellationToken
        )).Value);
    }

    private void Move(string address)
    {
        this._integration.ReplaceCredentials(null, ApplicationHarness.Now);
        Assert.IsType<Success>(this._integration.Update(
            this._integration.Name,
            Assert.IsType<HttpEndpoint>(HttpEndpoint.Create(address, IntegrationErrors.InvalidBaseUrl).Value),
            this._integration.Settings,
            ApplicationHarness.Now
        ).Value);
    }

    private IntegrationChanges Changes(IUnitOfWork unitOfWork) =>
        new(
            this._harness.Authorization(),
            this._harness.CurrentUser,
            this._harness.Integrations,
            this._harness.Audit,
            unitOfWork
        );

    private sealed class ConflictOnce(Action change) : IUnitOfWork
    {
        private bool _failed;

        public Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
        {
            if (this._failed)
            {
                return Task.FromResult(SaveOutcome.Saved);
            }

            this._failed = true;
            change();

            return Task.FromResult(SaveOutcome.Conflict);
        }
    }

    private sealed class FakeProtector : ICredentialProtector
    {
        public List<CredentialOwner> Owners { get; } = [];

        public Result<ProtectedCredentials> Protect(CredentialOwner owner, IntegrationCredentials credentials)
        {
            this.Owners.Add(owner);

            return new ProtectedCredentials([1], "1");
        }

        public Result<IntegrationCredentials> Unprotect(CredentialOwner owner, ProtectedCredentials credentials) =>
            ProviderErrors.CredentialsUnavailable;
    }

    private sealed class FakeProvider : IIntegrationProvider
    {
        public Result Health { get; set; }

        public int Calls { get; private set; }

        public IntegrationProviderType ProviderType => IntegrationProviderType.Prometheus;

        public IntegrationCapabilities Capabilities => IntegrationCapabilities.Metrics;

        public Task<Result> CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken)
        {
            this.Calls++;

            return Task.FromResult(this.Health);
        }
    }
}
