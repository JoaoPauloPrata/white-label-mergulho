using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Academics;

public static class AcademicErrors
{
    public static readonly Error AudienceNameInvalid = Error.Validation("Audience.NameInvalid");
    public static readonly Error AudienceNameUsed = Error.Conflict("Audience.NameUsed");
    public static readonly Error AudienceNotFound = Error.NotFound("Audience.NotFound");
    public static readonly Error AudienceInUse = Error.BusinessRule("Audience.InUse");
    public static readonly Error LevelNameInvalid = Error.Validation("Level.NameInvalid");
    public static readonly Error LevelNameUsed = Error.Conflict("Level.NameUsed");
    public static readonly Error LevelNotFound = Error.NotFound("Level.NotFound");
    public static readonly Error CompetencyInvalid = Error.Validation("Level.CompetencyInvalid");
    public static readonly Error OrderInvalid = Error.Validation("Level.OrderInvalid");
}

/// <summary>Audience segment of the tenant (e.g. children, adults), configured by the client.</summary>
public sealed class Audience : Entity
{
    private Audience() { }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = null!;
    public int Order { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Audience> Create(Guid tenantId, string name, int order, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 60) return Result.Failure<Audience>(AcademicErrors.AudienceNameInvalid);
        return Result.Success(new Audience
        {
            Id = Guid.CreateVersion7(), TenantId = tenantId, Name = trimmed, Order = order, CreatedAt = now, UpdatedAt = now
        });
    }

    public static Audience Restore(Guid id, Guid tenantId, string name, int order, DateTimeOffset createdAt,
        DateTimeOffset updatedAt) => new()
    {
        Id = id, TenantId = tenantId, Name = name, Order = order, CreatedAt = createdAt, UpdatedAt = updatedAt
    };

    public Result Rename(string name, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 60) return Result.Failure(AcademicErrors.AudienceNameInvalid);
        Name = trimmed;
        UpdatedAt = now;
        return Result.Success();
    }
}

/// <param name="Category">Optional grouping shown on the evaluation form.</param>
public sealed record Competency(Guid Id, string Name, string? Category);

/// <summary>
/// A step of the progression ladder of the tenant (task 040), with the competencies evaluated in it. Levels are
/// the standard of the network: every school of the tenant uses the same ones. A student may have no level.
/// </summary>
public sealed class Level : Entity
{
    private readonly List<Competency> _competencies = [];

    private Level() { }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = null!;
    public Guid? AudienceId { get; private set; }
    public int Order { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<Competency> Competencies => _competencies.AsReadOnly();

    public static Result<Level> Create(Guid tenantId, string name, Guid? audienceId, int order, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 80) return Result.Failure<Level>(AcademicErrors.LevelNameInvalid);
        return Result.Success(new Level
        {
            Id = Guid.CreateVersion7(), TenantId = tenantId, Name = trimmed, AudienceId = audienceId, Order = order,
            IsActive = true, CreatedAt = now, UpdatedAt = now
        });
    }

    public static Level Restore(Guid id, Guid tenantId, string name, Guid? audienceId, int order, bool isActive,
        DateTimeOffset createdAt, DateTimeOffset updatedAt, IEnumerable<Competency> competencies)
    {
        var level = new Level
        {
            Id = id, TenantId = tenantId, Name = name, AudienceId = audienceId, Order = order, IsActive = isActive,
            CreatedAt = createdAt, UpdatedAt = updatedAt
        };
        level._competencies.AddRange(competencies);
        return level;
    }

    public Result Update(string name, Guid? audienceId, bool isActive, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 80) return Result.Failure(AcademicErrors.LevelNameInvalid);
        Name = trimmed;
        AudienceId = audienceId;
        IsActive = isActive;
        UpdatedAt = now;
        return Result.Success();
    }

    public void MoveTo(int order, DateTimeOffset now)
    {
        Order = order;
        UpdatedAt = now;
    }

    /// <summary>
    /// Replaces the competencies, in the given order. Items with a known id keep it (evaluations already given
    /// to them stay linked); items without id are new.
    /// </summary>
    public Result SetCompetencies(IReadOnlyList<(Guid? Id, string Name, string? Category)> items, DateTimeOffset now)
    {
        var next = new List<Competency>();
        foreach (var (id, name, category) in items)
        {
            var trimmed = name?.Trim() ?? string.Empty;
            var trimmedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            if (trimmed.Length is 0 or > 200 || trimmedCategory is { Length: > 80 })
                return Result.Failure(AcademicErrors.CompetencyInvalid);
            var keptId = id is { } known && _competencies.Any(c => c.Id == known) ? known : Guid.CreateVersion7();
            next.Add(new Competency(keptId, trimmed, trimmedCategory));
        }

        _competencies.Clear();
        _competencies.AddRange(next);
        UpdatedAt = now;
        return Result.Success();
    }
}
