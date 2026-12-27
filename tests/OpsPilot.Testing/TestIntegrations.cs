using Npgsql;

namespace OpsPilot.Testing;

public static class TestIntegrations
{
    // One integration per workspace, with an ID that any test can work out from the workspace ID.
    public static Guid IdFor(Guid workspaceId)
    {
        byte[] bytes = workspaceId.ToByteArray(bigEndian: true);
        bytes[8] ^= 0x01;

        return new Guid(bytes, bigEndian: true);
    }

    public static async Task SeedAsync(
        string connectionString,
        IReadOnlyCollection<Guid> workspaceIds,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(workspaceIds);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        foreach (Guid workspaceId in workspaceIds)
        {
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO integrations (
                    id, workspace_id, name, provider_type, base_url, status, configuration, created_at, updated_at)
                VALUES (
                    $1, $2, 'Seeded Prometheus', 'Prometheus', 'https://prometheus.test.invalid', 'Pending',
                    '{"timeoutSeconds": 30, "serviceLabel": "service"}', now(), now())
                """,
                connection
            );
            command.Parameters.Add(new NpgsqlParameter { Value = IdFor(workspaceId) });
            command.Parameters.Add(new NpgsqlParameter { Value = workspaceId });
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
