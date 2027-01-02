using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace OpsPilot.Api.Middleware;

internal static class ReverseProxyExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureReverseProxy()
        {
            builder.Services
                .AddOptions<ReverseProxyOptions>()
                .BindConfiguration(ReverseProxyOptions.SectionName)
                .Validate(
                    options => options.HasValidForwardLimit,
                    $"{ReverseProxyOptions.SectionName}:ForwardLimit must be between 1 and 10."
                )
                .Validate(
                    options => options.HasValidProtocolHeader,
                    $"{ReverseProxyOptions.SectionName}:ProtocolHeader must be X-Forwarded-Proto or CloudFront-Forwarded-Proto."
                )
                .Validate(
                    options => options.HasValidProxies,
                    $"{ReverseProxyOptions.SectionName}:TrustedProxies must hold IP addresses only."
                )
                .Validate(
                    options => options.HasValidNetworks,
                    $"{ReverseProxyOptions.SectionName}:TrustedNetworks must hold networks in CIDR notation with a prefix length above 0."
                )
                .Validate<IConfiguration>(
                    (_, configuration) =>
                        !string.Equals(configuration["ForwardedHeaders_Enabled"], "true", StringComparison.OrdinalIgnoreCase),
                    $"ForwardedHeaders_Enabled trusts every sender. Remove it and use {ReverseProxyOptions.SectionName}:TrustedProxies."
                )
                .ValidateOnStart();

            builder.Services
                .AddOptions<ForwardedHeadersOptions>()
                .PostConfigure<IOptions<ReverseProxyOptions>>((options, proxy) =>
                {
                    options.ForwardLimit = proxy.Value.ForwardLimit;
                    options.ForwardedProtoHeaderName = proxy.Value.ProtocolHeader;
                    options.KnownProxies.Clear();
                    options.KnownIPNetworks.Clear();
                    foreach (string address in proxy.Value.TrustedProxies)
                    {
                        options.KnownProxies.Add(IPAddress.Parse(address));
                    }

                    foreach (string network in proxy.Value.TrustedNetworks)
                    {
                        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                    }

                    // With both lists empty the middleware trusts every sender, so it must be switched off.
                    options.ForwardedHeaders = options.KnownProxies.Count + options.KnownIPNetworks.Count == 0
                        ? ForwardedHeaders.None
                        : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                });

            return builder;
        }
    }
}
