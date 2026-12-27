using OpsPilot.Application.Security;

namespace OpsPilot.Application.Tests.Security;

public sealed class SensitiveDataRedactorTests
{
    private readonly SensitiveDataRedactor _redactor = new([]);

    [Theory]
    [InlineData("Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.payload.sig", "eyJhbGciOiJIUzI1NiJ9")]
    [InlineData("Authorization: Basic dXNlcjpwYXNz", "dXNlcjpwYXNz")]
    [InlineData("Host=db;Username=app;Password=s3cr3t-value;Database=opspilot", "s3cr3t-value")]
    [InlineData("GET /api/v1/query?api_key=abc123xyz&limit=10", "abc123xyz")]
    [InlineData("{\"password\":\"hunter2-secret\"}", "hunter2-secret")]
    [InlineData("{\"@m\":\"Login with {\\\"token\\\":\\\"tok-12345\\\"}\"}", "tok-12345")]
    [InlineData("client_secret=cs-987654", "cs-987654")]
    [InlineData("Cookie: theme=dark; session=abc123xyz", "abc123xyz")]
    [InlineData("{\"set-cookie\":\"sid=abc123xyz; Path=/\"}", "abc123xyz")]
    [InlineData("{\"Cookie\":[\"session=abc123xyz\"]}", "abc123xyz")]
    [InlineData("{\"Cookie\": [\"theme=dark\", \"session=abc123xyz\"]}", "abc123xyz")]
    [InlineData("{\"X-Api-Key\":[\"k-123\"]}", "k-123")]
    [InlineData("{\"Authorization\":[\"Token abc123xyz\"]}", "abc123xyz")]
    [InlineData("Cookie: theme=\"dark\"; session=abc123xyz", "abc123xyz")]
    [InlineData("Authorization: Digest username=\"u\", response=\"abc123xyz\"", "abc123xyz")]
    [InlineData("HTTP_COOKIE=session=abc123xyz", "abc123xyz")]
    [InlineData("HTTP_AUTHORIZATION=Token abc123xyz", "abc123xyz")]
    [InlineData("redis://:s3cret@cache:6379", "s3cret")]
    [InlineData("-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBg", "MIIEvQIBADANBg")]
    [InlineData("postgres://app:pa55word@db:5432/opspilot", "pa55word")]
    [InlineData("access key AKIAIOSFODNN7EXAMPLE in use", "AKIAIOSFODNN7EXAMPLE")]
    [InlineData("aws_secret_access_key=wJalrXUtnFEMIbPxRfiCYEXAMPLEKEY", "wJalrXUtnFEMIbPxRfiCYEXAMPLEKEY")]
    [InlineData("{\"SecretAccessKey\":\"wJalrXUtnFEMI\"}", "wJalrXUtnFEMI")]
    [InlineData("Authorization: Token abc123-opaque", "abc123-opaque")]
    [InlineData("Authorization: AWS4-HMAC-SHA256 Credential=AK/2026, Signature=f00dbabe", "f00dbabe")]
    [InlineData("GET /bucket/obj?X-Amz-Signature=deadbeef42&X-Amz-Date=1", "deadbeef42")]
    [InlineData("blob?sv=2024&sig=Zm9vYmFy123", "Zm9vYmFy123")]
    [InlineData("token eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl leaked", "eyJzdWIiOiIxIn0")]
    [InlineData("password=\"correct horse battery\"", "horse battery")]
    [InlineData("{\"private_key\":\"-----BEGIN PRIVATE KEY-----\\nMIIEvQIBADANBg\\n-----END PRIVATE KEY-----\"}", "MIIEvQIBADANBg")]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nMIIEpAIBAAKCAQ\n-----END RSA PRIVATE KEY-----", "MIIEpAIBAAKCAQ")]
    public void Redact_ShouldRemoveKnownSecretShapes(string input, string secret)
    {
        string redacted = this._redactor.Redact(input);

        Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal);
        Assert.Contains(SensitiveDataRedactor.Mask, redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void Redact_ShouldKeepSurroundingText()
    {
        Assert.Equal(
            "Host=db;Password=[REDACTED];Database=opspilot",
            this._redactor.Redact("Host=db;Password=s3cr3t;Database=opspilot")
        );
    }

    [Theory]
    [InlineData("Investigation 0193f0a0 completed in 42 ms")]
    [InlineData("MaxAiInputTokens=12000")]
    [InlineData("{\"status\":\"Healthy\"}")]
    public void Redact_ShouldNotChangeOrdinaryText(string input)
    {
        Assert.Equal(input, this._redactor.Redact(input));
    }

    [Fact]
    public void Redact_ShouldApplyOperatorPatternsWithAndWithoutSecretGroup()
    {
        var redactor = new SensitiveDataRedactor([@"tenant-key-(?<secret>\d+)", @"INTERNAL-[A-Z]+"]);

        Assert.Equal(
            "tenant-key-[REDACTED] and [REDACTED]",
            redactor.Redact("tenant-key-12345 and INTERNAL-ALPHA")
        );
    }

    [Theory]
    [InlineData("{\"@m\":\"Login with {\\\"token\\\":\\\"tok-12345\\\"}\"}")]
    [InlineData("{\"Cookie\": [\"a=tok-12345\", \"b=hun\"], \"X-Api-Key\": [\"hun\"], \"next\": 1}")]
    [InlineData("{\"@m\":\"Cookie: theme=\\\"dark\\\"; session=tok-12345\",\"next\":\"kept\"}")]
    [InlineData("{\"cookie\":\"a=tok-12345\",\"next\":\"kept\"}")]
    [InlineData("{\"@m\":\"-----BEGIN PRIVATE KEY-----\\nhun\",\"next\":\"kept\"}")]
    [InlineData("{\"@m\":\"password=hun\\\"ter2 next\"}")]
    public void Redact_ShouldKeepJsonValid_WhenSecretIsRemoved(string json)
    {
        string redacted = this._redactor.Redact(json);

        using var document = System.Text.Json.JsonDocument.Parse(redacted);
        Assert.DoesNotContain("tok-12345", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("hun", redacted, StringComparison.Ordinal);
        Assert.Equal(json.Contains("next\":", StringComparison.Ordinal), document.RootElement.TryGetProperty("next", out _));
    }

    [Theory]
    [InlineData("Password", true)]
    [InlineData("ConnectionString", true)]
    [InlineData("api_key", true)]
    [InlineData("AccessToken", true)]
    [InlineData("SecretAccessKey", true)]
    [InlineData("api.key", true)]
    [InlineData("session_id", true)]
    [InlineData("pass\0word", true)]
    [InlineData("MaxAiInputTokens", false)]
    [InlineData("InvestigationId", false)]
    public void IsSensitiveName_ShouldRecogniseSensitivePropertyNames(string name, bool sensitive)
    {
        Assert.Equal(sensitive, this._redactor.IsSensitiveName(name));
    }

    [Fact]
    public void Redactor_ShouldRejectOperatorPattern_WhenItMatchesEmptyString()
    {
        Assert.Throws<ArgumentException>(() => new SensitiveDataRedactor(["x*"]));
    }

    [Fact]
    public void Redactor_ShouldRejectOperatorPattern_WhenItIsInvalid()
    {
        Assert.ThrowsAny<ArgumentException>(() => new SensitiveDataRedactor(["(unclosed"]));
    }
}
