using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Diagnostics.Commands.RunDatabaseRoundTrip;

internal sealed class RunDatabaseRoundTripHandler(IDatabaseProbe probe)
    : ICommandHandler<RunDatabaseRoundTripCommand, Result<DatabaseRoundTripDto>>
{
    public async ValueTask<Result<DatabaseRoundTripDto>> Handle(
        RunDatabaseRoundTripCommand command, CancellationToken cancellationToken)
        => Result.Success(await probe.RoundTripAsync(cancellationToken));
}
