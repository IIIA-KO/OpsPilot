using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal static class KnownDevices
{
    public static IssuedDevice Add(OpsPilotDbContext context, Guid userId, DateTimeOffset now, TimeSpan lifetime)
    {
        string key = SessionKeys.New();
        DateTimeOffset expiresAt = now + lifetime;
        context.KnownDevices.Add(new KnownDeviceRecord
        {
            Id = Guid.CreateVersion7(now),
            KeyHash = SessionKeys.Hash(key),
            UserId = userId,
            CreatedAt = now,
            ExpiresAt = expiresAt,
        });

        return new IssuedDevice(key, expiresAt);
    }

    public static Task<int> DeleteByKeyAsync(
        OpsPilotDbContext context,
        string key,
        CancellationToken cancellationToken
    )
    {
        byte[] hash = SessionKeys.Hash(key);

        return context.KnownDevices.Where(x => x.KeyHash == hash).ExecuteDeleteAsync(cancellationToken);
    }

    public static Task<int> DeleteAllAsync(
        OpsPilotDbContext context,
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        return context.KnownDevices.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
    }
}
