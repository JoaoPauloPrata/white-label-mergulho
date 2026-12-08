using AzuliaWhiteLabel.Infrastructure.Persistence.TypeHandlers;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence;

internal static class DapperConfiguration
{
    private static int _applied;

    public static void Apply()
    {
        // Dapper settings are process-wide; apply them once even when the host is built several times (tests).
        if (Interlocked.Exchange(ref _applied, 1) == 1) return;

        DefaultTypeMap.MatchNamesWithUnderscores = true; // primary_color -> PrimaryColor

        SqlMapper.AddTypeHandler(new DateTimeOffsetHandler());
        SqlMapper.AddTypeHandler(new DateOnlyHandler());
        SqlMapper.AddTypeHandler(new TimeOnlyHandler());
    }
}
