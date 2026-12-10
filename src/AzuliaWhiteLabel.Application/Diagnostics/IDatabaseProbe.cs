namespace AzuliaWhiteLabel.Application.Diagnostics;

/// <summary>Reads server state through the request's connection, to check the whole data path.</summary>
public interface IDatabaseProbe
{
    Task<DatabaseRoundTripDto> RoundTripAsync(CancellationToken ct);
}
