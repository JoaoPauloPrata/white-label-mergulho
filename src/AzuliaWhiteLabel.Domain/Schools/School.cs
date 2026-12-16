using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Schools;

/// <summary>Operational unit of a tenant: it has students, classes and staff.</summary>
public sealed class School : Entity
{
    private const int MaxNameLength = 200;

    private School() { }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = null!;
    public SchoolAddress Address { get; private set; } = SchoolAddress.Empty;
    public SchoolKind Kind { get; private set; }
    public SchoolStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsActive => Status == SchoolStatus.Active;

    public static Result<School> Create(
        Guid tenantId, string name, SchoolAddress address, SchoolKind kind, DateTimeOffset now)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is 0 or > MaxNameLength)
            return Result.Failure<School>(SchoolErrors.NameInvalid);

        return Result.Success(new School
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Name = trimmedName,
            Address = address,
            Kind = kind,
            Status = SchoolStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        });
    }

    // Persistence only: rebuilds the aggregate from stored state without re-running invariants.
    public static School Restore(Guid id, Guid tenantId, string name, SchoolAddress address, SchoolKind kind,
        SchoolStatus status, DateTimeOffset createdAt, DateTimeOffset updatedAt) => new()
    {
        Id = id,
        TenantId = tenantId,
        Name = name,
        Address = address,
        Kind = kind,
        Status = status,
        CreatedAt = createdAt,
        UpdatedAt = updatedAt
    };

    public Result UpdateDetails(string name, SchoolAddress address, DateTimeOffset now)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is 0 or > MaxNameLength)
            return Result.Failure(SchoolErrors.NameInvalid);

        Name = trimmedName;
        Address = address;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Pause(DateTimeOffset now)
    {
        if (Status == SchoolStatus.Paused)
            return Result.Failure(SchoolErrors.AlreadyPaused);

        Status = SchoolStatus.Paused;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Resume(DateTimeOffset now)
    {
        if (Status != SchoolStatus.Paused)
            return Result.Failure(SchoolErrors.NotPaused);

        Status = SchoolStatus.Active;
        UpdatedAt = now;
        return Result.Success();
    }
}
