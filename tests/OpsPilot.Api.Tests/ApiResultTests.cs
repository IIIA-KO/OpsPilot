using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.ApiResults;
using OpsPilot.Domain;

namespace OpsPilot.Api.Tests;

public sealed class ApiResultTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ApiResultTests(WebApplicationFactory<Program> factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData(ErrorType.Validation, HttpStatusCode.BadRequest)]
    [InlineData(ErrorType.Problem, HttpStatusCode.BadRequest)]
    [InlineData(ErrorType.Unauthorized, HttpStatusCode.Unauthorized)]
    [InlineData(ErrorType.NotFound, HttpStatusCode.NotFound)]
    [InlineData(ErrorType.Conflict, HttpStatusCode.Conflict)]
    [InlineData(ErrorType.Forbidden, HttpStatusCode.Forbidden)]
    public async Task Expected_error_maps_to_status_with_its_code_and_description(ErrorType type, HttpStatusCode status)
    {
        var error = new Error("Investigations.AlreadyRunning", "An investigation is already running.", type);

        (int statusCode, JsonElement body) = await this.ExecuteAsync(error);

        Assert.Equal((int)status, statusCode);
        Assert.Equal("Investigations.AlreadyRunning", body.GetProperty("code").GetString());
        Assert.Equal("An investigation is already running.", body.GetProperty("detail").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("title").GetString()));
        Assert.StartsWith("https://tools.ietf.org/html/rfc9110#", body.GetProperty("type").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failure_maps_to_500_without_its_code_or_description()
    {
        var error = Error.Failure("Database.ConnectionFailed", "Host=db;Password=secret");

        (int statusCode, JsonElement body) = await this.ExecuteAsync(error);

        Assert.Equal(StatusCodes.Status500InternalServerError, statusCode);
        Assert.Equal("General.ServerFailure", body.GetProperty("code").GetString());
        Assert.False(body.TryGetProperty("detail", out _));
        Assert.DoesNotContain("secret", body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Validation_error_includes_each_inner_error()
    {
        var error = new ValidationError([Error.Validation("Investigations.TitleRequired", "Title is required.")]);

        (int statusCode, JsonElement body) = await this.ExecuteAsync(error);

        Assert.Equal(StatusCodes.Status400BadRequest, statusCode);
        Assert.Equal("General.Validation", body.GetProperty("code").GetString());
        JsonElement inner = Assert.Single(body.GetProperty("errors").EnumerateArray());
        Assert.Equal("Investigations.TitleRequired", inner.GetProperty("code").GetString());
        Assert.Equal("Title is required.", inner.GetProperty("description").GetString());
        Assert.False(inner.TryGetProperty("type", out _));
    }

    [Fact]
    public async Task Error_case_of_a_union_result_maps_through_a_switch()
    {
        Result<Guid> result = Error.NotFound("Investigations.NotFound", "The investigation does not exist.");

        IResult response = result switch
        {
            Guid id => Results.Ok(id),
            Error error => ApiResult.Problem(error),
        };

        (int statusCode, JsonElement body) = await this.ExecuteAsync(response);

        Assert.Equal(StatusCodes.Status404NotFound, statusCode);
        Assert.Equal("Investigations.NotFound", body.GetProperty("code").GetString());
    }

    private Task<(int StatusCode, JsonElement Body)> ExecuteAsync(Error error) => this.ExecuteAsync(ApiResult.Problem(error));

    private async Task<(int StatusCode, JsonElement Body)> ExecuteAsync(IResult response)
    {
        await using AsyncServiceScope scope = this._factory.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Response.Body = new MemoryStream();

        await response.ExecuteAsync(context);

        context.Response.Body.Position = 0;
        using JsonDocument document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("traceId").GetString()));
        return (context.Response.StatusCode, document.RootElement.Clone());
    }
}
