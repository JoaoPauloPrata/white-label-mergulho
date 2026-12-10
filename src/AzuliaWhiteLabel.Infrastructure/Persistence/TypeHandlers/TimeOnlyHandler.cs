using System.Data;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.TypeHandlers;

/// <summary>
/// Maps <c>time</c> (without time zone) to <see cref="TimeOnly"/>: wall-clock time, read exactly as written.
/// Never route it through a <see cref="DateTime"/> with a time zone: the database runs in UTC and a class
/// at 08:00 would move by the offset (pitfall 3 of reference/azulia-integracao-evo/AGENTS.md).
/// </summary>
internal sealed class TimeOnlyHandler : SqlMapper.TypeHandler<TimeOnly>
{
    public override void SetValue(IDbDataParameter parameter, TimeOnly value)
    {
        parameter.DbType = DbType.Time;
        parameter.Value = value;
    }

    public override TimeOnly Parse(object value) => value switch
    {
        TimeOnly t => t,
        TimeSpan ts => TimeOnly.FromTimeSpan(ts),
        _ => throw new InvalidCastException($"Cannot convert {value.GetType()} to TimeOnly.")
    };
}
