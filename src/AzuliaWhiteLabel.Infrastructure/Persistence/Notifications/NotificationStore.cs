using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Notifications;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Notifications;

internal sealed class NotificationStore(DbSession session, ITenantContext tenant) : INotificationStore, INotificationRecipients
{
    public async Task AddAsync(Guid? schoolId, IReadOnlyCollection<Guid> recipients, string type,
        IReadOnlyDictionary<string, string> data, string? dedupKey, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into notifications (id, tenant_id, school_id, user_id, type, data, dedup_key, created_at)
            values (@Id, @TenantId, @SchoolId, @UserId, @Type, cast(@Data as jsonb), @DedupKey, @Now)
            on conflict do nothing;
            """, recipients.Select(r => new
            {
                Id = Guid.CreateVersion7(), tenant.TenantId, SchoolId = schoolId, UserId = r, Type = type,
                Data = JsonSerializer.Serialize(data), DedupKey = dedupKey, Now = now
            }), session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<NotificationDto>> ListAsync(Guid userId, bool unreadOnly, int limit, CancellationToken ct)
    {
        var rows = await (await session.GetConnectionAsync(ct)).QueryAsync<Row>(new CommandDefinition("""
            select id, type, data::text as data, read_at is not null as is_read, created_at, school_id
            from notifications
            where tenant_id = @TenantId and user_id = @UserId and (not @UnreadOnly or read_at is null)
            order by created_at desc limit @Limit;
            """, new { tenant.TenantId, UserId = userId, UnreadOnly = unreadOnly, Limit = limit }, session.Transaction,
            cancellationToken: ct));
        return rows.Select(r => new NotificationDto(r.Id, r.Type,
            JsonSerializer.Deserialize<Dictionary<string, string>>(r.Data)!, r.IsRead, r.CreatedAt, r.SchoolId)).ToList();
    }

    public async Task<int> UnreadCountAsync(Guid userId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<int>(new CommandDefinition(
            "select count(*)::int from notifications where tenant_id = @TenantId and user_id = @UserId and read_at is null;",
            new { tenant.TenantId, UserId = userId }, session.Transaction, cancellationToken: ct));

    // Filtered by the user too: nobody marks somebody else's notification.
    public async Task<bool> MarkReadAsync(Guid userId, Guid id, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update notifications set read_at = coalesce(read_at, @Now)
            where tenant_id = @TenantId and user_id = @UserId and id = @Id;
            """, new { tenant.TenantId, UserId = userId, Id = id, Now = now }, session.Transaction, cancellationToken: ct)) > 0;

    public async Task MarkAllReadAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "update notifications set read_at = @Now where tenant_id = @TenantId and user_id = @UserId and read_at is null;",
            new { tenant.TenantId, UserId = userId, Now = now }, session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<Guid>> ManagementAsync(Guid schoolId, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<Guid>(new CommandDefinition("""
            select user_id from school_members
            where tenant_id = @TenantId and school_id = @SchoolId and is_active and role in ('manager', 'coordinator');
            """, new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct))).ToList();

    private sealed record Row(Guid Id, string Type, string Data, bool IsRead, DateTimeOffset CreatedAt, Guid? SchoolId);
}
