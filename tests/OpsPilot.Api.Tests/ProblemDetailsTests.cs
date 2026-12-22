using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests;

public sealed class ProblemDetailsTests : IClassFixture<ApiFactory>
{
    private const string SecretMessage = "secret-internal-message-do-not-leak";

    private readonly ApiFactory _factory;

    public ProblemDetailsTests(ApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Request_ShouldReturnProblemWithoutExceptionDetail_WhenExceptionIsUnhandled(string environment)
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureServices(services => services.AddTransient<IStartupFilter, ThrowingStartupFilter>());
        });
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/test/throw", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(SecretMessage, body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);

        using var json = JsonDocument.Parse(body);
        Assert.Equal(500, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("General.ServerFailure", json.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
        Assert.False(json.RootElement.TryGetProperty("detail", out _));
        Assert.False(json.RootElement.TryGetProperty("exception", out _));
    }

    [Fact]
    public async Task Request_ShouldReturnProblemWithTraceId_WhenRouteIsUnknown()
    {
        using HttpClient client = this._factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/does-not-exist", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        using var json = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
        Assert.Equal("General.NotFound", json.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(400, "General.BadRequest")]
    [InlineData(401, "General.Unauthorized")]
    [InlineData(403, "General.Forbidden")]
    [InlineData(405, "General.MethodNotAllowed")]
    [InlineData(409, "General.Conflict")]
    [InlineData(413, "General.PayloadTooLarge")]
    [InlineData(415, "General.UnsupportedMediaType")]
    [InlineData(422, "General.UnprocessableEntity")]
    [InlineData(429, "General.RateLimitExceeded")]
    [InlineData(418, "General.RequestRejected")]
    [InlineData(502, "General.BadGateway")]
    [InlineData(503, "General.ServiceUnavailable")]
    [InlineData(504, "General.GatewayTimeout")]
    [InlineData(500, "General.ServerFailure")]
    public async Task Request_ShouldReturnCodeFromStatus_WhenFrameworkCreatesProblem(int status, string expectedCode)
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddTransient<IStartupFilter, StatusStartupFilter>()));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync($"/test/status/{status}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(expectedCode, json.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
    }

    private sealed class StatusStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                next(app);
                app.Use((HttpContext context, RequestDelegate _) =>
                {
                    if (context.Request.Path.StartsWithSegments("/test/status", out PathString rest))
                    {
                        context.Response.StatusCode = int.Parse(rest.Value!.TrimStart('/'), CultureInfo.InvariantCulture);
                    }

                    return Task.CompletedTask;
                });
            };
        }
    }

    private sealed class ThrowingStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                next(app);
                app.Use((HttpContext context, RequestDelegate _) => context.Request.Path == "/test/throw"
                    ? throw new InvalidOperationException(SecretMessage)
                    : Task.CompletedTask);
            };
        }
    }
}
