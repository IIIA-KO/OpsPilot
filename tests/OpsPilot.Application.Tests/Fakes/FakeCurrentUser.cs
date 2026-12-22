using OpsPilot.Application.Abstractions;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeCurrentUser : ICurrentUser
{
    public Guid UserId { get; set; } = Guid.NewGuid();
}
