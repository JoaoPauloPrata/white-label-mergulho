using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Notifications;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Own notifications (task 110). There is deliberately no endpoint to create one (guide 06 R3).</summary>
internal sealed class NotificationEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/notifications").WithTags("Notifications").RequireMember();
        group.MapGet("/", async (bool? unreadOnly, int? limit, ISender s, CancellationToken ct) =>
            (await s.Send(new ListNotificationsQuery(unreadOnly ?? false, limit ?? 20), ct)).ToHttpResult());
        group.MapGet("/unread-count", async (ISender s, CancellationToken ct) =>
            (await s.Send(new GetUnreadCountQuery(), ct)).ToHttpResult());
        group.MapPost("/{id:guid}/read", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new MarkNotificationReadCommand(id), ct)).ToHttpResult());
        group.MapPost("/read-all", async (ISender s, CancellationToken ct) =>
            (await s.Send(new MarkAllNotificationsReadCommand(), ct)).ToHttpResult());
        group.MapGet("/types", async (ISender s, CancellationToken ct) =>
            (await s.Send(new ListNotificationTypesQuery(), ct)).ToHttpResult());
    }
}
