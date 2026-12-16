using System.Text.Json;
using AzuliaWhiteLabel.Application.Certification;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Certification;

internal sealed class CertificationStore(DbSession session, ITenantContext tenant) : ICertificationStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<CertificationModule>> ModulesAsync(bool includeDrafts, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<ModuleRow>(new CommandDefinition("""
            select id, title, description, workload_minutes, pass_percent, order_index, lessons::text as lessons, quiz::text as quiz, is_published
            from certification_modules where tenant_id = @TenantId and (@IncludeDrafts or is_published) order by order_index, created_at;
            """, new { tenant.TenantId, IncludeDrafts = includeDrafts }, session.Transaction, cancellationToken: ct))).Select(Map).ToList();

    public async Task<CertificationModule?> GetAsync(Guid id, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<ModuleRow>(new CommandDefinition("""
            select id, title, description, workload_minutes, pass_percent, order_index, lessons::text as lessons, quiz::text as quiz, is_published
            from certification_modules where tenant_id = @TenantId and id = @Id;
            """, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct))) is { } row ? Map(row) : null;

    public async Task SaveAsync(Guid id, CertificationModuleInput input, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into certification_modules (id, tenant_id, title, description, workload_minutes, pass_percent, order_index, lessons, quiz,
                                               is_published, created_at, updated_at)
            values (@Id, @TenantId, @Title, @Description, @WorkloadMinutes, @PassPercent,
                    (select coalesce(max(order_index), 0) + 1 from certification_modules where tenant_id = @TenantId),
                    cast(@Lessons as jsonb), cast(@Quiz as jsonb), @IsPublished, @Now, @Now)
            on conflict (id) do update set title = excluded.title, description = excluded.description,
                workload_minutes = excluded.workload_minutes, pass_percent = excluded.pass_percent, lessons = excluded.lessons,
                quiz = excluded.quiz, is_published = excluded.is_published, updated_at = excluded.updated_at
            where certification_modules.tenant_id = @TenantId;
            """, new
            {
                Id = id, tenant.TenantId, input.Title, input.Description, input.WorkloadMinutes, input.PassPercent,
                Lessons = JsonSerializer.Serialize(input.Lessons, Json), Quiz = JsonSerializer.Serialize(input.Quiz, Json), input.IsPublished,
                Now = now
            }, session.Transaction, cancellationToken: ct));

    public async Task DeleteAsync(Guid id, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from certification_modules where tenant_id = @TenantId and id = @Id;", new { tenant.TenantId, Id = id },
            session.Transaction, cancellationToken: ct));

    public async Task MoveAsync(IReadOnlyList<Guid> order, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update certification_modules m set order_index = o.position
            from unnest(@Ids) with ordinality as o(id, position)
            where m.tenant_id = @TenantId and m.id = o.id;
            """, new { tenant.TenantId, Ids = order.ToArray() }, session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlySet<Guid>> PassedAsync(Guid userId, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<Guid>(new CommandDefinition(
            "select distinct module_id from certification_attempts where tenant_id = @TenantId and user_id = @UserId and passed;",
            new { tenant.TenantId, UserId = userId }, session.Transaction, cancellationToken: ct))).ToHashSet();

    public async Task<IReadOnlyDictionary<Guid, int>> BestScoresAsync(Guid userId, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<(Guid ModuleId, int Score)>(new CommandDefinition(
            "select module_id, max(score_percent) from certification_attempts where tenant_id = @TenantId and user_id = @UserId group by module_id;",
            new { tenant.TenantId, UserId = userId }, session.Transaction, cancellationToken: ct))).ToDictionary(r => r.ModuleId, r => r.Score);

    public async Task AddAttemptAsync(Guid moduleId, Guid userId, int score, bool passed, IReadOnlyList<int> answers, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into certification_attempts (id, tenant_id, module_id, user_id, score_percent, passed, answers, created_at)
            values (@Id, @TenantId, @ModuleId, @UserId, @Score, @Passed, cast(@Answers as jsonb), @Now);
            """, new
            {
                Id = Guid.CreateVersion7(), tenant.TenantId, ModuleId = moduleId, UserId = userId, Score = score, Passed = passed,
                Answers = JsonSerializer.Serialize(answers), Now = now
            }, session.Transaction, cancellationToken: ct));

    public async Task<CertificateRow?> CertificateAsync(Guid userId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<CertificateRow>(new CommandDefinition(
            "select id, code, workload_minutes, file_path, issued_at from certificates where tenant_id = @TenantId and user_id = @UserId;",
            new { tenant.TenantId, UserId = userId }, session.Transaction, cancellationToken: ct));

    public async Task AddCertificateAsync(Guid id, Guid userId, string code, string fullName, string cpf, int workload, string path,
        DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into certificates (id, tenant_id, user_id, code, full_name, cpf, workload_minutes, file_path, issued_at)
            values (@Id, @TenantId, @UserId, @Code, @FullName, @Cpf, @Workload, @Path, @Now);
            """, new { Id = id, tenant.TenantId, UserId = userId, Code = code, FullName = fullName, Cpf = cpf, Workload = workload, Path = path, Now = now },
            session.Transaction, cancellationToken: ct));

    public async Task<int> CertifiedCountAsync(CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<int>(new CommandDefinition(
            "select count(*)::int from certificates where tenant_id = @TenantId;", new { tenant.TenantId }, session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<Guid>> StaffAsync(CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<Guid>(new CommandDefinition(
            "select distinct user_id from school_members where tenant_id = @TenantId and role <> 'licensee';",
            new { tenant.TenantId }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<Guid>> TenantAdminsAsync(CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<Guid>(new CommandDefinition(
            "select user_id from tenant_members where tenant_id = @TenantId and role = 'admin';",
            new { tenant.TenantId }, session.Transaction, cancellationToken: ct))).ToList();

    private static CertificationModule Map(ModuleRow r) => new()
    {
        Id = r.Id, Title = r.Title, Description = r.Description, WorkloadMinutes = r.WorkloadMinutes, PassPercent = r.PassPercent,
        OrderIndex = r.OrderIndex, IsPublished = r.IsPublished,
        Lessons = JsonSerializer.Deserialize<List<CertificationLesson>>(r.Lessons, Json) ?? [],
        Quiz = JsonSerializer.Deserialize<List<CertificationQuestion>>(r.Quiz, Json) ?? []
    };

    private sealed record ModuleRow(Guid Id, string Title, string? Description, int WorkloadMinutes, int PassPercent, int OrderIndex,
        string Lessons, string Quiz, bool IsPublished);
}
