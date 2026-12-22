using System.Reflection;
using Microsoft.Extensions.Options;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class StartupValidationTests
{
    private const string UserId = "0193f0a0-0000-7000-8000-000000000101";
    private const string WorkspaceId = "0193f0a0-0000-7000-8000-0000000001a1";

    [Fact]
    public async Task Development_authentication_enabled_outside_development_fails_startup()
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", "--Authentication:Development:Enabled=true"));

        Assert.Contains("Authentication:Development:Enabled", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData()]
    [InlineData("--Authentication:Development:Users:9:Workspaces:0:Role=7")]
    public async Task Development_membership_without_a_known_role_fails_startup(params string[] role)
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync(
                "Development",
                [
                    "--Authentication:Development:Enabled=true",
                    $"--Authentication:Development:Users:9:Id={UserId}",
                    $"--Authentication:Development:Users:9:Workspaces:0:WorkspaceId={WorkspaceId}",
                    .. role,
                ]
            ));

        Assert.Contains("needs a Role", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--Investigations:MaximumTimeRangeHours=0")]
    [InlineData("--Investigations:DefaultPageSize=500")]
    [InlineData("--RateLimiting:InvestigationCreation:PermitLimit=0")]
    public async Task Invalid_limits_fail_startup(string setting)
    {
        await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync("Production", setting));
    }

    [Fact]
    public async Task Invalid_redaction_pattern_fails_startup()
    {
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            StartAsync("Production", "--Security:Redaction:AdditionalPatterns:0=(unclosed"));

        Assert.Contains("Security:Redaction:AdditionalPatterns", exception.Message, StringComparison.Ordinal);
    }

    // WebApplicationFactory races the application's own startup failure, so these tests run the real entry point.
    private static async Task StartAsync(string environment, params string[] settings)
    {
        MethodInfo entryPoint = typeof(Program).Assembly.EntryPoint
            ?? throw new InvalidOperationException("The API has no entry point.");
        string[] arguments = [$"--environment={environment}", "--urls=http://127.0.0.1:0", .. settings];

        await Task
            .Run(() => entryPoint.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [arguments], null))
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }
}
