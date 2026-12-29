using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

// A class, because a record would print the code in ToString.
public sealed class IssuedSetupCode
{
    public required string Code { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}

public interface IWorkspaceSetup
{
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    Task<Result<ProvisionedAccount>> ClaimAsync(
        string code,
        NewOwner owner,
        ClientInfo? client,
        CancellationToken cancellationToken
    );
}

// Separate, so that the API can accept a code but never create one.
public interface ISetupCodeIssuer
{
    Task<Result<IssuedSetupCode>> CreateAsync(CancellationToken cancellationToken);
}
