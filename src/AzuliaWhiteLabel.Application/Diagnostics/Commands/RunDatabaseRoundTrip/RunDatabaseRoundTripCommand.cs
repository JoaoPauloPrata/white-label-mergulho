using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Diagnostics.Commands.RunDatabaseRoundTrip;

/// <summary>
/// Development-only command that crosses Api → Application → Infrastructure inside the pipeline's
/// transaction. It writes nothing; it exists to prove the plumbing.
/// </summary>
public sealed record RunDatabaseRoundTripCommand : ICommand<Result<DatabaseRoundTripDto>>;
