using System.Text.Json;
using AzuliaEvo.Core.Azulia;

namespace AzuliaEvo.Core.Tecnofit;

// Reflexo das linhas do Supabase do Azulia. Os nomes das propriedades viram
// snake_case na serialização (ClienteSupabase.Json), então `TecnofitCompanyId` ↔
// `tecnofit_company_id`. Migration: 20261102000000_tecnofit_integracao_por_academia.sql.

/// <summary>Uma linha de <c>school_tecnofit_sync</c>.</summary>
public sealed record ConfigEscolaTecnofit
{
    public Guid SchoolId { get; init; }

    public string ApiBaseUrl { get; init; } = CredencialTecnofit.BaseUrlPadrao;

    public Guid? SecretId { get; init; }

    public string? ApiKeyLast4 { get; init; }

    public DateTimeOffset? ApiKeySetAt { get; init; }

    /// <summary>Unidade (header <c>X-Company-Id</c>). Nulo = chave de unidade única.</summary>
    public long? TecnofitCompanyId { get; init; }

    public string? TecnofitCompanyName { get; init; }

    public bool? ConnectionOk { get; init; }

    public DateTimeOffset? ConnectionCheckedAt { get; init; }

    public int? ConnectionStudentsVisible { get; init; }

    public int PollingIntervalMinutes { get; init; } = 15;

    public TimeOnly PollingWindowStart { get; init; } = new(6, 0);

    public TimeOnly PollingWindowEnd { get; init; } = new(22, 0);

    /// <summary>Hora de parede, sem fuso. Ver a migration.</summary>
    public DateTime? LastAttendancesReadUntil { get; init; }

    public DateTimeOffset? LastPolledAt { get; init; }

    public bool TurnstileActive { get; init; }

    public bool ReconciliationActive { get; init; }

    public bool AutoAttendanceActive { get; init; }

    public DateTimeOffset? PausedAt { get; init; }

    public string? PausedReason { get; init; }

    public Guid? PausedRunId { get; init; }

    public int DeactivationLimitPct { get; init; } = 20;

    public long[] ModalityIds { get; init; } = [];

    public string[] ModalityNames { get; init; } = [];

    public bool AgeFilterActive { get; init; }

    public int? AgeFilterMaxAge { get; init; }

    public DateTimeOffset? LastReconciliationAt { get; init; }

    public DateTimeOffset? LastFullSweepAt { get; init; }

    /// <summary>Embutido pelo PostgREST nas consultas dos workers.</summary>
    public EscolaEmbutida? Schools { get; init; }

    public bool EstaPausada => PausedAt is not null;

    public bool TemCredencial => SecretId is not null;
}

/// <summary>A chave e o segredo, como saem do cofre.</summary>
public sealed record ParDeChaves(string ApiKey, string ApiSecret)
{
    /// <summary>Nunca imprime o par — nem em log, nem em exceção.</summary>
    public override string ToString() => "ParDeChaves { … }";
}

/// <summary>Uma linha de <c>tecnofit_turnstile_events</c> (o log da tela).</summary>
public sealed record EventoTecnofit
{
    public Guid Id { get; init; }

    public Guid SchoolId { get; init; }

    public DateTimeOffset ReceivedAt { get; init; }

    public string Origin { get; init; } = "polling";

    public string EventType { get; init; } = string.Empty;

    public string? ExternalId { get; init; }

    public string? StudentName { get; init; }

    public Guid? StudentId { get; init; }

    public string Status { get; init; } = StatusEvento.Ignorado;

    public string? Detail { get; init; }

    public string? EntryKey { get; init; }
}

/// <summary>Uma linha de <c>tecnofit_sync_runs</c>.</summary>
public sealed record RodadaTecnofit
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
