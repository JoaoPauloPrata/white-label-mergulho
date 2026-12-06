using System.Text.Json;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Tecnofit;

namespace AzuliaEvo.Tests;

/// <summary>O banco do Azulia em memória, pelo lado da Tecnofit.</summary>
internal sealed class BancoTecnofitFalso : IRepositorioTecnofit
{
    public ConfigEscolaTecnofit? Config { get; set; }

    public List<AlunoLocal> Alunos { get; } = [];

    public Dictionary<long, Guid> Mapa { get; } = [];

    public TurmasDeEspera? Turmas { get; set; } = new(Guid.NewGuid(), Guid.NewGuid());

    public List<AlunoACriar> Criados { get; } = [];

    public List<Guid> Desativados { get; } = [];

    public List<(long IdCliente, Guid StudentId)> Vinculos { get; } = [];

    public List<EventoTecnofit> Eventos { get; } = [];

    public List<Dictionary<string, object?>> AtualizacoesConfig { get; } = [];

    public List<(Guid Id, string Tipo)> RodadasAbertas { get; } = [];

    public Dictionary<Guid, IReadOnlyDictionary<string, object?>> RodadasFechadas { get; } = [];

    public List<(Guid StudentId, DateOnly Data, TimeOnly Hora)> Presencas { get; } = [];

    public List<string> Pausas { get; } = [];

    public List<(string ApiKey, string ApiSecret, long? Empresa)> Credenciais { get; } = [];

    public int Chegadas { get; private set; }

    public Dictionary<long, AlunoDaCatraca> AlunosDaCatraca { get; } = [];

    public Task<Resultado<ConfigEscolaTecnofit?>> ObterConfigAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<ConfigEscolaTecnofit?>.Sucesso(Config));

    public Task<Resultado<Nada>> AtualizarConfigAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        AtualizacoesConfig.Add(new Dictionary<string, object?>(campos));
        if (Config is not null && campos.TryGetValue("paused_reason", out var motivo))
        {
            Config = Config with { PausedAt = DateTimeOffset.UtcNow, PausedReason = (string?)motivo };
        }

        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<Nada>> GravarCredencialAsync(
        Guid schoolId, string apiKey, string apiSecret, long? companyId, string? companyName, CancellationToken ct)
    {
        Credenciais.Add((apiKey, apiSecret, companyId));
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<ParDeChaves>> ObterCredencialAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<ParDeChaves>.Sucesso(new ParDeChaves("pk_tf1111111111111111", "sk_tfsegredo-de-teste-0000")));

    public Task<Resultado<bool>> RegistrarEventoAsync(EventoTecnofit evento, JsonElement? corpo, CancellationToken ct)
    {
        if (evento.EntryKey is { } chave && Eventos.Any(e => e.EntryKey == chave))
        {
            return Task.FromResult(Resultado<bool>.Sucesso(false));
        }

        Eventos.Add(evento with { Id = Guid.NewGuid(), ReceivedAt = DateTimeOffset.UtcNow });
        return Task.FromResult(Resultado<bool>.Sucesso(true));
    }

    public Task<Resultado<bool>> PassagemJaRegistradaAsync(Guid schoolId, string chave, CancellationToken ct) =>
        Task.FromResult(Resultado<bool>.Sucesso(Eventos.Any(e => e.EntryKey == chave)));

    public Task<Resultado<List<EventoTecnofit>>> ListarEventosAsync(Guid schoolId, int limite, CancellationToken ct) =>
        Task.FromResult(Resultado<List<EventoTecnofit>>.Sucesso(Eventos.Take(limite).ToList()));

    public Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        RodadasAbertas.Add((id, tipo));
        return Task.FromResult(Resultado<Guid>.Sucesso(id));
    }

    public Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        lock (RodadasFechadas)
        {
            RodadasFechadas[rodadaId] = campos;
        }

        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<List<RodadaTecnofit>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct) =>
        Task.FromResult(Resultado<List<RodadaTecnofit>>.Sucesso([]));

    public Task<Resultado<RodadaTecnofit?>> ObterRodadaAsync(Guid schoolId, Guid rodadaId, CancellationToken ct)
    {
        lock (RodadasFechadas)
        {
            if (!RodadasAbertas.Any(r => r.Id == rodadaId))
            {
                return Task.FromResult(Resultado<RodadaTecnofit?>.Sucesso(null));
            }

            var fechada = RodadasFechadas.TryGetValue(rodadaId, out var c);
            return Task.FromResult(Resultado<RodadaTecnofit?>.Sucesso(new RodadaTecnofit
            {
                Id = rodadaId,
                SchoolId = schoolId,
                Status = fechada ? (string)c!["status"]! : "running",
                StartedAt = DateTimeOffset.UtcNow,
                Plan = fechada && c!["plan"] is { } p ? JsonSerializer.SerializeToElement(p) : null,
            }));
        }
    }

    public Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<Dictionary<long, Guid>>.Sucesso(new Dictionary<long, Guid>(Mapa)));

    public Task<Resultado<Nada>> GravarVinculoAsync(Guid schoolId, long idCliente, Guid studentId, long? idContrato, CancellationToken ct)
    {
        Vinculos.Add((idCliente, studentId));
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<List<ConfigEscolaTecnofit>>> ListarParaReconciliacaoAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<List<ConfigEscolaTecnofit>>.Sucesso(Config is null ? [] : [Config]));

    public Task<Resultado<List<ConfigEscolaTecnofit>>> ListarParaPollingAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<List<ConfigEscolaTecnofit>>.Sucesso(Config is null ? [] : [Config]));

    public Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<List<AlunoLocal>>.Sucesso(Alunos.ToList()));

    public Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<int>.Sucesso(Alunos.Count(a => a.Ativo)));

    public Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Turmas is { } t ? Resultado<TurmasDeEspera>.Sucesso(t) : Resultado<TurmasDeEspera>.Falha("sem turma de espera"));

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

    public Task<Resultado<AlunoDaCatraca?>> ResolverAlunoAsync(Guid schoolId, long idCliente, CancellationToken ct) =>
        Task.FromResult(Resultado<AlunoDaCatraca?>.Sucesso(AlunosDaCatraca.GetValueOrDefault(idCliente)));

    public Task<Resultado<JsonElement>> RegistrarPresencaAsync(
        Guid schoolId, Guid studentId, DateOnly data, TimeOnly hora, object detalhe, CancellationToken ct)
    {
        Presencas.Add((studentId, data, hora));
        return Task.FromResult(Resultado<JsonElement>.Sucesso(
            JsonSerializer.SerializeToElement(new { situacao = "registrada", turma = "Infantil 1", inicio = "08:30" })));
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

/// <summary>A Tecnofit em memória: clientes, contratos e frequências montados pelo teste.</summary>
internal sealed class TecnofitFalsa : IClienteTecnofit
{
    public List<TecnofitPlano> Planos { get; } = [MontarTecnofit.PlanoDeNatacao(), MontarTecnofit.PlanoDeMusculacao()];

    public List<TecnofitModalidade> Modalidades { get; } =
    [
        new() { Id = MontarTecnofit.ModalidadeNatacao, Name = "Natação" },
        new() { Id = MontarTecnofit.ModalidadeMusculacao, Name = "Musculação" },
    ];

    public List<TecnofitCliente> Clientes { get; } = [];

    public Dictionary<long, List<TecnofitContratoDoCliente>> Contratos { get; } = [];

    public Dictionary<long, List<TecnofitContato>> Contatos { get; } = [];

    public List<TecnofitFrequencia> Frequencias { get; } = [];

    public HashSet<long> ContratosQueFalham { get; } = [];

    public string? FalhaNaListagem { get; set; }

    public List<long> ContratosConsultados { get; } = [];

    public List<(DateOnly De, DateOnly Ate)> LeiturasDaCatraca { get; } = [];

    public int RequisicoesFeitas { get; private set; }

    public Task<Resultado<int>> TestarAsync(CancellationToken ct) => Task.FromResult(Resultado<int>.Sucesso(Clientes.Count));

    public Task<Resultado<IReadOnlyList<TecnofitUnidade>>> ListarUnidadesAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<IReadOnlyList<TecnofitUnidade>>.Sucesso([new TecnofitUnidade(1, "Matriz")]));

    public Task<Resultado<IReadOnlyList<TecnofitModalidade>>> ListarModalidadesAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<IReadOnlyList<TecnofitModalidade>>.Sucesso(Modalidades));

    public Task<Resultado<IReadOnlyList<TecnofitPlano>>> ListarPlanosAsync(CancellationToken ct)
    {
        RequisicoesFeitas++;
        return Task.FromResult(Resultado<IReadOnlyList<TecnofitPlano>>.Sucesso(Planos));
    }

    public Task<Resultado<IReadOnlyList<TecnofitCliente>>> ListarClientesAsync(CancellationToken ct)
    {
        RequisicoesFeitas++;
        return Task.FromResult(FalhaNaListagem is { } f
            ? Resultado<IReadOnlyList<TecnofitCliente>>.Falha(f)
            : Resultado<IReadOnlyList<TecnofitCliente>>.Sucesso(Clientes));
    }

    public Task<Resultado<IReadOnlyList<TecnofitContratoDoCliente>>> ListarContratosDoClienteAsync(long idCliente, CancellationToken ct)
    {
        RequisicoesFeitas++;
        ContratosConsultados.Add(idCliente);
        return Task.FromResult(ContratosQueFalham.Contains(idCliente)
            ? Resultado<IReadOnlyList<TecnofitContratoDoCliente>>.Falha("a Tecnofit está indisponível agora (HTTP 503)")
            : Resultado<IReadOnlyList<TecnofitContratoDoCliente>>.Sucesso(Contratos.GetValueOrDefault(idCliente) ?? []));
    }

    public Task<Resultado<IReadOnlyList<TecnofitContato>>> ListarContatosAsync(long idCliente, CancellationToken ct)
    {
        RequisicoesFeitas++;
        return Task.FromResult(Resultado<IReadOnlyList<TecnofitContato>>.Sucesso(Contatos.GetValueOrDefault(idCliente) ?? []));
    }

    public Task<Resultado<IReadOnlyList<TecnofitFrequencia>>> ListarCatracaAsync(DateOnly de, DateOnly ate, CancellationToken ct)
    {
        RequisicoesFeitas++;
        LeiturasDaCatraca.Add((de, ate));
        return Task.FromResult(Resultado<IReadOnlyList<TecnofitFrequencia>>.Sucesso(Frequencias));
    }
}

internal sealed class FabricaTecnofitFalsa(TecnofitFalsa tecnofit) : IFabricaClienteTecnofit
{
    public Task<Resultado<IClienteTecnofit>> CriarAsync(ConfigEscolaTecnofit config, CancellationToken ct) =>
        Task.FromResult(Resultado<IClienteTecnofit>.Sucesso(tecnofit));

    public IClienteTecnofit CriarComCredencial(CredencialTecnofit credencial) => tecnofit;
}

internal static class MontarTecnofit
{
    public const long ModalidadeNatacao = 6;
    public const long ModalidadeMusculacao = 9;
    public const long PlanoNatacao = 60;
    public const long PlanoMusculacao = 90;

    public static TecnofitPlano PlanoDeNatacao() => new()
    {
        Id = PlanoNatacao,
        Name = "NATAÇÃO KIDS MENSAL",
        IsSaleActive = false, // fora de venda, e ainda assim no escopo
        Modality = new TecnofitModalidadeRef { Id = ModalidadeNatacao, Name = "NATAÇÃO" },
    };

    public static TecnofitPlano PlanoDeMusculacao() => new()
    {
        Id = PlanoMusculacao,
        Name = "MUSCULAÇÃO",
        IsSaleActive = true,
        Modality = new TecnofitModalidadeRef { Id = ModalidadeMusculacao, Name = "MUSCULAÇÃO" },
    };

    public static TecnofitCliente Cliente(long id, string status = "active", string nascimento = "2018-05-10") => new()
    {
        Id = id,
        Name = $"ALUNO {id}",
        Birthday = nascimento,
        Gender = "F",
        Email = $"aluno{id}@exemplo.com",
        Status = status,
        Type = "customer",
        Company = new TecnofitEmpresaRef { Id = 1, Name = "Matriz" },
    };

    public static TecnofitContratoDoCliente Contrato(long id, string status = "active", long plano = PlanoNatacao) => new()
    {
        Id = id,
        ContractId = plano,
        StartDate = "2026-01-15",
        DueDate = "2026-12-15",
        Status = status,
    };

    public static ConfigEscolaTecnofit Config(Guid escola) => new()
    {
        SchoolId = escola,
        SecretId = Guid.NewGuid(),
        ApiKeyLast4 = "1111",
        ConnectionOk = true,
        ModalityIds = [ModalidadeNatacao],
        ModalityNames = ["Natação"],
        DeactivationLimitPct = 20,
        Schools = new EscolaEmbutida { Name = "Escola Teste", IntegrationVendor = "tecnofit", IsActive = true },
    };

    public static TecnofitFrequencia Catraca(long cliente, string quando, string tipo = "turnstile", string empresa = "Matriz") => new()
    {
        Customer = new TecnofitPessoaRef { Id = cliente, Name = $"ALUNO {cliente}" },
        Checkin = new TecnofitCheckin { Type = tipo, CreatedAt = quando },
        Company = new TecnofitEmpresaRef { Name = empresa },
    };
}
