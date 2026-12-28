using System.Net;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Infrastructure.Integrations;

namespace OpsPilot.Integrations.Tests;

public sealed class AddressPolicyTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.8.8.8")]
    [InlineData("0.0.0.0")]
    [InlineData("169.254.169.254")]
    [InlineData("169.254.170.2")]
    [InlineData("100.100.100.200")]
    [InlineData("168.63.129.16")]
    [InlineData("192.0.0.192")]
    [InlineData("224.0.0.1")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fe80::1%1")]
    [InlineData("ff02::1")]
    [InlineData("fd00:ec2::254")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("::127.0.0.1")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    [InlineData("64:ff9b:1::1")]
    [InlineData("::ffff:0:169.254.169.254")]
    [InlineData("2002:7f00:1::")]
    [InlineData("2001:0:1::1")]
    public void Allows_ShouldRejectAddress_EvenWhenOperatorAllowsEverything(string address)
    {
        AddressPolicy policy = Policy(networks: ["0.0.0.0/0", "::/0"], hosts: ["metadata.internal"]);

        Assert.False(policy.Allows("metadata.internal", IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("100.64.0.1")]
    [InlineData("198.18.0.1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("64:ff9b::a00:5")]
    public void Allows_ShouldRejectPrivateAddress_UnlessOperatorAllowsIt(string address)
    {
        var parsed = IPAddress.Parse(address);

        Assert.False(Policy().Allows("prometheus", parsed));
        Assert.True(Policy(hosts: ["Prometheus"]).Allows("prometheus.", parsed));
        Assert.False(Policy(hosts: ["prometheus"]).Allows("other", parsed));
        Assert.True(Policy(networks: ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10", "198.18.0.0/15", "fc00::/7"])
            .Allows("prometheus", parsed));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("2606:4700::1111")]
    [InlineData("::ffff:8.8.8.8")]
    public void Allows_ShouldAcceptPublicAddress(string address)
    {
        Assert.True(Policy().Allows("example.com", IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("http://127.0.0.1:9090", false)]
    [InlineData("http://2130706433", false)]
    [InlineData("http://0x7f.1", false)]
    [InlineData("http://[::1]:9090", false)]
    [InlineData("http://[::ffff:169.254.169.254]", false)]
    [InlineData("http://10.0.0.5", false)]
    [InlineData("http://8.8.8.8", true)]
    [InlineData("http://prometheus:9090", true)]
    public void AllowsConfiguration_ShouldCheckAddressWrittenInUrl(string url, bool expected)
    {
        HttpEndpoint endpoint = Assert.IsType<HttpEndpoint>(HttpEndpoint.Create(url, IntegrationErrors.InvalidBaseUrl).Value);

        Assert.Equal(expected, Policy().AllowsConfiguration(endpoint));
    }

    [Theory]
    [InlineData("10.0.0.0/33", null)]
    [InlineData("10.0.0.0", null)]
    [InlineData(null, "http://prometheus")]
    [InlineData(null, "*")]
    [InlineData(null, "10.0.0.5")]
    public void Options_ShouldBeInvalid_WhenNetworkOrHostIsMalformed(string? network, string? host)
    {
        var options = new EndpointOptions
        {
            AllowedNetworks = network is null ? [] : [network],
            AllowedHosts = host is null ? [] : [host],
        };

        Assert.False(options.IsValid);
    }

    private static AddressPolicy Policy(string[]? networks = null, string[]? hosts = null) =>
        new(new EndpointOptions { AllowedNetworks = networks ?? [], AllowedHosts = hosts ?? [] });
}
