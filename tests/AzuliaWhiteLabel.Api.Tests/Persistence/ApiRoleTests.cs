using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Persistence;

/// <summary>The <c>azulia_api</c> role from migration 0001: reads and writes rows, nothing more.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ApiRoleTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Password = "test-only-password";
    private readonly string _table = $"role_probe_{Guid.NewGuid():N}";

    public async Task InitializeAsync()
    {
        // Created by the migration owner, as a later migration would.
        await ExecuteAsOwnerAsync($"""
            create table {_table} (id uuid primary key, name text not null);
            alter table {_table} enable row level security;
            alter role azulia_api with password '{Password}';
            """);
    }

    [Fact]
    public async Task Reads_and_writes_rows_of_tables_created_later_despite_rls()
    {
        await using var connection = await OpenAsApiAsync();
        var id = Guid.NewGuid();

        await using (var insert = new NpgsqlCommand($"insert into {_table} (id, name) values (@id, 'a')", connection))
        {
            insert.Parameters.AddWithValue("id", id);
            await insert.ExecuteNonQueryAsync();
        }

        await using var select = new NpgsqlCommand($"select count(*) from {_table} where id = @id", connection);
        select.Parameters.AddWithValue("id", id);

        Assert.Equal(1L, await select.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Executes_functions_created_later()
    {
        var function = $"{_table}_answer";
        await ExecuteAsOwnerAsync($"create function {function}() returns int language sql stable set search_path = '' as 'select 42'");

        await using var connection = await OpenAsApiAsync();
        await using var command = new NpgsqlCommand($"select {function}()", connection);

        Assert.Equal(42, await command.ExecuteScalarAsync());
    }

    [Theory]
    [InlineData("create table api_role_cannot_create (id int)")]
    [InlineData("truncate {table}")]
    [InlineData("drop table {table}")]
    [InlineData("alter table {table} add column extra text")]
    public async Task Cannot_change_schema_or_truncate(string sql)
    {
        await using var connection = await OpenAsApiAsync();
        await using var command = new NpgsqlCommand(sql.Replace("{table}", _table), connection);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    public Task DisposeAsync() => ExecuteAsOwnerAsync(
        $"drop function if exists {_table}_answer(); drop table if exists {_table};");

    private async Task<NpgsqlConnection> OpenAsApiAsync()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Username = "azulia_api",
            Password = Password,
            Pooling = false
        }.ConnectionString;

        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private async Task ExecuteAsOwnerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
