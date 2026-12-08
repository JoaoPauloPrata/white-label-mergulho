namespace AzuliaWhiteLabel.Application.Diagnostics;

/// <param name="InTransaction">True when the statement ran inside the pipeline's transaction.</param>
/// <param name="TransactionId">Postgres transaction id of the statement.</param>
/// <param name="ServerTime">Server clock (UTC).</param>
/// <param name="WallClockTime">A <c>time</c> literal read back as wall-clock time, with no time zone shift.</param>
public sealed record DatabaseRoundTripDto(
    bool InTransaction, string TransactionId, DateTimeOffset ServerTime, TimeOnly WallClockTime);
