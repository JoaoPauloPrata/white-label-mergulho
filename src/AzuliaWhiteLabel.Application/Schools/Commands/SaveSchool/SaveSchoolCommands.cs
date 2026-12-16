using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Schools;
using FluentValidation;
using Mediator;

namespace AzuliaWhiteLabel.Application.Schools.Commands.SaveSchool;

/// <summary>Creates a school in the request tenant (tenant admins).</summary>
public sealed record CreateSchoolCommand(string Name, string? City, string? State, string? ZipCode, bool Licensed)
    : ICommand<Result<Guid>>;

/// <summary>Updates name and address of a school of the request tenant (tenant admins).</summary>
public sealed record UpdateSchoolCommand(Guid Id, string Name, string? City, string? State, string? ZipCode)
    : ICommand<Result>;

internal sealed class CreateSchoolValidator : AbstractValidator<CreateSchoolCommand>
{
    public CreateSchoolValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithErrorCode(SchoolErrors.NameInvalid.Code)
            .MaximumLength(200).WithErrorCode(SchoolErrors.NameInvalid.Code);
    }
}

internal sealed class UpdateSchoolValidator : AbstractValidator<UpdateSchoolCommand>
{
    public UpdateSchoolValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithErrorCode(SchoolErrors.NameInvalid.Code)
            .MaximumLength(200).WithErrorCode(SchoolErrors.NameInvalid.Code);
    }
}

internal sealed class CreateSchoolHandler(
    ISchoolRepository schools, IClassGroupRepository classes, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<CreateSchoolCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateSchoolCommand command, CancellationToken ct)
    {
        var address = SchoolAddress.Create(command.City, command.State, command.ZipCode);
        if (address.IsFailure)
            return Result.Failure<Guid>(address.Error);

        if (await schools.NameExistsAsync(command.Name, null, ct))
            return Result.Failure<Guid>(SchoolErrors.NameAlreadyUsed);

        var kind = command.Licensed ? SchoolKind.Licensed : SchoolKind.Standard;
        var school = School.Create(tenant.TenantId, command.Name, address.Value, kind, clock.GetUtcNow());
        if (school.IsFailure)
            return Result.Failure<Guid>(school.Error);

        await schools.AddAsync(school.Value, ct);

        // Every school is born with its holding classes (task 042).
        foreach (var holding in Enum.GetValues<HoldingKind>())
            await classes.AddAsync(ClassGroup.CreateHolding(tenant.TenantId, school.Value.Id, holding, clock.GetUtcNow()), ct);

        return Result.Success(school.Value.Id);
    }
}

internal sealed class UpdateSchoolHandler(ISchoolRepository schools, TimeProvider clock)
    : ICommandHandler<UpdateSchoolCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateSchoolCommand command, CancellationToken ct)
    {
        var school = await schools.GetByIdAsync(command.Id, ct);
        if (school is null)
            return Result.Failure(SchoolErrors.NotFound);

        var address = SchoolAddress.Create(command.City, command.State, command.ZipCode);
        if (address.IsFailure)
            return address;

        if (await schools.NameExistsAsync(command.Name, school.Id, ct))
            return Result.Failure(SchoolErrors.NameAlreadyUsed);

        var updated = school.UpdateDetails(command.Name, address.Value, clock.GetUtcNow());
        if (updated.IsFailure)
            return updated;

        await schools.UpdateAsync(school, ct);
        return Result.Success();
    }
}
