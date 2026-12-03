namespace AzuliaEvo.Core.Azulia;

// Reflexo das linhas do Supabase do Azulia. Os nomes das propriedades viram
// snake_case na serialização (ClienteSupabase.Json), então `EvoDns` ↔ `evo_dns`.

/// <summary>Uma linha de <c>school_evo_sync</c>.</summary>
public sealed record ConfigEscolaEvo
{
    public Guid SchoolId { get; init; }

    public string ApiBaseUrl { get; init; } = Evo.CredencialEvo.BaseUrlPadrao;

    public string? EvoDns { get; init; }

    public Guid? SecretId { get; init; }

    public string? ApiKeyLast4 { get; init; }

    public DateTimeOffset? ApiKeySetAt { get; init; }

    public long? EvoBranchId { get; init; }

    public string? EvoBranchName { get; init; }

    public bool? ConnectionOk { get; init; }

    public DateTimeOffset? ConnectionCheckedAt { get; init; }

    public int? ConnectionStudentsVisible { get; init; }

    public string ApiPlan { get; init; } = PlanosApi.Plus;

    public string AccessMode { get; init; } = ModosAcesso.Polling;

    public int PollingIntervalMinutes { get; init; } = 60;

    public TimeOnly PollingWindowStart { get; init; } = new(6, 0);

    public TimeOnly PollingWindowEnd { get; init; } = new(22, 0);

    /// <summary>Hora de parede, sem fuso. Ver a migration.</summary>
    public DateTime? LastEntriesReadUntil { get; init; }

    public DateTimeOffset? LastPolledAt { get; init; }

    public bool TurnstileActive { get; init; }

    public bool ReconciliationActive { get; init; }

    public bool AutoAttendanceActive { get; init; }

    public DateTimeOffset? PausedAt { get; init; }

    public string? PausedReason { get; init; }

    public Guid? PausedRunId { get; init; }

    public int DeactivationLimitPct { get; init; } = 20;

    public long[] ActivityGroupIds { get; init; } = [];

    public string[] ActivityGroupNames { get; init; } = [];

    public bool AgeFilterActive { get; init; }

    public int? AgeFilterMaxAge { get; init; }

    public DateTimeOffset? LastReconciliationAt { get; init; }

    public DateTimeOffset? LastFullSweepAt { get; init; }

    public int ApiCallsDay { get; init; }

    public DateOnly? ApiCallsDayDate { get; init; }

    public int ApiCallsMonth { get; init; }

    public DateOnly? ApiCallsMonthStart { get; init; }

    public int? ApiUsageHits { get; init; }

    public DateTimeOffset? ApiUsageCheckedAt { get; init; }

    /// <summary>Embutido pelo PostgREST nas consultas dos workers.</summary>
    public EscolaEmbutida? Schools { get; init; }

    public bool EstaPausada => PausedAt is not null;

    public bool TemCredencial => SecretId is not null && !string.IsNullOrWhiteSpace(EvoDns);
}

public sealed record EscolaEmbutida
{
    public string Name { get; init; } = string.Empty;

    public string IntegrationVendor { get; init; } = "none";

    public bool IsActive { get; init; }
}

/// <summary>Uma linha de <c>schools</c>, só o que a integração precisa.</summary>
public sealed record EscolaAzulia
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string IntegrationVendor { get; init; } = "none";

    public bool IsActive { get; init; }
}

public static class PlanosApi
{
    public const string Plus = "plus";
    public const string Pro = "pro";
}

public static class ModosAcesso
{
    public const string Polling = "polling";
    public const string Webhook = "webhook";
}

/// <summary>Uma linha de <c>evo_webhook_tokens</c>.</summary>
public sealed record TokenWebhook
{
    public Guid Id { get; init; }

    public Guid SchoolId { get; init; }

    public string TokenPrefix { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? RevokedAt { get; init; }

    public DateTimeOffset? GraceUntil { get; init; }

    public long? EvoWebhookId { get; init; }

    /// <summary>Vale agora: não revogado, ou revogado mas dentro da graça da rotação.</summary>
    public bool ValeEm(DateTimeOffset agora) =>
        RevokedAt is null && (GraceUntil is null || GraceUntil > agora);
}

/// <summary>Uma linha de <c>evo_webhook_events</c> (o log da tela).</summary>
public sealed record EventoEvo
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

    public Guid? TokenId { get; init; }

    public string? EntryKey { get; init; }
}

public static class StatusEvento
{
    public const string Processado = "processed";
    public const string Duplicado = "duplicate";
    public const string Ignorado = "ignored";
    public const string Erro = "error";
}

/// <summary>Uma linha de <c>evo_sync_runs</c>.</summary>
public sealed record RodadaEvo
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
}

public static class TiposRodada
{
    public const string Previa = "preview";
    public const string CargaInicial = "initial_load";
    public const string Reconciliacao = "reconciliation";
    public const string VarreduraCompleta = "full_sweep";
}

/// <summary>Um aluno do Azulia que já tem identificador externo.</summary>
public sealed record AlunoLocal(Guid Id, string ExternalId, string Nome, bool Ativo, bool? NivelAdulto);

/// <summary>As duas turmas de espera que a sincronização usa.</summary>
public sealed record TurmasDeEspera(Guid Retencao, Guid Inativos);

/// <summary>O aluno do Azulia que corresponde a uma pessoa da EVO, para a catraca.</summary>
public sealed record AlunoDaCatraca(Guid Id, string Nome, bool Ativo);
