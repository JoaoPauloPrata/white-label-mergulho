using AzuliaWhiteLabel.Application.Diagnostics;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Diagnostics;

internal sealed class DatabaseProbe(DbSession session) : IDatabaseProbe
{
    public async Task<DatabaseRoundTripDto> RoundTripAsync(CancellationToken ct)
    {
        const string sql = """
            select pg_current_xact_id()::text as transaction_id,
                   now() as server_time,
                   time '08:00' as wall_clock_time;
            """;

        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleAsync<RoundTripRow>(
            new CommandDefinition(sql, transaction: session.Transaction, cancellationToken: ct));

        return new DatabaseRoundTripDto(
            session.Transaction is not null, row.TransactionId, row.ServerTime, row.WallClockTime);
    }

    private sealed record RoundTripRow(string TransactionId, DateTimeOffset ServerTime, TimeOnly WallClockTime);
}
