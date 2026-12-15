using System.Text.Json;
using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Notifications;
using Mediator;

namespace AzuliaWhiteLabel.Application.Notifications;

/// <summary>Storage of notifications of the request tenant.</summary>
public interface INotificationStore
{
    /// <summary>Inserts one per recipient; with a dedup key, an existing (tenant, user, key) is skipped.</summary>
    Task AddAsync(Guid? schoolId, IReadOnlyCollection<Guid> recipients, string type, IReadOnlyDictionary<string, string> data,
        string? dedupKey, DateTimeOffset now, CancellationToken ct);

    Task<IReadOnlyList<NotificationDto>> ListAsync(Guid userId, bool unreadOnly, int limit, CancellationToken ct);
    Task<int> UnreadCountAsync(Guid userId, CancellationToken ct);
    Task<bool> MarkReadAsync(Guid userId, Guid id, DateTimeOffset now, CancellationToken ct);
    Task MarkAllReadAsync(Guid userId, DateTimeOffset now, CancellationToken ct);
}

/// <summary>Who receives school-wide notifications.</summary>
public interface INotificationRecipients
{
    /// <summary>Active managers and coordinators of the school (and none of the admins, who read the dashboards).</summary>
    Task<IReadOnlyList<Guid>> ManagementAsync(Guid schoolId, CancellationToken ct);
}

/// <param name="Type">camelCase <see cref="NotificationType"/>.</param>
/// <param name="Data">Values for the text of the type (names, ids for links).</param>
public sealed record NotificationDto(Guid Id, string Type, IReadOnlyDictionary<string, string> Data, bool IsRead,
    DateTimeOffset CreatedAt, Guid? SchoolId);

/// <summary>
/// Creates notifications from domain events, honoring the notification preferences of the school (task 030). The
/// author of an action never notifies itself.
/// </summary>
public interface INotifier
{
    Task NotifyAsync(Guid? schoolId, IEnumerable<Guid> recipients, NotificationType type,
        IReadOnlyDictionary<string, string> data, string? dedupKey = null, CancellationToken ct = default);
}

internal sealed class Notifier(
    INotificationStore store, ISchoolSettingsRepository settings, ICurrentUser user, TimeProvider clock) : INotifier
{
    public async Task NotifyAsync(Guid? schoolId, IEnumerable<Guid> recipients, NotificationType type,
        IReadOnlyDictionary<string, string> data, string? dedupKey = null, CancellationToken ct = default)
    {
        var key = Name(type);
        if (schoolId is { } school && !(await settings.GetAsync(school, ct)).IsNotificationEnabled(key)) return;

        var author = user.IsAuthenticated ? user.UserId : (Guid?)null;
        var targets = recipients.Where(r => r != author).Distinct().ToList();
        if (targets.Count == 0) return;

        await store.AddAsync(schoolId, targets, key, data, dedupKey, clock.GetUtcNow(), ct);
    }

    public static string Name(NotificationType type) => JsonNamingPolicy.CamelCase.ConvertName(type.ToString());
}

public sealed record ListNotificationsQuery(bool UnreadOnly, int Limit) : IQuery<Result<IReadOnlyList<NotificationDto>>>;
public sealed record GetUnreadCountQuery : IQuery<Result<int>>;
public sealed record MarkNotificationReadCommand(Guid Id) : ICommand<Result>;
public sealed record MarkAllNotificationsReadCommand : ICommand<Result>;

/// <summary>Types of the catalog, for the preferences screen.</summary>
public sealed record ListNotificationTypesQuery : IQuery<Result<IReadOnlyList<string>>>;

public static class NotificationErrors
{
    public static readonly Error NotFound = Error.NotFound("Notification.NotFound");
}

internal sealed class ListNotificationsHandler(INotificationStore store, ICurrentUser user)
    : IQueryHandler<ListNotificationsQuery, Result<IReadOnlyList<NotificationDto>>>
{
    public async ValueTask<Result<IReadOnlyList<NotificationDto>>> Handle(ListNotificationsQuery query, CancellationToken ct)
        => Result.Success(await store.ListAsync(user.UserId, query.UnreadOnly, Math.Clamp(query.Limit, 1, 100), ct));
}

internal sealed class GetUnreadCountHandler(INotificationStore store, ICurrentUser user) : IQueryHandler<GetUnreadCountQuery, Result<int>>
{
    public async ValueTask<Result<int>> Handle(GetUnreadCountQuery query, CancellationToken ct)
        => Result.Success(await store.UnreadCountAsync(user.UserId, ct));
}

internal sealed class MarkNotificationReadHandler(INotificationStore store, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<MarkNotificationReadCommand, Result>
{
    public async ValueTask<Result> Handle(MarkNotificationReadCommand command, CancellationToken ct)
        => await store.MarkReadAsync(user.UserId, command.Id, clock.GetUtcNow(), ct)
            ? Result.Success()
            : Result.Failure(NotificationErrors.NotFound);
}

internal sealed class MarkAllNotificationsReadHandler(INotificationStore store, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<MarkAllNotificationsReadCommand, Result>
{
    public async ValueTask<Result> Handle(MarkAllNotificationsReadCommand command, CancellationToken ct)
    {
        await store.MarkAllReadAsync(user.UserId, clock.GetUtcNow(), ct);
        return Result.Success();
    }
}

internal sealed class ListNotificationTypesHandler : IQueryHandler<ListNotificationTypesQuery, Result<IReadOnlyList<string>>>
{
    public ValueTask<Result<IReadOnlyList<string>>> Handle(ListNotificationTypesQuery query, CancellationToken ct)
        => ValueTask.FromResult(Result.Success<IReadOnlyList<string>>(
            Enum.GetValues<NotificationType>().Select(Notifier.Name).ToList()));
}
