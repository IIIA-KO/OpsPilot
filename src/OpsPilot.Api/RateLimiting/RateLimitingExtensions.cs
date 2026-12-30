using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Demo;

namespace OpsPilot.Api.RateLimiting;

internal static class RateLimitingExtensions
{
    public const string InvestigationCreationPolicy = "investigation-creation";
    public const string InvestigationCancellationPolicy = "investigation-cancellation";
    public const string IntegrationManagementPolicy = "integration-management";
    public const string AISettingsPolicy = "ai-settings";
    public const string AIProviderManagementPolicy = "ai-provider-management";
    public const string AIProviderTestPolicy = "ai-provider-test";
    public const string AnalysisRunPolicy = "analysis-run";
    public const string RcaDocumentPolicy = "rca-document";
    public const string IntegrationTestPolicy = "integration-test";
    public const string AnonymousAuthenticationPolicy = "authentication";
    public const string PasswordChangePolicy = "password-change";
    public const string WorkspaceManagementPolicy = "workspace-management";
    public const string InvitationPolicy = "invitation";
    public const string SetupStatusPolicy = "setup-status";
    public const string DemoPolicy = "demo";
    public const string DemoStatePolicy = "demo-state";

    private const int Ipv6PrefixBytes = 8;

    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureRateLimiting()
        {
            builder.Services
                .AddOptions<RateLimitingOptions>()
                .BindConfiguration(RateLimitingOptions.SectionName)
                .Validate(
                    options => IsValid(options.Demo),
                    $"{RateLimitingOptions.SectionName}:Demo needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.DemoState),
                    $"{RateLimitingOptions.SectionName}:DemoState needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.DemoRequests),
                    $"{RateLimitingOptions.SectionName}:DemoRequests needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.InvestigationCreation),
                    $"{RateLimitingOptions.SectionName}:InvestigationCreation needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.InvestigationCancellation),
                    $"{RateLimitingOptions.SectionName}:InvestigationCancellation needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.IntegrationManagement),
                    $"{RateLimitingOptions.SectionName}:IntegrationManagement needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.AISettings),
                    $"{RateLimitingOptions.SectionName}:AISettings needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.AIProviderManagement),
                    $"{RateLimitingOptions.SectionName}:AIProviderManagement needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.AIProviderTest),
                    $"{RateLimitingOptions.SectionName}:AIProviderTest needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.AnalysisRun),
                    $"{RateLimitingOptions.SectionName}:AnalysisRun needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.RcaDocument),
                    $"{RateLimitingOptions.SectionName}:RcaDocument needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.IntegrationTest),
                    $"{RateLimitingOptions.SectionName}:IntegrationTest needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.Authentication),
                    $"{RateLimitingOptions.SectionName}:Authentication needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.WorkspaceManagement),
                    $"{RateLimitingOptions.SectionName}:WorkspaceManagement needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.Invitation),
                    $"{RateLimitingOptions.SectionName}:Invitation needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .Validate(
                    options => IsValid(options.SetupStatus),
                    $"{RateLimitingOptions.SectionName}:SetupStatus needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
                )
                .ValidateOnStart();

            builder.Services.AddRateLimiter(rateLimiter =>
            {
                rateLimiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                rateLimiter.OnRejected = static (context, _) =>
                {
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
                    {
                        context.HttpContext.Response.Headers.RetryAfter =
                            ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                    }

                    return ValueTask.CompletedTask;
                };

                rateLimiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    context.RequestServices.GetRequiredService<DemoOptions>().Enabled
                        && context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                            ? FixedWindow(
                                context,
                                AddressPartition(context.Connection.RemoteIpAddress),
                                options => options.DemoRequests
                            )
                            : RateLimitPartition.GetNoLimiter(string.Empty));

                rateLimiter.AddPolicy(InvestigationCreationPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.InvestigationCreation));
                rateLimiter.AddPolicy(InvestigationCancellationPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.InvestigationCancellation));
                rateLimiter.AddPolicy(IntegrationManagementPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.IntegrationManagement));
                rateLimiter.AddPolicy(AISettingsPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.AISettings));
                rateLimiter.AddPolicy(AIProviderManagementPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.AIProviderManagement));
                rateLimiter.AddPolicy(AIProviderTestPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.AIProviderTest));
                rateLimiter.AddPolicy(AnalysisRunPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.AnalysisRun));
                rateLimiter.AddPolicy(RcaDocumentPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.RcaDocument));
                rateLimiter.AddPolicy(IntegrationTestPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.IntegrationTest));
                rateLimiter.AddPolicy(AnonymousAuthenticationPolicy, context =>
                    FixedWindow(context, AddressPartition(context.Connection.RemoteIpAddress), options => options.Authentication));
                rateLimiter.AddPolicy(WorkspaceManagementPolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.WorkspaceManagement));
                rateLimiter.AddPolicy(InvitationPolicy, context =>
                    FixedWindow(context, AddressPartition(context.Connection.RemoteIpAddress), options => options.Invitation));
                rateLimiter.AddPolicy(SetupStatusPolicy, context =>
                    FixedWindow(context, AddressPartition(context.Connection.RemoteIpAddress), options => options.SetupStatus));
                rateLimiter.AddPolicy(DemoPolicy, context =>
                    FixedWindow(context, AddressPartition(context.Connection.RemoteIpAddress), options => options.Demo));
                rateLimiter.AddPolicy(DemoStatePolicy, context =>
                    FixedWindow(context, AddressPartition(context.Connection.RemoteIpAddress), options => options.DemoState));
                rateLimiter.AddPolicy(PasswordChangePolicy, context =>
                    FixedWindow(context, UserPartition(context), options => options.Authentication));
            });

            return builder;
        }
    }

    // One IPv6 client normally controls a whole /64, so the address alone would not limit it.
    internal static string AddressPartition(IPAddress? address)
    {
        if (address is null)
        {
            return string.Empty;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes(), 0, Ipv6PrefixBytes)
            : address.ToString();
    }

    private static bool IsValid(FixedWindowLimit limit) =>
        limit is { PermitLimit: > 0, WindowSeconds: > 0, QueueLimit: >= 0 };

    // All visitors of a demo share one user, so a limit per user would let one of them block the others.
    private static string UserPartition(HttpContext context) =>
        context.RequestServices.GetRequiredService<DemoOptions>().Enabled
            ? AddressPartition(context.Connection.RemoteIpAddress)
            : context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    private static RateLimitPartition<string> FixedWindow(
        HttpContext context,
        string partition,
        Func<RateLimitingOptions, FixedWindowLimit> select
    )
    {
        FixedWindowLimit limit = select(context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value);

        return RateLimitPartition.GetFixedWindowLimiter(
            partition,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit.PermitLimit,
                Window = TimeSpan.FromSeconds(limit.WindowSeconds),
                QueueLimit = limit.QueueLimit,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            }
        );
    }
}
