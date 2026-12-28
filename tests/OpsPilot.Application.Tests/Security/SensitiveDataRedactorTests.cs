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
    [InlineData("DefaultEndpointsProtocol=https;AccountName=a;AccountKey=Zm9vYmFyYmF6;EndpointSuffix=x", "Zm9vYmFyYmF6")]
    [InlineData("login failed for session_id=9f8e7d6c5b", "9f8e7d6c5b")]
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

    // The tokens are put together here, so that no scanner takes them for real ones.
    [Theory]
    [InlineData("sk-", "proj-a1B2c3D4e5F6g7H8i9J0")]
    [InlineData("sk_", "live_a1B2c3D4e5F6g7H8")]
    [InlineData("ghp_", "a1B2c3D4e5F6g7H8i9J0k1L2")]
    [InlineData("github_pat_", "a1B2c3D4e5F6g7H8i9J0k1L2")]
    [InlineData("glpat-", "a1B2c3D4e5F6g7H8i9J0")]
    [InlineData("xoxb-", "123456789012-abcdefABCDEF")]
    [InlineData("AIza", "a1B2c3D4e5F6g7H8i9J0k1L2m3N4o5P6q7R")]
    public void Redact_ShouldRemoveWellKnownTokensWithoutAKeyName(string prefix, string rest)
    {
        Assert.Equal(
            "Incorrect API key provided: [REDACTED].",
            this._redactor.Redact($"Incorrect API key provided: {prefix}{rest}.")
        );
    }

    public static TheoryData<string, string, string> SecretsAfterEscapes
    {
        get
        {
            (string Text, string Secret)[] secrets =
            [
                ("sk-" + "proj-a1B2c3D4e5F6g7H8i9J0", "a1B2c3D4"),
                ("AKIA" + "IOSFODNN7EXAMPLE", "IOSFODNN7EXAMPLE"),
                ("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2ln", "eyJzdWIiOiIxIn0"),
                ("Bearer abc123xyz", "abc123xyz"),
                ("Cookie: theme=dark; id=abc123xyz", "abc123xyz"),
                ("Authorization: Token abc123xyz", "abc123xyz"),
                ("sig=abc123xyz", "abc123xyz"),
            ];
            var data = new TheoryData<string, string, string>();
            foreach (string escape in new[] { @"\n", @"\r\n", @"\t", @"\u0022", @"\u0026", @"\u003C" })
            {
                foreach ((string text, string secret) in secrets)
                {
                    data.Add(escape, text, secret);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(SecretsAfterEscapes))]
    public void Redact_ShouldRemoveSecretThatFollowsAJsonEscape(string escape, string text, string secret)
    {
        string redacted = this._redactor.Redact($"{{\"msg\":\"failed:{escape}{text}\"}}");

        Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal);
        using var document = System.Text.Json.JsonDocument.Parse(redacted);
        Assert.StartsWith("failed:", document.RootElement.GetProperty("msg").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("password", "correct horse battery")]
    [InlineData("api_key", "k-horse")]
    [InlineData("authorization", "Token horse")]
    [InlineData("cookie", "theme=dark; id=horse")]
    public void Redact_ShouldRemoveSecretFromNestedJson(string name, string value)
    {
        foreach (string quote in new[] { "\\\"", "\\u0022", "\\\\\\\"", "\\\\u0022", "\\u0027" })
        {
            foreach (string separator in new[] { ":", ": ", ":[" })
            {
                string end = separator == ":[" ? "]" : "";
                string redacted = this._redactor.Redact(
                    $$"""{"msg":"body { {{quote}}{{name}}{{quote}}{{separator}}{{quote}}{{value}}{{quote}}{{end}} }","next":"kept"}"""
                );

                Assert.DoesNotContain("horse", redacted, StringComparison.Ordinal);
                using var document = System.Text.Json.JsonDocument.Parse(redacted);
                Assert.StartsWith("body {", document.RootElement.GetProperty("msg").GetString(), StringComparison.Ordinal);
                Assert.Equal("kept", document.RootElement.GetProperty("next").GetString());
            }
        }
    }

    [Theory]
    [InlineData("""{"password":"it's-s3cr3t","next":"kept"}""", """{"password":"[REDACTED]","next":"kept"}""")]
    [InlineData("""{"password":"it's two words","next":"kept"}""", """{"password":"[REDACTED]","next":"kept"}""")]
    [InlineData("""{"password":"hun\"ter2 words","next":"kept"}""", """{"password":"[REDACTED]","next":"kept"}""")]
    [InlineData("""{"password":"a\\","next":"kept"}""", """{"password":"[REDACTED]","next":"kept"}""")]
    [InlineData("""{"m":"{\"password\":\"it's two words\",\"user\":\"ann\"}"}""", """{"m":"{\"password\":\"[REDACTED]\",\"user\":\"ann\"}"}""")]
    [InlineData("""{"m":"{\u0022password\u0022:\u0022it's two words\u0022,\u0022user\u0022:1}"}""", """{"m":"{\u0022password\u0022:\u0022[REDACTED]\u0022,\u0022user\u0022:1}"}""")]
    [InlineData("""{"m":"password='abc","next":"it's"}""", """{"m":"password='[REDACTED]","next":"it's"}""")]
    [InlineData("password='say \"hi\" now' next", "password='[REDACTED]' next")]
    public void Redact_ShouldRemoveWholeSecret_WhenItContainsAnotherQuote(string input, string expected)
    {
        Assert.Equal(expected, this._redactor.Redact(input));
    }

    [Theory]
    [InlineData("""{"password"=>"two words", "user"=>"ann"}""", """{"password"=>"[REDACTED]", "user"=>"ann"}""")]
    [InlineData("'password' => 'two words', 'user' => 'ann'", "'password' => '[REDACTED]', 'user' => 'ann'")]
    [InlineData("password => hunter2 next", "password => [REDACTED] next")]
    [InlineData("'api_key' => ['two words']", "'api_key' => ['[REDACTED]']")]
    [InlineData(@"Password=ab\cd99;Database=x", "Password=[REDACTED];Database=x")]
    [InlineData("""password="ab\cd 99" next""", """password="[REDACTED]" next""")]
    [InlineData("""{"m":"missing token:"}""", """{"m":"missing token:"}""")]
    public void Redact_ShouldRemoveOnlyTheSecret(string input, string expected)
    {
        Assert.Equal(expected, this._redactor.Redact(input));
    }

    [Fact]
    public void Redact_ShouldKeepTheOtherFieldsOfNestedJson()
    {
        Assert.Equal(
            """{\u0022password\u0022:\u0022[REDACTED]\u0022,\u0022user\u0022:\u0022ann\u0022}""",
            this._redactor.Redact("""{\u0022password\u0022:\u0022two words\u0022,\u0022user\u0022:\u0022ann\u0022}""")
        );
    }

    [Theory]
    [InlineData("""Basic abc\u002Bdef== sent""", "Basic [REDACTED] sent")]
    [InlineData("""postgres://u:p\u002Bw@db""", "postgres://u:[REDACTED]@db")]
    [InlineData("next%3DAKIAIOSFODNN7EXAMPLE", "next%3D[REDACTED]")]
    [InlineData("\u001b[31mAKIAIOSFODNN7EXAMPLE", "\u001b[31m[REDACTED]")]
    public void Redact_ShouldRemoveWholeSecret_WhenTextIsEncoded(string input, string expected)
    {
        Assert.Equal(expected, this._redactor.Redact(input));
    }

    [Fact]
    public void Redact_ShouldStayFast_WhenTextIsFullOfEscapes()
    {
        foreach (string part in new[] { "\\", "\\u0022", "password\\", "password\\u0022:\\u0022", "Basic a\\u002B", "a://b\\u002B:", "password=\"'", "password='\\\"", "password=\\'" })
        {
            string input = string.Concat(Enumerable.Repeat(part, 64_000 / part.Length));

            Assert.NotNull(this._redactor.Redact(input));
        }
    }

    [Theory]
    [InlineData("Task sk-learn-pipeline-training finished on disk-1234567890123456789")]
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
