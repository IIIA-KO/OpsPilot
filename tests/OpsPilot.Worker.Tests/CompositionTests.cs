using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Worker.Tests;

public sealed class CompositionTests
{
    [Fact]
    public async Task Worker_ShouldStartAndResolveItsServices_WhenALockoutSettingIsInvalid()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            extraSettings: new() { ["Authentication:Lockout:MaxFailedAccessAttempts"] = "0" }
        );
        await using AsyncServiceScope scope = worker.Services.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAccountProvisioning>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ISessionStore>());
        Assert.Null(scope.ServiceProvider.GetService<IAccountService>());
    }
}
