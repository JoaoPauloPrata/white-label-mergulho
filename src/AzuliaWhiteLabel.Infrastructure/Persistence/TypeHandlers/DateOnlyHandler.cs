using System.Data;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.TypeHandlers;

/// <summary>Maps <c>date</c> to <see cref="DateOnly"/>. A calendar date has no time zone; none is applied.</summary>
internal sealed class DateOnlyHandler : SqlMapper.TypeHandler<DateOnly>
{
    public override void SetValue(IDbDataParameter parameter, DateOnly value)
    {
        parameter.DbType = DbType.Date;
        parameter.Value = value;
    }

    public override DateOnly Parse(object value) => value switch
    {
        DateOnly d => d,
        DateTime dt => DateOnly.FromDateTime(dt),
        _ => throw new InvalidCastException($"Cannot convert {value.GetType()} to DateOnly.")
    };
}
