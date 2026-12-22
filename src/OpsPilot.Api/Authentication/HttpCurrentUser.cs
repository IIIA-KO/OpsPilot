using System.Security.Claims;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Authentication;

internal sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        this._httpContextAccessor = httpContextAccessor;
    }

    public Guid UserId =>
        Guid.TryParse(this._httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid id)
            ? id
            : throw new InvalidOperationException("The request has no authenticated user.");
}
