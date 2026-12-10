using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Persistence;

[Collection(PostgresCollection.Name)]
public sealed class MigrationRunnerTests(PostgresFixture postgres) : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("migrations_").FullName;

    [Fact]
    public async Task Applies_files_in_name_order_and_persists_data()
    {
        // Written out of order on purpose: 0002 depends on 0001.
        await File.WriteAllTextAsync(Path.Combine(_directory, "0002_seed_samples.sql"),
            "insert into samples (id, opens_at) values ('0196f1a0-0000-7000-8000-000000000001', '08:00');");
        await File.WriteAllTextAsync(Path.Combine(_directory, "0001_create_samples.sql"),
            "create table samples (id uuid primary key, opens_at time not null);");

        var connectionString = await postgres.CreateDatabaseAsync();

        await MigrationRunner.ApplyAsync(connectionString, _directory);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select opens_at from samples", connection);

        Assert.Equal(new TimeOnly(8, 0), await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Names_the_failing_file()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "0001_broken.sql"), "create tabel broken ();");
        var connectionString = await postgres.CreateDatabaseAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => MigrationRunner.ApplyAsync(connectionString, _directory));

        Assert.Contains("0001_broken.sql", ex.Message);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
