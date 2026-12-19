using AzuliaWhiteLabel.Domain.Evaluations;

namespace AzuliaWhiteLabel.Domain.Tests.Evaluations;

public class EvaluationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid C1 = Guid.NewGuid(), C2 = Guid.NewGuid(), C3 = Guid.NewGuid();

    private static Evaluation NewEvaluation(int lessons = 10, int attended = 10) => Evaluation.Start(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(),
        EvaluationModel.Default, [(C1, "Respiração"), (C2, "Flutuação"), (C3, "Pernada")], lessons, attended, Now);

    private static Dictionary<Guid, string?> AllGrades(string grade) => new() { [C1] = grade, [C2] = grade, [C3] = grade };

    [Theory]
    [InlineData(0, 0, 0)]   // no lesson recorded: 0 points, and that is valid
    [InlineData(10, 0, 10)]
    [InlineData(10, 5, 10)]
    [InlineData(10, 6, 15)]
    [InlineData(10, 7, 15)]
    [InlineData(10, 8, 20)]
    public void Attendance_points_follow_the_azulia_bands(int lessons, int attended, int points)
        => Assert.Equal(points, EvaluationModel.Default.AttendancePoints(lessons, attended));

    [Fact]
    public void Total_percent_and_phase_are_computed_by_the_domain()
    {
        var evaluation = NewEvaluation();

        evaluation.Grade(AllGrades("DMB"), ["S", "S"], null, 10, 10, Now);

        // 3 × 4 + 20 + 2 × 10 = 52 of 52.
        Assert.Equal((52, 52, 100, 3), (evaluation.TotalPoints, evaluation.MaxPoints, evaluation.Percent, evaluation.Phase));

        evaluation.Grade(AllGrades("ED"), ["ED", "AV"], null, 10, 4, Now);
        // 3 × 1 + 10 + 1 + 5 = 19 of 52 → 37% → phase 1.
        Assert.Equal((19, 37, 1), (evaluation.TotalPoints, evaluation.Percent, evaluation.Phase));
    }

    [Fact]
    public void Unknown_grade_is_refused()
        => Assert.Equal(EvaluationErrors.GradeInvalid, NewEvaluation().Grade(AllGrades("XX"), [], null, 0, 0, Now).Error);

    [Fact]
    public void Submitting_needs_every_grade()
    {
        var evaluation = NewEvaluation();
        evaluation.Grade(new Dictionary<Guid, string?> { [C1] = "DB" }, ["S", "S"], null, 0, 0, Now);

        Assert.Equal(EvaluationErrors.Incomplete, evaluation.Submit(Now).Error);
    }

    [Fact]
    public void Invalid_transitions_are_refused()
    {
        var evaluation = NewEvaluation();
        Assert.Equal(EvaluationErrors.InvalidTransition, evaluation.Approve(Guid.NewGuid(), true, null, Now).Error);
        Assert.Equal(EvaluationErrors.InvalidTransition, evaluation.Reject(Guid.NewGuid(), "x", Now).Error);

        evaluation.Grade(AllGrades("DB"), ["S", "AV"], null, 4, 4, Now);
        evaluation.Submit(Now);
        Assert.Equal(EvaluationErrors.InvalidTransition, evaluation.Submit(Now).Error);
        Assert.Equal(EvaluationErrors.InvalidTransition, evaluation.Grade(AllGrades("DB"), ["S", "S"], null, 4, 4, Now).Error);
    }

    [Fact]
    public void Rejection_needs_a_reason_and_sends_back_to_redo()
    {
        var evaluation = NewEvaluation();
        evaluation.Grade(AllGrades("DB"), ["S", "AV"], null, 4, 4, Now);
        evaluation.Submit(Now);

        Assert.Equal(EvaluationErrors.ReasonRequired, evaluation.Reject(Guid.NewGuid(), "  ", Now).Error);
        Assert.True(evaluation.Reject(Guid.NewGuid(), "Rever a pernada", Now).IsSuccess);
        Assert.Equal(EvaluationStatus.Rejected, evaluation.Status);

        Assert.True(evaluation.Grade(AllGrades("DMB"), ["S", "S"], null, 4, 4, Now).IsSuccess);
        Assert.Equal(EvaluationStatus.Draft, evaluation.Status);
    }

    [Fact]
    public void Top_phase_promotes_at_once_when_the_management_approves()
    {
        var evaluation = NewEvaluation();
        evaluation.Grade(AllGrades("DMB"), ["S", "S"], null, 10, 10, Now);
        evaluation.Submit(Now);

        var promote = evaluation.Approve(Guid.NewGuid(), approverManages: true, null, Now);

        Assert.True(promote.Value);
        Assert.Equal((EvaluationStatus.Completed, false), (evaluation.Status, evaluation.PendingPromotion));
    }

    [Fact]
    public void Self_approval_of_the_top_phase_leaves_the_promotion_pending()
    {
        var evaluation = NewEvaluation();
        evaluation.Grade(AllGrades("DMB"), ["S", "S"], null, 10, 10, Now);
        evaluation.Submit(Now);

        Assert.False(evaluation.Approve(evaluation.EvaluatorId, approverManages: false, null, Now).Value);
        Assert.Equal((EvaluationStatus.Approved, true), (evaluation.Status, evaluation.PendingPromotion));

        Assert.True(evaluation.DecidePromotion(Now).IsSuccess);
        Assert.Equal(EvaluationStatus.Completed, evaluation.Status);
        Assert.Equal(EvaluationErrors.NoPendingPromotion, evaluation.DecidePromotion(Now).Error);
    }

    [Fact]
    public void Default_model_is_valid_and_a_broken_one_is_not()
    {
        Assert.True(EvaluationModel.Default.Validate().IsSuccess);
        var broken = EvaluationModel.Default with { Phases = [new PhaseThreshold(1, 10)] };
        Assert.Equal(EvaluationModel.Invalid, broken.Validate().Error);
    }

    [Fact]
    public void A_numeric_scale_from_0_to_10_is_valid_and_scores_by_points()
    {
        var model = EvaluationModel.Default with
        {
            CompetencyGrades = Enumerable.Range(0, 11).Select(n => new GradeOption($"N{n}", n.ToString(), n)).ToList()
        };
        Assert.True(model.Validate().IsSuccess);

        var evaluation = Evaluation.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null,
            Guid.NewGuid(), model, [(C1, "Respiração")], 0, 0, Now);
        Assert.True(evaluation.Grade(new Dictionary<Guid, string?> { [C1] = "N7" }, [null, null], null, 0, 0, Now).IsSuccess);
        Assert.Equal(7, evaluation.Competencies[0].Points);
        Assert.Equal(10 + 20 + 2 * 10, evaluation.MaxPoints); // top grade + top attendance band + two attitudes
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(11, true)]
    [InlineData(12, false)]
    public void A_scale_has_2_to_11_grades(int count, bool valid)
    {
        var model = EvaluationModel.Default with
        {
            CompetencyGrades = Enumerable.Range(1, count).Select(n => new GradeOption($"G{n}", $"Grau {n}", n)).ToList()
        };
        Assert.Equal(valid, model.Validate().IsSuccess);
    }

    [Fact]
    public void Repeated_labels_and_long_descriptions_are_rejected()
    {
        var repeated = EvaluationModel.Default with
        {
            CompetencyGrades = [new("A", "Bom", 1), new("B", "bom ", 2)]
        };
        var longDescription = EvaluationModel.Default with
        {
            CompetencyGrades = [new("A", "Ainda não", 0), new("B", "Domina", 1, new string('x', EvaluationModel.MaxDescription + 1))]
        };
        Assert.False(repeated.Validate().IsSuccess);
        Assert.False(longDescription.Validate().IsSuccess);
    }
}
