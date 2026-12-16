using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Documents;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Documents;

internal sealed class DocumentTemplateStore(DbSession session, ITenantContext tenant, TimeProvider clock) : IDocumentTemplateStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<DocumentTemplate?> GetAsync(DocumentKind kind, CancellationToken ct)
    {
        var json = await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<string?>(new CommandDefinition(
            "select settings::text from document_templates where tenant_id = @TenantId and kind = @Kind;",
            new { tenant.TenantId, Kind = DbEnum.Format(kind) }, session.Transaction, cancellationToken: ct));
        return json is null ? null : JsonSerializer.Deserialize<DocumentTemplate>(json, Json);
    }

    public async Task SaveAsync(DocumentKind kind, DocumentTemplate template, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into document_templates (tenant_id, kind, settings, updated_at) values (@TenantId, @Kind, cast(@Settings as jsonb), @Now)
            on conflict (tenant_id, kind) do update set settings = excluded.settings, updated_at = excluded.updated_at;
            """, new { tenant.TenantId, Kind = DbEnum.Format(kind), Settings = JsonSerializer.Serialize(template, Json), Now = clock.GetUtcNow() },
            session.Transaction, cancellationToken: ct));

    public async Task ResetAsync(DocumentKind kind, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from document_templates where tenant_id = @TenantId and kind = @Kind;",
            new { tenant.TenantId, Kind = DbEnum.Format(kind) }, session.Transaction, cancellationToken: ct));
}
