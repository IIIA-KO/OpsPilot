using OpsPilot.Domain.Integrations;

namespace OpsPilot.Domain.Tests;

public sealed class HttpEndpointTests
{
    [Theory]
    [InlineData("https://prometheus.example.com", "https://prometheus.example.com")]
    [InlineData("  HTTP://Prometheus.Example.com:9090/  ", "http://prometheus.example.com:9090")]
    [InlineData("https://example.com/monitoring/prometheus/", "https://example.com/monitoring/prometheus")]
    [InlineData("http://[2001:db9::1]:9090", "http://[2001:db9::1]:9090")]
    public void Create_ShouldNormalizeUrl(string input, string expected)
    {
        Assert.Equal(expected, Create(input).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("prometheus:9090")]
    [InlineData("/api")]
    [InlineData("ftp://example.com")]
    [InlineData("file:///etc/passwd")]
    [InlineData("gopher://example.com")]
    [InlineData("https://user:secret@example.com")]
    [InlineData("https://user@example.com")]
    [InlineData("https://example.com?token=secret")]
    [InlineData("https://example.com/#fragment")]
    [InlineData("https://example.com\\@internal")]
    [InlineData("https://example.com:0")]
    [InlineData("https://exa\nmple.com")]
    public void Create_ShouldReturnError_WhenUrlIsNotAPlainHttpAddress(string? input)
    {
        Assert.Equal(IntegrationErrors.InvalidBaseUrl, Assert.IsType<Error>(HttpEndpoint.Create(input, IntegrationErrors.InvalidBaseUrl).Value));
    }

    [Fact]
    public void Create_ShouldReturnError_WhenUrlIsTooLong()
    {
        string input = $"https://example.com/{new string('a', HttpEndpoint.MaxLength)}";

        Assert.IsType<Error>(HttpEndpoint.Create(input, IntegrationErrors.InvalidBaseUrl).Value);
    }

    [Theory]
    [InlineData("https://example.com/other", true)]
    [InlineData("https://EXAMPLE.com:443", true)]
    [InlineData("http://example.com", false)]
    [InlineData("https://example.com:8443", false)]
    [InlineData("https://example.org", false)]
    public void HasSameOrigin_ShouldCompareSchemeHostAndPort(string other, bool expected)
    {
        Assert.Equal(expected, Create("https://example.com").HasSameOrigin(Create(other)));
    }

    private static HttpEndpoint Create(string input) =>
        Assert.IsType<HttpEndpoint>(HttpEndpoint.Create(input, IntegrationErrors.InvalidBaseUrl).Value);
}
