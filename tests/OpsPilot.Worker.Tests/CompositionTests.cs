using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Worker.Tests;

public sealed class CompositionTests
{
    [Theory]
    [InlineData("Retention:FinishedJobsDays", "0")]
    [InlineData("Retention:AuditEventsDays", "-1")]
    [InlineData("Retention:AuditEventsDays", "3651")]
    [InlineData("Retention:EvidenceDays", "0")]
    [InlineData("Retention:EvidenceDays", "3651")]
    public async Task Worker_ShouldNotStart_WhenARetentionPeriodIsInvalid(string setting, string value)
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();

        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => TestWorker.StartAsync(database, extraSettings: new() { [setting] = value }));

        Assert.Contains("Retention", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MaximumEvidenceItems", "100")]
    [InlineData("MaximumLogEntries", "0")]
    [InlineData("MaximumEvidencePayloadBytes", "1024")]
    [InlineData("MaximumSingleEvidenceItemBytes", "0")]
    [InlineData("MaximumContextCharacters", "100")]
    [InlineData("MaximumConcurrentSources", "0")]
    public async Task Worker_ShouldNotStart_WhenAnEvidenceLimitIsInvalid(string setting, string value)
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();

        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => TestWorker.StartAsync(database, extraSettings: new() { [$"Evidence:{setting}"] = value }));

        Assert.Contains("Evidence", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MaximumRounds", "6")]
    [InlineData("MaximumRequests", "0")]
    [InlineData("MaximumLookbackMinutes", "-1")]
    [InlineData("CollectionTimeLimitSeconds", "0")]
    public async Task Worker_ShouldNotStart_WhenALimitOfEvidenceRequestsIsInvalid(string setting, string value)
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();

        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => TestWorker.StartAsync(database, extraSettings: new() { [$"EvidenceRequests:{setting}"] = value }));

        Assert.Contains("EvidenceRequests", exception.Message, StringComparison.Ordinal);
    }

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
