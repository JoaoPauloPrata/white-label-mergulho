using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Certification;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Certification track (082-084). The staff reads its own track; ManageLibrary edits the modules.</summary>
internal sealed class CertificationEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/certification").WithTags("Certification");

        group.MapGet("/me", async (ISender s, CancellationToken ct) =>
            (await s.Send(new GetMyTrackQuery(), ct)).ToHttpResult()).RequireSchool(Permission.ViewCertification);
        group.MapPost("/modules/{id:guid}/attempts", async (Guid id, AnswersBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new SubmitQuizCommand(id, b.Answers), ct)).ToHttpResult()).RequireSchool(Permission.ViewCertification);
        group.MapPost("/certificate", async (ISender s, CancellationToken ct) =>
            (await s.Send(new IssueCertificateCommand(), ct)) is var link && link.IsSuccess
                ? Results.Ok(new { url = link.Value })
                : new ErrorHttpResult(link.Error)).RequireSchool(Permission.ViewCertification);

        group.MapGet("/modules", async (ISender s, CancellationToken ct) =>
            (await s.Send(new ListCertificationModulesQuery(), ct)).ToHttpResult()).RequireSchool(Permission.ManageLibrary);
        group.MapPost("/modules", async (CertificationModuleInput b, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveCertificationModuleCommand(null, b), ct)).ToCreatedResult(id => $"/api/certification/modules/{id}"))
            .RequireSchool(Permission.ManageLibrary);
        group.MapPut("/modules/{id:guid}", async (Guid id, CertificationModuleInput b, ISender s, CancellationToken ct) =>
            ((AzuliaWhiteLabel.Domain.Common.Result)await s.Send(new SaveCertificationModuleCommand(id, b), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageLibrary);
        group.MapDelete("/modules/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new DeleteCertificationModuleCommand(id), ct)).ToHttpResult()).RequireSchool(Permission.ManageLibrary);
        group.MapPut("/modules/order", async (OrderBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new ReorderCertificationModulesCommand(b.Order), ct)).ToHttpResult()).RequireSchool(Permission.ManageLibrary);
    }

    private sealed record AnswersBody(IReadOnlyList<int> Answers);
    private sealed record OrderBody(IReadOnlyList<Guid> Order);
}
