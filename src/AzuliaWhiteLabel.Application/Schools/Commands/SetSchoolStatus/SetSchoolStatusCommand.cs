using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Schools;
using Mediator;

namespace AzuliaWhiteLabel.Application.Schools.Commands.SetSchoolStatus;

/// <summary>Pauses (blocks its members in the API) or resumes a school of the request tenant.</summary>
public sealed record SetSchoolStatusCommand(Guid Id, bool Paused) : ICommand<Result>;

internal sealed class SetSchoolStatusHandler(ISchoolRepository schools, IAccessCacheInvalidator access, TimeProvider clock)
    : ICommandHandler<SetSchoolStatusCommand, Result>
{
    public async ValueTask<Result> Handle(SetSchoolStatusCommand command, CancellationToken ct)
    {
        var school = await schools.GetByIdAsync(command.Id, ct);
        if (school is null)
            return Result.Failure(SchoolErrors.NotFound);

        var now = clock.GetUtcNow();
        var changed = command.Paused ? school.Pause(now) : school.Resume(now);
        if (changed.IsFailure)
            return changed;

        await schools.UpdateAsync(school, ct);
        access.Invalidate();
        return Result.Success();
    }
}
