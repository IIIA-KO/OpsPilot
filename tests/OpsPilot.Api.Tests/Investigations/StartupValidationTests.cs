using System.Reflection;
using Microsoft.Extensions.Options;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class StartupValidationTests
{
    private const string ConnectionSetting =
        "--ConnectionStrings:DefaultConnection=Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none";

    private static readonly Lazy<string> ContentRoot = new(CreateContentRoot);
    private static readonly Lazy<string> KeysPath = new(() => Directory.CreateTempSubdirectory("opspilot-keys-").FullName);

    [Theory]
    [InlineData("--Investigations:MaximumTimeRangeHours=0", "Investigations")]
    [InlineData("--Investigations:MaximumTimeRangeHours=48", "Integrations:MaximumQueryRangeHours")]
    [InlineData("--Investigations:DefaultPageSize=500", "Investigations")]
    [InlineData("--RateLimiting:InvestigationCreation:PermitLimit=0", "RateLimiting:InvestigationCreation")]
    [InlineData("--RateLimiting:InvestigationCancellation:PermitLimit=0", "RateLimiting:InvestigationCancellation")]
    [InlineData("--BackgroundJobs:MaximumAttempts=0", "BackgroundJobs")]
    [InlineData("--Integrations:MaximumResponseBytes=0", "Integrations")]
    [InlineData("--Integrations:DefaultTimeoutSeconds=500", "Integrations")]
    [InlineData("--RateLimiting:IntegrationTest:PermitLimit=0", "RateLimiting:IntegrationTest")]
    [InlineData("--RateLimiting:IntegrationManagement:PermitLimit=0", "RateLimiting:IntegrationManagement")]
    [InlineData("--RateLimiting:RcaDocument:PermitLimit=0", "RateLimiting:RcaDocument")]
    [InlineData("--RateLimiting:AISettings:PermitLimit=0", "RateLimiting:AISettings")]
    public async Task Startup_ShouldFail_WhenLimitsAreInvalid(string setting, string section)
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", ConnectionSetting, setting));

        Assert.Contains(section, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenConnectionStringIsMissing()
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", "--ConnectionStrings:DefaultConnection="));

        Assert.Equal("ConnectionStrings:DefaultConnection is required.", exception.Message);
    }

    [Theory]
    [InlineData("--Authentication:Cookie:ExpireMinutes=0", "Authentication:Cookie:ExpireMinutes")]
    [InlineData("--Authentication:Cookie:AbsoluteExpirationHours=0", "Authentication:Cookie:AbsoluteExpirationHours")]
    [InlineData("--ReverseProxy:TrustedProxies:0=proxy.internal", "ReverseProxy:TrustedProxies")]
    [InlineData("--ReverseProxy:TrustedNetworks:0=10.0.0.0", "ReverseProxy:TrustedNetworks")]
    [InlineData("--ReverseProxy:TrustedNetworks:0=10.0.0.0/99", "ReverseProxy:TrustedNetworks")]
    [InlineData("--ReverseProxy:TrustedNetworks:0=0.0.0.0/0", "ReverseProxy:TrustedNetworks")]
    [InlineData("--ReverseProxy:TrustedNetworks:0=::/0", "ReverseProxy:TrustedNetworks")]
    [InlineData("--ReverseProxy:ForwardLimit=0", "ReverseProxy:ForwardLimit")]
    [InlineData("--ReverseProxy:ForwardLimit=11", "ReverseProxy:ForwardLimit")]
    [InlineData("--ReverseProxy:ProtocolHeader=", "ReverseProxy:ProtocolHeader")]
    [InlineData("--ReverseProxy:ProtocolHeader=X-Anything", "ReverseProxy:ProtocolHeader")]
    [InlineData("--DataProtection:Certificate:Path=/nonexistent/keys.pfx", "DataProtection:Certificate")]
    [InlineData("--DataProtection:Certificate=/run/keys.pfx", "DataProtection:Certificate")]
    [InlineData("--DataProtection:PreviousCertificates:0=/run/keys.pfx", "DataProtection:PreviousCertificates")]
    [InlineData("--Authentication:Lockout:KnownDeviceDays=0", "KnownDeviceDays")]
    [InlineData("--DataProtection:Certificate:Password=forgotten-path", "DataProtection:Certificate")]
    [InlineData("--DataProtection:PreviousCertificates:0:Path=/nonexistent/keys.pfx", "DataProtection:PreviousCertificates")]
    [InlineData("--ForwardedHeaders_Enabled=true", "ForwardedHeaders_Enabled")]
    [InlineData("--RateLimiting:Authentication:PermitLimit=0", "RateLimiting:Authentication")]
    [InlineData("--DataProtection:KeysPath=", "DataProtection:KeysPath")]
    [InlineData("--Security:CredentialEncryption:Key=too-short", "Security:CredentialEncryption")]
    [InlineData("--Security:CredentialEncryption:KeyVersion=", "Security:CredentialEncryption")]
    [InlineData("--Security:IntegrationEndpoints:AllowedNetworks:0=10.0.0.0", "Security:IntegrationEndpoints")]
    [InlineData("--Security:IntegrationEndpoints:AllowedHosts:0=http://prometheus", "Security:IntegrationEndpoints")]
    [InlineData("--Security:AiEndpoints:AllowedNetworks:0=10.0.0.0", "Security:AiEndpoints")]
    [InlineData("--AiLimits:MaximumInputTokens=10", "AiLimits")]
    [InlineData("--DataProtection:KeysPath=/nonexistent/opspilot-keys", "DataProtection:KeysPath")]
    public async Task Startup_ShouldFail_WhenSecuritySettingIsInvalid(string setting, string name)
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", ConnectionSetting, setting));

        Assert.Contains(name, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--Authentication:RegistrationEnabled=true")]
    [InlineData("--Security:IntegrationEndpoints:AllowedNetworks:0=10.0.0.0/8")]
    [InlineData("--Security:IntegrationEndpoints:AllowedHosts:0=internal.example")]
    [InlineData("--Demo:IncidentServiceUrl=demo-telemetry")]
    [InlineData("--Demo:PrometheusUrl=http://user:secret@prometheus:9090")]
    [InlineData("--Demo:Mode=7")]
    [InlineData("--Demo:MaximumInvestigationsPerDay=0")]
    [InlineData("--Demo:KeepInvestigationsHours=25")]
    [InlineData("--Demo:RequestTimeoutSeconds=0")]
    public async Task Startup_ShouldFail_WhenADemoSettingIsUnsafe(string setting)
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", ConnectionSetting, "--Demo:Enabled=true", setting));

        Assert.Contains("Demo:", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenKeysDirectoryIsNotWritable()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix file modes are needed.");
            return;
        }

        string directory = Directory.CreateTempSubdirectory("opspilot-readonly-").FullName;
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
                StartAsync("Production", ConnectionSetting, $"--DataProtection:KeysPath={directory}"));

            Assert.Contains("DataProtection:KeysPath", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(directory, exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory);
        }
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenRedactionPatternIsInvalid()
    {
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            StartAsync("Production", ConnectionSetting, "--Security:Redaction:AdditionalPatterns:0=(unclosed"));

        Assert.Contains("Security:Redaction:AdditionalPatterns", exception.Message, StringComparison.Ordinal);
    }

    // WebApplicationFactory races the application's own startup failure, so these tests run the real entry point.
    private static async Task StartAsync(string environment, params string[] settings)
    {
        MethodInfo entryPoint = typeof(Program).Assembly.EntryPoint
            ?? throw new InvalidOperationException("The API has no entry point.");
        string[] arguments =
        [
            $"--environment={environment}",
            $"--contentRoot={ContentRoot.Value}",
            "--urls=http://127.0.0.1:0",
            $"--DataProtection:KeysPath={KeysPath.Value}",
            .. settings,
        ];

        await Task
            .Run(() => entryPoint.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [arguments], null))
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    private static string CreateContentRoot()
    {
        string directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "startup-content-root")).FullName;
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            Path.Combine(directory, "appsettings.json"),
            overwrite: true
        );

        return directory;
    }
}
