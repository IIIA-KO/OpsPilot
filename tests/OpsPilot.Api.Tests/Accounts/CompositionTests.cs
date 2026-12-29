using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class CompositionTests : IClassFixture<InvestigationApiFactory>
{
    private readonly InvestigationApiFactory _factory;

    public CompositionTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Api_ShouldResolveAccountAccessWithoutOperatorProvisioning()
    {
        await using AsyncServiceScope scope = this._factory.Services.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAccountService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ISessionStore>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IWorkspaceSetup>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IWorkspaceMembers>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IWorkspaceInvitations>());
        Assert.Null(scope.ServiceProvider.GetService<IAccountProvisioning>());
        Assert.Null(scope.ServiceProvider.GetService<ISetupCodeIssuer>());
    }
}
