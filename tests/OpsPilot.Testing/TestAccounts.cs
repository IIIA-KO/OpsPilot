using Microsoft.AspNetCore.Identity;
using Npgsql;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Testing;

public sealed record SeedMembership(Guid UserId, Guid WorkspaceId, WorkspaceRole Role);

public static class TestAccounts
{
    public const string Password = "test account password";

    private static readonly Lazy<string> PasswordHash = new(() =>
        new PasswordHasher<object>().HashPassword(new object(), Password));

    public static string Email(Guid userId) => $"{userId}@test.invalid";

    // The listed users, and those named by a membership, end up with exactly the given memberships.
    public static async Task SeedAsync(
        string connectionString,
        IReadOnlyCollection<Guid> userIds,
        IReadOnlyCollection<SeedMembership> memberships,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(userIds);
        ArgumentNullException.ThrowIfNull(memberships);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        Guid[] users = [.. userIds.Concat(memberships.Select(x => x.UserId)).Distinct()];
        foreach (Guid userId in users)
        {
            string email = Email(userId);
            await ExecuteAsync(
                connection,
                """
                INSERT INTO users (
                    id, display_name, email, normalized_email, user_name, normalized_user_name, password_hash,
                    security_stamp, concurrency_stamp, is_active, lockout_enabled, access_failed_count,
                    email_confirmed, phone_number_confirmed, two_factor_enabled, created_at, updated_at)
                VALUES ($1, 'Test user', $2, $3, $2, $3, $4, $5, $5, TRUE, TRUE, 0, FALSE, FALSE, FALSE, now(), now())
                ON CONFLICT (id) DO UPDATE SET is_active = TRUE
                """,
                cancellationToken,
                userId,
                email,
                email.ToUpperInvariant(),
                PasswordHash.Value,
                Guid.NewGuid().ToString()
            );
        }

        foreach (Guid workspaceId in memberships.Select(x => x.WorkspaceId).Distinct())
        {
            await ExecuteAsync(
                connection,
                """
                INSERT INTO workspaces (id, name, slug, is_active, created_at, updated_at)
                VALUES ($1, 'Test workspace', $2, TRUE, now(), now())
                ON CONFLICT (id) DO UPDATE SET is_active = TRUE
                """,
                cancellationToken,
                workspaceId,
                workspaceId.ToString("N")
            );
        }

        await ExecuteAsync(
            connection,
            "DELETE FROM workspace_memberships WHERE user_id = ANY($1)",
            cancellationToken,
            users
        );
        foreach (SeedMembership membership in memberships)
        {
            await ExecuteAsync(
                connection,
                """
                INSERT INTO workspace_memberships (id, workspace_id, user_id, role, created_at)
                VALUES ($1, $2, $3, $4, now())
                """,
                cancellationToken,
                Guid.CreateVersion7(),
                membership.WorkspaceId,
                membership.UserId,
                membership.Role.ToString()
            );
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        CancellationToken cancellationToken,
        params object[] parameters
    )
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (object parameter in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = parameter });
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
