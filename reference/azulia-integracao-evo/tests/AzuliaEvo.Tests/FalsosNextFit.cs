using System.Text.Json;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.NextFit;

namespace AzuliaEvo.Tests;

/// <summary>O banco do Azulia em memória, pelo lado da Next Fit.</summary>
internal sealed class BancoNextFitFalso : IRepositorioNextFit
{
    public ConfigEscolaNextFit? Config { get; set; }

    public List<AlunoLocal> Alunos { get; } = [];

    public Dictionary<long, Guid> Mapa { get; } = [];

    public TurmasDeEspera? Turmas { get; set; } = new(Guid.NewGuid(), Guid.NewGuid());

    public List<AlunoACriar> Criados { get; } = [];

    public List<Guid> Desativados { get; } = [];

    public List<(long IdCliente, Guid StudentId)> Vinculos { get; } = [];

    public List<Dictionary<string, object?>> AtualizacoesConfig { get; } = [];

    public List<(Guid Id, string Tipo)> RodadasAbertas { get; } = [];

    public Dictionary<Guid, IReadOnlyDictionary<string, object?>> RodadasFechadas { get; } = [];

    public List<string> Pausas { get; } = [];

    public List<(string ApiKey, string Url)> Credenciais { get; } = [];

    public int Chegadas { get; private set; }

    public Task<Resultado<ConfigEscolaNextFit?>> ObterConfigAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<ConfigEscolaNextFit?>.Sucesso(Config));

    public Task<Resultado<Nada>> AtualizarConfigAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        AtualizacoesConfig.Add(new Dictionary<string, object?>(campos));
        if (Config is not null && campos.TryGetValue("paused_reason", out var motivo))
        {
            Config = Config with { PausedAt = DateTimeOffset.UtcNow, PausedReason = (string?)motivo };
        }

        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<Nada>> GravarCredencialAsync(Guid schoolId, string apiKey, string apiBaseUrl, CancellationToken ct)
    {
        Credenciais.Add((apiKey, apiBaseUrl));
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado<string>> ObterCredencialAsync(Guid schoolId, CancellationToken ct) =>
        Task.FromResult(Resultado<string>.Sucesso(MontarNextFit.Chave));

    public Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        lock (RodadasFechadas)
        {
            RodadasAbertas.Add((id, tipo));
        }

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

    public Task<Resultado<List<RodadaNextFit>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct) =>
        Task.FromResult(Resultado<List<RodadaNextFit>>.Sucesso([]));

    public Task<Resultado<RodadaNextFit?>> ObterRodadaAsync(Guid schoolId, Guid rodadaId, CancellationToken ct)
    {
        lock (RodadasFechadas)
        {
            if (!RodadasAbertas.Any(r => r.Id == rodadaId))
            {
                return Task.FromResult(Resultado<RodadaNextFit?>.Sucesso(null));
            }

            var fechada = RodadasFechadas.TryGetValue(rodadaId, out var c);
            return Task.FromResult(Resultado<RodadaNextFit?>.Sucesso(new RodadaNextFit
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

    public Task<Resultado<List<ConfigEscolaNextFit>>> ListarParaReconciliacaoAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<List<ConfigEscolaNextFit>>.Sucesso(Config is null ? [] : [Config]));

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

/// <summary>A Next Fit em memória: clientes e contratos montados pelo teste.</summary>
internal sealed class NextFitFalsa : IClienteNextFit
{
    public List<NextFitPlanoCatalogo> Planos { get; } =
    [
        new(MontarNextFit.PlanoNatacao, "NATAÇÃO KIDS MENSAL", false),
        new(MontarNextFit.PlanoMusculacao, "MUSCULAÇÃO", false),
    ];

    public List<NextFitPessoa> Clientes { get; } = [];

    public List<NextFitContratoCliente> Contratos { get; } = [];

    public string? FalhaNosClientes { get; set; }

    public string? FalhaNosContratos { get; set; }

    public int RequisicoesFeitas { get; private set; }

    public Task<Resultado<int>> TestarAsync(CancellationToken ct) => Task.FromResult(Resultado<int>.Sucesso(Clientes.Count));

    public Task<Resultado<IReadOnlyList<NextFitPlanoCatalogo>>> ListarPlanosAsync(CancellationToken ct) =>
        Task.FromResult(Resultado<IReadOnlyList<NextFitPlanoCatalogo>>.Sucesso(Planos));

    public Task<Resultado<IReadOnlyList<NextFitPessoa>>> ListarClientesAsync(CancellationToken ct)
    {
        RequisicoesFeitas++;
        return Task.FromResult(FalhaNosClientes is { } f
            ? Resultado<IReadOnlyList<NextFitPessoa>>.Falha(f)
            : Resultado<IReadOnlyList<NextFitPessoa>>.Sucesso(Clientes));
    }

    public Task<Resultado<IReadOnlyList<NextFitContratoCliente>>> ListarContratosAsync(CancellationToken ct)
    {
        RequisicoesFeitas++;
        return Task.FromResult(FalhaNosContratos is { } f
            ? Resultado<IReadOnlyList<NextFitContratoCliente>>.Falha(f)
            : Resultado<IReadOnlyList<NextFitContratoCliente>>.Sucesso(Contratos));
    }
}

internal sealed class FabricaNextFitFalsa(NextFitFalsa nextFit) : IFabricaClienteNextFit
{
    public Task<Resultado<IClienteNextFit>> CriarAsync(ConfigEscolaNextFit config, CancellationToken ct) =>
        Task.FromResult(Resultado<IClienteNextFit>.Sucesso(nextFit));
}

internal static class MontarNextFit
{
    public const string Chave = "nf-chave-de-teste-0000";
    public const long PlanoNatacao = 60;
    public const long PlanoMusculacao = 90;

    public static NextFitPessoa Cliente(long id, string nascimento = "2018-05-10T00:00:00") => new()
    {
        Id = id,
        Nome = $"ALUNO {id}",
        DataNascimento = nascimento,
        Sexo = "F",
        Email = $"aluno{id}@exemplo.com",
        DddFone = "31",
        Fone = "99999-0000",
        Inativo = false,
    };

    public static NextFitContratoCliente Contrato(
        long id, long cliente, string status = "Ativo", long plano = PlanoNatacao, string inicio = "2026-01-15T00:00:00") => new()
    {
        Id = id,
        CodigoCliente = cliente,
        CodigoContratoBase = plano,
        DataInicio = inicio,
        DataValidade = "2026-12-15T00:00:00",
        Status = status,
    };

    public static ConfigEscolaNextFit Config(Guid escola) => new()
    {
        SchoolId = escola,
        SecretId = Guid.NewGuid(),
        ApiKeyLast4 = "0000",
        ConnectionOk = true,
        ContractBaseIds = [PlanoNatacao],
        ContractBaseNames = ["NATAÇÃO KIDS MENSAL"],
        DeactivationLimitPct = 20,
        Schools = new EscolaEmbutida { Name = "Escola Teste", IntegrationVendor = "nextfit", IsActive = true },
    };
}
