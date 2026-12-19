using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Evaluations;

/// <param name="Description">What the grade means (rubric descriptor), shown to the evaluator. Optional.</param>
public sealed record GradeOption(string Key, string Label, int Points, string? Description = null);

/// <summary>Attendance band: from <paramref name="MinPercent"/> (inclusive) up, unless a higher band applies.</summary>
public sealed record AttendanceBand(int MinPercent, int Points);

/// <summary>A phase starts at <paramref name="MinPercent"/> of the maximum score.</summary>
public sealed record PhaseThreshold(int Phase, int MinPercent);

/// <summary>
/// How an evaluation is scored (task 070). Configurable per tenant; the default reproduces the Azulia model:
/// competencies in three grades (1/2/4), attendance in bands (0/10/15/20), two attitudes (1/5/10) and three phases.
/// </summary>
public sealed record EvaluationModel(
    IReadOnlyList<GradeOption> CompetencyGrades,
    IReadOnlyList<AttendanceBand> AttendanceBands,
    IReadOnlyList<string> Attitudes,
    IReadOnlyList<GradeOption> AttitudeOptions,
    IReadOnlyList<PhaseThreshold> Phases)
{
    public static readonly Error Invalid = Error.Validation("Evaluation.ModelInvalid");

    /// <summary>Up to 11 grades, so a 0–10 numeric scale fits.</summary>
    public const int MaxGrades = 11;

    public const int MaxDescription = 200;

    public static readonly EvaluationModel Default = new(
        [new("ED", "Em desenvolvimento", 1), new("DB", "Desenvolvido bem", 2), new("DMB", "Desenvolvido muito bem", 4)],
        // Azulia: up to 50% → 10, up to 70% → 15, above → 20; no recorded lesson → 0 (handled apart).
        [new(0, 10), new(51, 15), new(71, 20)],
        ["Participação", "Comportamento"],
        [new("ED", "Em desenvolvimento", 1), new("AV", "Às vezes", 5), new("S", "Sempre", 10)],
        [new(1, 0), new(2, 60), new(3, 80)]);

    public int TopPhase => Phases.Max(p => p.Phase);

    public int MaxCompetencyPoints => CompetencyGrades.Max(g => g.Points);

    public int MaxAttendancePoints => AttendanceBands.Max(b => b.Points);

    public int MaxAttitudePoints => AttitudeOptions.Max(o => o.Points);

    /// <summary>Points of the attendance; a class without recorded lessons scores 0 (and that is valid).</summary>
    public int AttendancePoints(int lessons, int attended)
    {
        if (lessons == 0) return 0;
        var percent = (int)Math.Round(attended * 100.0 / lessons, MidpointRounding.AwayFromZero);
        return AttendanceBands.Where(b => percent >= b.MinPercent).OrderByDescending(b => b.MinPercent).First().Points;
    }

    public int MaxPoints(int competencies)
        => competencies * MaxCompetencyPoints + MaxAttendancePoints + Attitudes.Count * MaxAttitudePoints;

    public int PhaseFor(int percent)
        => Phases.Where(p => percent >= p.MinPercent).OrderByDescending(p => p.MinPercent).First().Phase;

    /// <summary>
    /// Checks a model sent by an admin: scales of 2 to <see cref="MaxGrades"/> grades with unique keys and labels, a band
    /// and a phase starting at 0.
    /// </summary>
    public Result Validate()
    {
        bool ValidOptions(IReadOnlyList<GradeOption> options)
            => options.Count is >= 2 and <= MaxGrades
               && options.All(o => o.Key.Length is > 0 and <= 10 && o.Label.Trim().Length is > 0 and <= 60 && o.Points is >= 0 and <= 1000
                                   && (o.Description is null || o.Description.Length <= MaxDescription))
               && options.Select(o => o.Label.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == options.Count
               && options.Select(o => o.Key).Distinct().Count() == options.Count;

        var valid = ValidOptions(CompetencyGrades) && ValidOptions(AttitudeOptions)
            && AttendanceBands.Count is > 0 and <= 10 && AttendanceBands.Any(b => b.MinPercent == 0)
            && AttendanceBands.All(b => b.MinPercent is >= 0 and <= 100 && b.Points is >= 0 and <= 1000)
            && AttendanceBands.Select(b => b.MinPercent).Distinct().Count() == AttendanceBands.Count
            && Attitudes.Count <= 10 && Attitudes.All(a => a.Trim().Length is > 0 and <= 80)
            && Phases.Count is > 0 and <= 10 && Phases.Any(p => p.MinPercent == 0)
            && Phases.All(p => p.Phase >= 1 && p.MinPercent is >= 0 and <= 100)
            && Phases.Select(p => p.Phase).Distinct().Count() == Phases.Count
            && Phases.Select(p => p.MinPercent).Distinct().Count() == Phases.Count;

        return valid ? Result.Success() : Result.Failure(Invalid);
    }
}
