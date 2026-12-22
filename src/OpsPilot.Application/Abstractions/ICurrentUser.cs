namespace OpsPilot.Application.Abstractions;

public interface ICurrentUser
{
    Guid UserId { get; }
}
