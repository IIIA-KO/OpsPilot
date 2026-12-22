using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace OpsPilot.Api.RateLimiting;

internal static class RateLimitingExtensions
{
    public const string InvestigationCreationPolicy = "investigation-creation";

    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureRateLimiting()
        {
            builder.Services
                .AddOptions<RateLimitingOptions>()
                .BindConfiguration(RateLimitingOptions.SectionName)
                .Validate(
                    options => options.InvestigationCreation is { PermitLimit: > 0, WindowSeconds: > 0, QueueLimit: >= 0 },
                    $"{RateLimitingOptions.SectionName}:InvestigationCreation needs a positive PermitLimit and WindowSeconds and a QueueLimit of 0 or more."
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

                rateLimiter.AddPolicy(InvestigationCreationPolicy, context =>
                {
                    FixedWindowLimit limit = context.RequestServices
                        .GetRequiredService<IOptions<RateLimitingOptions>>()
                        .Value.InvestigationCreation;

                    return RateLimitPartition.GetFixedWindowLimiter(
                        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = limit.PermitLimit,
                            Window = TimeSpan.FromSeconds(limit.WindowSeconds),
                            QueueLimit = limit.QueueLimit,
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        }
                    );
                });
            });

            return builder;
        }
    }
}
