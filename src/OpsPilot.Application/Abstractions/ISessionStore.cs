namespace OpsPilot.Application.Abstractions;

public sealed record NewSession(
    Guid UserId,
    string SecurityStamp,
    DateTimeOffset ExpiresAt,
    DateTimeOffset AbsoluteExpiresAt
)
{
    public string? DeviceKey { get; init; }

    public bool RememberDevice { get; init; } = true;
}

public sealed record IssuedDevice(string Key, DateTimeOffset ExpiresAt);

public sealed record IssuedSession(string Key, DateTimeOffset ExpiresAt, IssuedDevice? Device);

public sealed record ActiveSession(
    Guid Id,
    Guid UserId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset AbsoluteExpiresAt
);

public interface ISessionStore
{
    Task<IssuedSession?> SignInAsync(
        NewSession session,
        string? replacedKey,
        ClientInfo? client,
        CancellationToken cancellationToken
    );

    Task<ActiveSession?> FindActiveAsync(string key, CancellationToken cancellationToken);

    Task<DateTimeOffset?> RenewAsync(string key, DateTimeOffset expiresAt, CancellationToken cancellationToken);

    Task<bool> SignOutAsync(string key, ClientInfo? client, CancellationToken cancellationToken);

    Task<int> DeleteOthersAsync(Guid userId, Guid keptSessionId, CancellationToken cancellationToken);

    Task<int> DeleteAllAsync(Guid userId, CancellationToken cancellationToken);

    Task<int> RemoveExpiredAsync(CancellationToken cancellationToken);
}
