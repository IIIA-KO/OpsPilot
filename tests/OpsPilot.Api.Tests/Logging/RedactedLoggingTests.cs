using System.Text.Json;
using OpsPilot.Application.Security;
using OpsPilot.Hosting.Logging;
using Serilog;
using Serilog.Core;

namespace OpsPilot.Api.Tests.Logging;

public sealed class RedactedLoggingTests
{
    [Fact]
    public void Log_ShouldRedactMessagePropertiesAndExceptionAndStayJson()
    {
        using var output = new StringWriter();
        using (Logger logger = new LoggerConfiguration()
            .WriteRedactedJson(new SensitiveDataRedactor([]), output)
            .CreateLogger())
        {
            logger.Information("Calling Prometheus with {Header}", "Authorization: Bearer eyJsecret.token.value");
            logger.Error(
                new InvalidOperationException("Connect failed: Host=db;Password=p4ssw0rd-secret;Database=x"),
                "Unexpected failure"
            );
        }

        string text = output.ToString();
        Assert.DoesNotContain("eyJsecret", text, StringComparison.Ordinal);
        Assert.DoesNotContain("p4ssw0rd-secret", text, StringComparison.Ordinal);
        Assert.Contains(SensitiveDataRedactor.Mask, text, StringComparison.Ordinal);

        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        foreach (string line in lines)
        {
            using var document = JsonDocument.Parse(line);
            Assert.True(document.RootElement.TryGetProperty("@m", out _));
        }
    }

    [Fact]
    public void Log_ShouldMaskSecret_WhenPassedAsNamedProperty()
    {
        using var output = new StringWriter();
        using (Logger logger = new LoggerConfiguration()
            .WriteRedactedJson(new SensitiveDataRedactor([]), output)
            .CreateLogger())
        {
            logger.Information("Connecting with {Password} and {ConnectionString}", "p4ss-xyz", "Host=db;User=app");
            logger.Information("Request {Path}", "/q?password=hun\"ter2");
        }

        string text = output.ToString();
        Assert.DoesNotContain("p4ss-xyz", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Host=db", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ter2", text, StringComparison.Ordinal);
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var document = JsonDocument.Parse(line);
        }
    }

    [Fact]
    public void Log_ShouldDropEventAndContinue_WhenRedactionTimesOut()
    {
        string slowToScan = string.Concat(Enumerable.Repeat("a-", 500_000));
        using var output = new StringWriter();
        using (Logger logger = new LoggerConfiguration()
            .WriteRedactedJson(new SensitiveDataRedactor([]), output)
            .CreateLogger())
        {
            logger.Information("Payload {Payload}", $"{slowToScan} password=p4ss-xyz");
            logger.Information("Still logging");
        }

        string text = output.ToString();
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains("redaction timed out", lines[0], StringComparison.Ordinal);
        Assert.Contains("Still logging", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain("p4ss-xyz", text, StringComparison.Ordinal);
    }
}
