using System.Data;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.TypeHandlers;

/// <summary>
/// Maps <c>timestamptz</c> to <see cref="DateTimeOffset"/> in UTC. Npgsql reads <c>timestamptz</c> as a UTC
/// <see cref="DateTime"/> and rejects a <see cref="DateTimeOffset"/> with a non-zero offset.
/// </summary>
internal sealed class DateTimeOffsetHandler : SqlMapper.TypeHandler<DateTimeOffset>
{
    public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
        => parameter.Value = value.UtcDateTime;

    public override DateTimeOffset Parse(object value) => value switch
    {
        DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
        DateTimeOffset dto => dto,
        _ => throw new InvalidCastException($"Cannot convert {value.GetType()} to DateTimeOffset.")
    };
}
