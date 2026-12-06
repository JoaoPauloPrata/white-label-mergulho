using System.Text.Json;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Tests;

/// <summary>
/// O banco do Azulia em memória. Registra cada escrita, para os testes afirmarem o
/// que foi — e principalmente o que NÃO foi — escrito.
/// </summary>
internal sealed class BancoFalso : IRepositorioEvo, IRepositorioAlunos
{
    public ConfigEscolaEvo? Config { get; set; }

    public EscolaAzulia Escola { get; set; } = new() { Name = "Escola Teste", IntegrationVendor = "evo", IsActive = true };

    public List<AlunoLocal> Alunos { get; } = [];

    public Dictionary<long, Guid> Mapa { get; } = [];

    public TurmasDeEspera? Turmas { get; set; } = new(Guid.NewGuid(), Guid.NewGuid());

    public List<AlunoACriar> Criados { get; } = [];

    public List<Guid> Desativados { get; } = [];

    public List<(long IdMember, Guid StudentId)> Vinculos { get; } = [];

    public List<EventoEvo> Eventos { get; } = [];

    public List<Dictionary<string, object?>> AtualizacoesConfig { get; } = [];

    public List<(Guid Id, string Tipo)> RodadasAbertas { get; } = [];

    public Dictionary<Guid, IReadOnlyDictionary<string, object?>> RodadasFechadas { get; } = [];

    public List<(Guid StudentId, DateOnly Data, TimeOnly Hora)> Presencas { get; } = [];

    public string SituacaoPresenca { get; set; } = "registrada";

    public List<string> Pausas { get; } = [];

    public int Chegadas { get; private set; }

    public Dictionary<long, AlunoDaCatraca> AlunosDaCatraca { get; } = [];

    // ── IRepositorioEvo ───────────────────────────────────────────────────────

    public Task<Resultado<ConfigEscolaEvo?>> ObterConfigAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<ConfigEscolaEvo?>.Sucesso(Config));

    public Task<Resultado<Nada>> AtualizarConfigAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        AtualizacoesConfig.Add(new Dictionary<string, object?>(campos));
        if (Config is not null && campos.TryGetValue("paused_reason", out var motivo))
        {
            Config = Config with { PausedAt = DateTimeOffset.UtcNow, PausedReason = (string?)motivo };
        }

        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<Nada>> GravarCredencialAsync(Guid schoolId, string dns, long? branchId, string? branchName, string secret, CancellationToken ct) =>
        Task.FromResult(Resultado.Ok());

    public Task<Resultado<string>> ObterSecretAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<string>.Sucesso("segredo-de-teste"));

    public Task<Resultado<Nada>> ReservarRequisicoesAsync(Guid schoolId, int quantidade, int? limiteDia, int? limiteMes, CancellationToken ct) =>
        Task.FromResult(Resultado.Ok());

    public Task<Resultado<List<TokenWebhook>>> ListarTokensVivosAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<List<TokenWebhook>>.Sucesso([]));

    public Task<Resultado<TokenWebhook>> InserirTokenAsync(Guid schoolId, string sha256, string prefixo, Guid? criadoPor, CancellationToken ct) =>
        Task.FromResult(Resultado<TokenWebhook>.Sucesso(new TokenWebhook { Id = Guid.NewGuid(), SchoolId = schoolId, TokenPrefix = prefixo }));

    public List<(string? Filtro, Dictionary<string, object?> Campos)> AtualizacoesTokens { get; } = [];

    public Task<Resultado<Nada>> AtualizarTokensVivosAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct, string? filtro = null)
    {
        AtualizacoesTokens.Add((filtro, new Dictionary<string, object?>(campos)));
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<Nada>> AtualizarTokenAsync(Guid tokenId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct) =>
        Task.FromResult(Resultado.Ok());

    public Dictionary<string, TokenWebhook> Tokens { get; } = [];

    public Task<Resultado<TokenWebhook?>> ResolverTokenAsync(string sha256, CancellationToken ct) =>
        Task.FromResult(Resultado<TokenWebhook?>.Sucesso(Tokens.GetValueOrDefault(sha256)));

    public Task<Resultado<bool>> RegistrarEventoAsync(EventoEvo evento, JsonElement? corpo, CancellationToken ct)
    {
        if (evento.EntryKey is { } k && Eventos.Any(e => e.EntryKey == k && e.SchoolId == evento.SchoolId))
        {
            return Task.FromResult(Resultado<bool>.Sucesso(false));
        }

        Eventos.Add(evento);
        return Task.FromResult(Resultado<bool>.Sucesso(true));
    }

    public Task<Resultado<bool>> PassagemJaRegistradaAsync(Guid schoolId, string chave, CancellationToken ct) =>
        Task.FromResult(Resultado<bool>.Sucesso(Eventos.Any(e => e.EntryKey == chave && e.SchoolId == schoolId)));

    public Task<Resultado<List<EventoEvo>>> ListarEventosAsync(Guid schoolId, int limite, CancellationToken ct) =>
        Task.FromResult(Resultado<List<EventoEvo>>.Sucesso(Eventos.Take(limite).ToList()));

    public Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        RodadasAbertas.Add((id, tipo));
        return Task.FromResult(Resultado<Guid>.Sucesso(id));
    }

    public Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        RodadasFechadas[rodadaId] = campos;
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<List<RodadaEvo>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct) =>
        Task.FromResult(Resultado<List<RodadaEvo>>.Sucesso([]));

    public Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<Dictionary<long, Guid>>.Sucesso(new Dictionary<long, Guid>(Mapa)));

    public Task<Resultado<Nada>> GravarVinculoAsync(Guid schoolId, long idMember, Guid studentId, long? idMemberMembership, CancellationToken ct)
    {
        Vinculos.Add((idMember, studentId));
        Mapa[idMember] = studentId;
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<List<ConfigEscolaEvo>>> ListarParaReconciliacaoAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<List<ConfigEscolaEvo>>.Sucesso(Config is null ? [] : [Config]));

    public Task<Resultado<List<ConfigEscolaEvo>>> ListarParaPollingAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<List<ConfigEscolaEvo>>.Sucesso(Config is null ? [] : [Config]));

    // ── IRepositorioAlunos ────────────────────────────────────────────────────

    public Task<Resultado<EscolaAzulia?>> ObterEscolaAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<EscolaAzulia?>.Sucesso(Escola with { Id = schoolId }));

    public bool Admin { get; set; } = true;

    public Task<Resultado<bool>> EhAdminAzuliaAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult(Resultado<bool>.Sucesso(Admin));

    public Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<List<AlunoLocal>>.Sucesso(Alunos.ToList()));

    public Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<int>.Sucesso(Alunos.Count(a => a.Ativo)));

    public Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Turmas is { } t ? Resultado<TurmasDeEspera>.Sucesso(t) : Resultado<TurmasDeEspera>.Falha("esperava 1 turma \"de espera\" infantil nesta escola, achou 0"));

    public Task<Resultado<Guid>> CriarAlunoAsync(Guid schoolId, AlunoACriar novo, Guid turmaRetencao, CancellationToken ct)
    {
        Criados.Add(novo);
        return Task.FromResult(Resultado<Guid>.Sucesso(Guid.NewGuid()));
    }

    public Task<Resultado<Nada>> DesativarAlunoAsync(Guid schoolId, Guid studentId, Guid turmaInativos, CancellationToken ct)
    {
        Desativados.Add(studentId);
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<AlunoDaCatraca?>> ResolverAlunoAsync(Guid schoolId, long idMember, CancellationToken ct) =>
        Task.FromResult(Resultado<AlunoDaCatraca?>.Sucesso(AlunosDaCatraca.GetValueOrDefault(idMember)));

    public Task<Resultado<JsonElement>> RegistrarPresencaAsync(Guid schoolId, Guid studentId, DateOnly data, TimeOnly hora, object detalhe, CancellationToken ct)
    {
        Presencas.Add((studentId, data, hora));
        var json = JsonSerializer.SerializeToElement(new { situacao = SituacaoPresenca, turma = "Infantil 1", inicio = "08:30" });
        return Task.FromResult(Resultado<JsonElement>.Sucesso(json));
    }

    public Task NotificarChegadaAsync(Guid schoolId, int quantidade, CancellationToken ct)
    {
        Chegadas += quantidade;
        return Task.CompletedTask;
    }

    public Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, CancellationToken ct)
    {
        Pausas.Add(motivo);
        return Task.CompletedTask;
    }
}

/// <summary>A EVO em memória.</summary>
internal sealed class EvoFalsa : IClienteEvo
{
    public List<EvoPlano> Planos { get; } = [];

    public List<EvoMembro> Membros { get; } = [];

    public List<EvoEntrada> Entradas { get; } = [];

    public string? FalhaMembros { get; set; }

    public string? FalhaPlanos { get; set; }

    public List<DateOnly?> PedidosDeMembros { get; } = [];

    public int RequisicoesFeitas { get; private set; }

    public Task<Resultado<int>> TestarAsync(CancellationToken ct) => Task.FromResult(Resultado<int>.Sucesso(Membros.Count));

    public Task<Resultado<IReadOnlyList<EvoUnidade>>> ListarUnidadesAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<IReadOnlyList<EvoUnidade>>.Sucesso([]));

    public Task<Resultado<IReadOnlyList<EvoGrupo>>> ListarGruposAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<IReadOnlyList<EvoGrupo>>.Sucesso([]));

    public Task<Resultado<IReadOnlyList<EvoPlano>>> ListarPlanosAsync(CancellationToken ct)
    {
        RequisicoesFeitas++;
        return Task.FromResult(FalhaPlanos is { } f
            ? Resultado<IReadOnlyList<EvoPlano>>.Falha(f)
            : Resultado<IReadOnlyList<EvoPlano>>.Sucesso(Planos));
    }

    public Task<Resultado<IReadOnlyList<EvoMembro>>> ListarMembrosAsync(DateOnly? alteradosDesde, CancellationToken ct)
    {
        RequisicoesFeitas++;
        PedidosDeMembros.Add(alteradosDesde);
        return Task.FromResult(FalhaMembros is { } f
            ? Resultado<IReadOnlyList<EvoMembro>>.Falha(f)
            : Resultado<IReadOnlyList<EvoMembro>>.Sucesso(Membros));
    }

    public Task<Resultado<IReadOnlyList<EvoEntrada>>> ListarAcessosAsync(DateTime de, DateTime ate, CancellationToken ct)
    {
        RequisicoesFeitas++;
        return Task.FromResult(Resultado<IReadOnlyList<EvoEntrada>>.Sucesso(Entradas));
    }

    public Task<Resultado<EvoConsumo>> ConsumoAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<EvoConsumo>.Sucesso(new EvoConsumo(10, null)));

    public Task<Resultado<long?>> RegistrarWebhookAsync(string eventType, string urlCallback, CancellationToken ct) =>
        Task.FromResult(Resultado<long?>.Sucesso(1));

    public Task<Resultado<Nada>> RemoverWebhookAsync(long idWebhook, CancellationToken ct) =>
        Task.FromResult(Resultado.Ok());
}

internal sealed class FabricaFalsa(EvoFalsa evo) : IFabricaClienteEvo
{
    public Task<Resultado<IClienteEvo>> CriarAsync(ConfigEscolaEvo config, PrioridadeCota prioridade, CancellationToken ct) =>
        Task.FromResult(Resultado<IClienteEvo>.Sucesso(evo));

    public IClienteEvo CriarComCredencial(Guid schoolId, CredencialEvo credencial, string plano, PrioridadeCota prioridade) => evo;
}

/// <summary>Relógio parado, para "hoje" não depender de quando o teste roda.</summary>
internal sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = agora;

    public override DateTimeOffset GetUtcNow() => Agora;
}

/// <summary>Construtores curtos para os cenários.</summary>
internal static class Montar
{
    public const long GrupoNatacao = 7;
    public const long PlanoNatacao = 70;
    public const long PlanoMusculacao = 80;

    public static EvoPlano PlanoDeNatacao() => new()
    {
        IdMembership = PlanoNatacao,
        NameMembership = "Natação Kids",
        ActivitiesGroups = [new EvoGrupoAtividade { IdGroupActivity = GrupoNatacao, Name = "Natação" }],
    };

    public static EvoMembro Membro(long id, string nome, bool ativo = true, long contrato = 1000, long plano = PlanoNatacao, string nascimento = "2018-05-10T00:00:00") => new()
    {
        IdMember = id,
        FirstName = nome,
        LastName = "Silva",
        BirthDate = nascimento,
        Gender = "Female",
        Memberships =
        [
            new EvoContratoDoMembro
            {
                IdMembership = plano,
                IdMemberMembership = contrato,
                MembershipStatus = ativo ? "Active" : "Canceled",
                CancelDate = ativo ? null : "2026-09-01T00:00:00",
                StartDate = "2026-01-15T00:00:00",
            },
        ],
    };

    public static AlunoEvo Aluno(long id, bool ativo = true, DateOnly? nascimento = null, long? contrato = null) => new()
    {
        IdMember = id,
        Nome = $"Aluno {id}",
        Ativo = ativo,
        Nascimento = nascimento ?? new DateOnly(2018, 5, 10),
        IdMemberMembership = contrato,
    };

    public static AlunoLocal Local(Guid id, long externo, bool ativo = true, bool? adulto = false) =>
        new(id, externo.ToString(System.Globalization.CultureInfo.InvariantCulture), $"Local {externo}", ativo, adulto);

    public static ConfigEscolaEvo Config(Guid escola) => new()
    {
        SchoolId = escola,
        EvoDns = "academia",
        SecretId = Guid.NewGuid(),
        ConnectionOk = true,
        ActivityGroupIds = [GrupoNatacao],
        ActivityGroupNames = ["Natação"],
        DeactivationLimitPct = 20,
        Schools = new EscolaEmbutida { Name = "Escola Teste", IntegrationVendor = "evo", IsActive = true },
    };
}
