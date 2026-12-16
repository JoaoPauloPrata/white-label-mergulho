using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Evaluations;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Evaluations;
using AzuliaWhiteLabel.Infrastructure.Persistence.Classes;
using Dapper;
using Npgsql;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Evaluations;

internal static class EvaluationJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;

    public sealed record Scores(IReadOnlyList<CompetencyScore> Competencies, IReadOnlyList<AttitudeScore> Attitudes);
}

internal sealed class EvaluationModelRepository(DbSession session, ITenantContext tenant, TimeProvider clock)
    : IEvaluationModelRepository
{
    public async Task<EvaluationModel> GetAsync(CancellationToken ct)
    {
        var json = await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<string?>(new CommandDefinition(
            "select model::text from evaluation_models where tenant_id = @TenantId;", new { tenant.TenantId },
            session.Transaction, cancellationToken: ct));
        return json is null ? EvaluationModel.Default : EvaluationJson.Read<EvaluationModel>(json);
    }

    public async Task SaveAsync(EvaluationModel model, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into evaluation_models (tenant_id, model, updated_at) values (@TenantId, cast(@Model as jsonb), @Now)
            on conflict (tenant_id) do update set model = excluded.model, updated_at = excluded.updated_at;
            """, new { tenant.TenantId, Model = EvaluationJson.Write(model), Now = clock.GetUtcNow() }, session.Transaction,
            cancellationToken: ct));
}

internal sealed class EvaluationRepository(DbSession session, ITenantContext tenant) : IEvaluationRepository
{
    public async Task<Evaluation?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<Row>(new CommandDefinition("""
            select id, school_id, period_id, student_id, level_id, class_group_id, evaluator_id, status, scores::text as scores,
                   model::text as model, lessons, attended, attendance_points, total_points, max_points, percent, phase, notes,
                   reviewer_id, reviewer_notes, reviewed_at, pending_promotion, submitted_at, created_at, updated_at
            from evaluations where tenant_id = @TenantId and id = @Id;
            """, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));
        if (row is null) return null;

        var scores = EvaluationJson.Read<EvaluationJson.Scores>(row.Scores);
        return Evaluation.Restore(row.Id, tenant.TenantId, row.SchoolId, row.PeriodId, row.StudentId, row.LevelId,
            row.ClassGroupId, row.EvaluatorId, DbEnum.Parse<EvaluationStatus>(row.Status),
            EvaluationJson.Read<EvaluationModel>(row.Model), scores.Competencies, scores.Attitudes, row.Lessons, row.Attended,
            row.AttendancePoints, row.TotalPoints, row.MaxPoints, row.Percent, row.Phase, row.Notes, row.ReviewerId,
            row.ReviewerNotes, row.ReviewedAt, row.PendingPromotion, row.SubmittedAt, row.CreatedAt, row.UpdatedAt);
    }

    public async Task<Guid?> FindAsync(Guid periodId, Guid studentId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<Guid?>(new CommandDefinition(
            "select id from evaluations where tenant_id = @TenantId and period_id = @PeriodId and student_id = @StudentId;",
            new { tenant.TenantId, PeriodId = periodId, StudentId = studentId }, session.Transaction, cancellationToken: ct));

    public async Task<Result> AddAsync(Evaluation evaluation, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                savepoint evaluation_insert;
                insert into evaluations (id, tenant_id, school_id, period_id, student_id, level_id, class_group_id, evaluator_id,
                    status, scores, model, lessons, attended, attendance_points, total_points, max_points, percent, phase, notes,
                    reviewer_id, reviewer_notes, reviewed_at, pending_promotion, submitted_at, created_at, updated_at)
                values (@Id, @TenantId, @SchoolId, @PeriodId, @StudentId, @LevelId, @ClassGroupId, @EvaluatorId, @Status,
                    cast(@Scores as jsonb), cast(@Model as jsonb), @Lessons, @Attended, @AttendancePoints, @TotalPoints,
                    @MaxPoints, @Percent, @Phase, @Notes, @ReviewerId, @ReviewerNotes, @ReviewedAt, @PendingPromotion,
                    @SubmittedAt, @CreatedAt, @UpdatedAt);
                release savepoint evaluation_insert;
                """, Parameters(evaluation), session.Transaction, cancellationToken: ct));
            return Result.Success();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await connection.ExecuteAsync(new CommandDefinition("rollback to savepoint evaluation_insert;",
                transaction: session.Transaction, cancellationToken: ct));
            return Result.Failure(EvaluationErrors.AlreadyExists);
        }
    }

    public async Task UpdateAsync(Evaluation evaluation, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update evaluations
            set status = @Status, scores = cast(@Scores as jsonb), lessons = @Lessons, attended = @Attended,
                attendance_points = @AttendancePoints, total_points = @TotalPoints, max_points = @MaxPoints, percent = @Percent,
                phase = @Phase, notes = @Notes, reviewer_id = @ReviewerId, reviewer_notes = @ReviewerNotes,
                reviewed_at = @ReviewedAt, pending_promotion = @PendingPromotion, submitted_at = @SubmittedAt,
                updated_at = @UpdatedAt
            where tenant_id = @TenantId and id = @Id;
            """, Parameters(evaluation), session.Transaction, cancellationToken: ct));

    private static object Parameters(Evaluation e) => new
    {
        e.Id, e.TenantId, e.SchoolId, e.PeriodId, e.StudentId, e.LevelId, e.ClassGroupId, e.EvaluatorId,
        Status = DbEnum.Format(e.Status), Scores = EvaluationJson.Write(new EvaluationJson.Scores(e.Competencies, e.Attitudes)),
        Model = EvaluationJson.Write(e.Model), e.Lessons, e.Attended, e.AttendancePoints, e.TotalPoints, e.MaxPoints, e.Percent,
        Phase = (short)e.Phase, e.Notes, e.ReviewerId, e.ReviewerNotes, e.ReviewedAt, e.PendingPromotion, e.SubmittedAt,
        e.CreatedAt, e.UpdatedAt
    };

    private sealed class Row
    {
        public Guid Id { get; init; }
        public Guid SchoolId { get; init; }
        public Guid PeriodId { get; init; }
        public Guid StudentId { get; init; }
        public Guid? LevelId { get; init; }
        public Guid? ClassGroupId { get; init; }
        public Guid EvaluatorId { get; init; }
        public string Status { get; init; } = null!;
        public string Scores { get; init; } = null!;
        public string Model { get; init; } = null!;
        public int Lessons { get; init; }
        public int Attended { get; init; }
        public int AttendancePoints { get; init; }
        public int TotalPoints { get; init; }
        public int MaxPoints { get; init; }
        public int Percent { get; init; }
        public short Phase { get; init; }
        public string? Notes { get; init; }
        public Guid? ReviewerId { get; init; }
        public string? ReviewerNotes { get; init; }
        public DateTimeOffset? ReviewedAt { get; init; }
        public bool PendingPromotion { get; init; }
        public DateTimeOffset? SubmittedAt { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
    }
}

internal sealed class LevelHistoryRepository(DbSession session, ITenantContext tenant) : ILevelHistoryRepository
{
    public async Task AddAsync(Guid studentId, Guid? fromLevelId, Guid? toLevelId, Guid? evaluationId, Guid changedBy,
        DateTimeOffset at, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into student_level_history (id, tenant_id, student_id, from_level_id, to_level_id, evaluation_id, changed_by, changed_at)
            values (@Id, @TenantId, @StudentId, @From, @To, @EvaluationId, @ChangedBy, @At);
            """, new
            {
                Id = Guid.CreateVersion7(), tenant.TenantId, StudentId = studentId, From = fromLevelId, To = toLevelId,
                EvaluationId = evaluationId, ChangedBy = changedBy, At = at
            }, session.Transaction, cancellationToken: ct));
}

internal sealed class EvaluationQueries(DbSession session, ITenantContext tenant, ISchoolScope scope, ICurrentUser user)
    : IEvaluationQueries
{
    public async Task<(int Lessons, int Attended)> AttendanceAsync(Guid studentId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var row = await (await session.GetConnectionAsync(ct)).QuerySingleAsync<(int, int)>(new CommandDefinition("""
            select count(*)::int, count(*) filter (where a.status = 'present')::int
            from attendances a join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id
            where a.tenant_id = @TenantId and a.student_id = @StudentId and cs.session_date between @From and @To;
            """, new { tenant.TenantId, StudentId = studentId, From = from, To = to }, session.Transaction, cancellationToken: ct));
        return row;
    }

    public async Task<IReadOnlyList<EvaluationListItemDto>> ListAsync(Guid periodId, EvaluationFilter filter, CancellationToken ct)
    {
        // Active students of visible regular classes, each with the evaluation of the period (or none).
        var sql = $"""
            select distinct on (st.id)
                   st.id as student_id, st.full_name as student_name, l.name as level_name, cg.name as class_name,
                   ev.id as evaluation_id, coalesce(ev.status, 'not_evaluated') as status, ev.percent, ev.phase,
                   coalesce(ev.pending_promotion, false) as pending_promotion, ev.evaluator_id, p.full_name as evaluator_name,
                   ev.updated_at
            from students st
            join enrollments e on e.tenant_id = st.tenant_id and e.student_id = st.id and e.status = 'active'
            join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id and cg.holding_kind is null
            left join levels l on l.tenant_id = st.tenant_id and l.id = st.level_id
            left join evaluations ev on ev.tenant_id = st.tenant_id and ev.student_id = st.id and ev.period_id = @PeriodId
            left join profiles p on p.user_id = ev.evaluator_id
            where st.tenant_id = @TenantId and st.school_id = @SchoolId and st.is_active and {ClassScopeSql.VisibleClass}
              and (cast(@ClassGroupId as uuid) is null or cg.id = @ClassGroupId)
              and (cast(@Search as text) is null or st.full_name ilike '%' || @Search || '%')
            order by st.id, cg.name;
            """;
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.AddDynamicParams(new
        {
            PeriodId = periodId, filter.ClassGroupId,
            Search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim()
        });
        var rows = await (await session.GetConnectionAsync(ct)).QueryAsync<ListRow>(new CommandDefinition(
            sql, parameters, session.Transaction, cancellationToken: ct));

        return rows
            .Select(r => new EvaluationListItemDto(r.StudentId, r.StudentName, r.LevelName, r.ClassName, r.EvaluationId,
                DbEnum.Camel(r.Status), r.Percent, r.Phase, r.PendingPromotion, r.EvaluatorId, r.EvaluatorName, r.UpdatedAt))
            .Where(r => filter.Status is null || r.Status == filter.Status)
            .OrderBy(r => r.StudentName, StringComparer.CurrentCulture)
            .ToList();
    }

    public async Task<EvaluationDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var evaluation = await new EvaluationRepository(session, tenant).GetAsync(id, ct);
        if (evaluation is null) return null;

        var names = await (await session.GetConnectionAsync(ct)).QuerySingleAsync<Names>(new CommandDefinition("""
            select st.full_name as student_name, l.name as level_name, pe.name as period_name,
                   (select full_name from profiles where user_id = @EvaluatorId) as evaluator_name,
                   (select full_name from profiles where user_id = @ReviewerId) as reviewer_name
            from students st
            join evaluation_periods pe on pe.tenant_id = st.tenant_id and pe.id = @PeriodId
            left join levels l on l.tenant_id = st.tenant_id and l.id = @LevelId
            where st.tenant_id = @TenantId and st.id = @StudentId;
            """, new
            {
                tenant.TenantId, evaluation.StudentId, evaluation.PeriodId, evaluation.LevelId, evaluation.EvaluatorId,
                evaluation.ReviewerId
            }, session.Transaction, cancellationToken: ct));

        var e = evaluation;
        return new EvaluationDto(e.Id, e.StudentId, names.StudentName, names.LevelName, e.PeriodId, names.PeriodName, e.EvaluatorId,
            names.EvaluatorName, DbEnum.Camel(DbEnum.Format(e.Status)), e.Model, e.Competencies, e.Attitudes, e.Lessons, e.Attended,
            e.AttendancePoints, e.TotalPoints, e.MaxPoints, e.Percent, e.Phase, e.Model.TopPhase, e.Notes, names.ReviewerName,
            e.ReviewerNotes, e.ReviewedAt, e.PendingPromotion, e.UpdatedAt);
    }

    public async Task<IReadOnlyList<EvaluationSummaryDto>> ForStudentAsync(Guid studentId, CancellationToken ct)
    {
        var rows = await (await session.GetConnectionAsync(ct)).QueryAsync<EvaluationSummaryDto>(new CommandDefinition("""
            select ev.id, pe.name as period_name, l.name as level_name, ev.status, ev.percent, ev.phase::int as phase, ev.updated_at
            from evaluations ev
            join evaluation_periods pe on pe.tenant_id = ev.tenant_id and pe.id = ev.period_id
            left join levels l on l.tenant_id = ev.tenant_id and l.id = ev.level_id
            where ev.tenant_id = @TenantId and ev.student_id = @StudentId
            order by pe.start_date desc;
            """, new { tenant.TenantId, StudentId = studentId }, session.Transaction, cancellationToken: ct));
        return rows.Select(r => r with { Status = DbEnum.Camel(r.Status) }).ToList();
    }

    private sealed class ListRow
    {
        public Guid StudentId { get; init; }
        public string StudentName { get; init; } = null!;
        public string? LevelName { get; init; }
        public string? ClassName { get; init; }
        public Guid? EvaluationId { get; init; }
        public string Status { get; init; } = null!;
        public int? Percent { get; init; }
        public short? Phase { get; init; }
        public bool PendingPromotion { get; init; }
        public Guid? EvaluatorId { get; init; }
        public string? EvaluatorName { get; init; }
        public DateTimeOffset? UpdatedAt { get; init; }
    }

    private sealed record Names(string StudentName, string? LevelName, string PeriodName, string? EvaluatorName, string? ReviewerName);
}
