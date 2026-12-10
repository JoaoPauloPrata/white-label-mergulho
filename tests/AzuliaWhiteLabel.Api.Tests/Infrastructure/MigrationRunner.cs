using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>
/// Applies the <c>NNNN_description.sql</c> files of a directory in file name order,
/// the same order the Supabase MCP applies them in production.
/// </summary>
internal static class MigrationRunner
{
    public static async Task ApplyAsync(string connectionString, string directory, CancellationToken ct = default)
    {
        var files = Directory.GetFiles(directory, "*.sql").Order(StringComparer.Ordinal).ToList();
        if (files.Count == 0) return;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);

        foreach (var file in files)
        {
            var sql = await File.ReadAllTextAsync(file, ct);
            await using var command = new NpgsqlCommand(sql, connection);

            try
            {
                await command.ExecuteNonQueryAsync(ct);
            }
            catch (PostgresException ex)
            {
                throw new InvalidOperationException($"Migration '{Path.GetFileName(file)}' failed: {ex.MessageText}", ex);
            }
        }
    }
}
