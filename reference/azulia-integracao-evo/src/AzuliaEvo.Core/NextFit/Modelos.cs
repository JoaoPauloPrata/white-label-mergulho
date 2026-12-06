using System.Text.Json;
using AzuliaEvo.Core.Azulia;

namespace AzuliaEvo.Core.NextFit;

// Reflexo das linhas do Supabase do Azulia. Os nomes das propriedades viram
// snake_case na serialização (ClienteSupabase.Json), então `ContractBaseIds` ↔
// `contract_base_ids`. Migration: 20261202000000_nextfit_integracao_por_academia.sql.

/// <summary>Uma linha de <c>school_nextfit_sync</c>.</summary>
public sealed record ConfigEscolaNextFit
{
    public Guid SchoolId { get; init; }

    public string ApiBaseUrl { get; init; } = CredencialNextFit.BaseUrlPadrao;

    public Guid? SecretId { get; init; }

    public string? ApiKeyLast4 { get; init; }

    public DateTimeOffset? ApiKeySetAt { get; init; }

    public bool? ConnectionOk { get; init; }

    public DateTimeOffset? ConnectionCheckedAt { get; init; }

    public int? ConnectionStudentsVisible { get; init; }

    public bool ReconciliationActive { get; init; }

    public DateTimeOffset? PausedAt { get; init; }

    public string? PausedReason { get; init; }

    public Guid? PausedRunId { get; init; }

    public int DeactivationLimitPct { get; init; } = 20;

    /// <summary>Os planos (<c>ContratoBase</c>) marcados como natação.</summary>
    public long[] ContractBaseIds { get; init; } = [];

    public string[] ContractBaseNames { get; init; } = [];

    public bool AgeFilterActive { get; init; }

    public int? AgeFilterMaxAge { get; init; }

    public DateTimeOffset? LastReconciliationAt { get; init; }

    public DateTimeOffset? LastFullSweepAt { get; init; }

    /// <summary>Embutido pelo PostgREST nas consultas do worker.</summary>
    public EscolaEmbutida? Schools { get; init; }

    public bool EstaPausada => PausedAt is not null;

    public bool TemCredencial => SecretId is not null;
}

/// <summary>Uma linha de <c>nextfit_sync_runs</c>.</summary>
public sealed record RodadaNextFit
{
    public Guid Id { get; init; }

    public Guid SchoolId { get; init; }

    public string Kind { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? FinishedAt { get; init; }

    public int ListedCount { get; init; }

    public int CreatedCount { get; init; }

    public int DeactivatedCount { get; init; }

    public int UnchangedCount { get; init; }

    public int IgnoredCount { get; init; }

    public bool Applied { get; init; }

    public string? Message { get; init; }

    public int ApiCalls { get; init; }

    /// <summary>Só vem na consulta de UMA rodada (é o que a prévia desenha).</summary>
    public JsonElement? Plan { get; init; }
}
