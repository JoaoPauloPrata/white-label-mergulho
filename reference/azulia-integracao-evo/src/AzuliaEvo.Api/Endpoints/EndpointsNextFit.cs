using System.Globalization;
using System.Text.Json;
using AzuliaEvo.Api.Seguranca;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.NextFit;

namespace AzuliaEvo.Api.Endpoints;

/// <summary>
/// Os endpoints que a tela <c>/integracao-nextfit</c> consome — os da Tecnofit sem
/// catraca (a API Pública da Next Fit não tem acessos) e sem unidade (a chave é de uma
/// academia). "O que é natação" é escolhido por PLANO, não por modalidade.
/// </summary>
/// <remarks>
/// Todos passam por <see cref="ExigirAdminAzulia"/> com <c>integration_vendor =
/// 'nextfit'</c>. Toda escrita devolve o estado completo da tela.
/// </remarks>
public static class EndpointsNextFit
{
    public const string Vendor = "nextfit";

    public static void MapEndpointsNextFit(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var g = app.MapGroup("/v1/escolas/{schoolId:guid}/nextfit")
            .WithMetadata(new VendorExigido(Vendor))
            .AddEndpointFilter<ExigirAdminAzulia>();

        g.MapGet("", ObterAsync);
        g.MapPut("/credencial", SalvarCredencialAsync);
        g.MapPost("/teste", TestarAsync);
        g.MapGet("/planos", ListarPlanosAsync);
        g.MapPut("/planos", SalvarPlanosAsync);
        g.MapPut("/filtro-idade", SalvarFiltroIdadeAsync);
        g.MapPut("/limite-desativacao", SalvarLimiteAsync);
        g.MapPut("/reconciliacao", AlternarReconciliacaoAsync);
        g.MapPost("/sincronizacoes", SincronizarAsync);
        g.MapGet("/sincronizacoes/{rodadaId:guid}", ObterRodadaAsync);
        g.MapPost("/retomar", RetomarAsync);
    }

    /// <summary>As dependências que todo endpoint usa, num pacote só.</summary>
    public sealed class Contexto(IRepositorioNextFit repo, IFabricaClienteNextFit fabrica, TimeProvider tempo)
    {
        public IRepositorioNextFit Repo { get; } = repo;

        public IFabricaClienteNextFit Fabrica { get; } = fabrica;

        public TimeProvider Tempo { get; } = tempo;

        public async Task<IResult> TelaAsync(Guid schoolId, CancellationToken ct, object? extra = null)
        {
            var tela = await TelaNextFit.MontarAsync(schoolId, Repo, ct);
            if (!tela.Ok)
            {
                return Erros.Externo(tela.Erro);
            }

            return extra is null
                ? Results.Ok(new { config = tela.Valor })
                : Results.Ok(new { config = tela.Valor, resultado = extra });
        }

        public async Task<IResult?> AtualizarAsync(Guid schoolId, Dictionary<string, object?> campos, CancellationToken ct)
        {
            var r = await Repo.AtualizarConfigAsync(schoolId, campos, ct);
            return r.Ok ? null : Erros.Externo(r.Erro);
        }

        /// <summary>A configuração, exigindo credencial (e, se pedido, conexão testada).</summary>
        public async Task<(ConfigEscolaNextFit? Config, IResult? Erro)> ExigirAsync(Guid schoolId, bool conexaoOk, string acao, CancellationToken ct)
        {
            var cfgR = await Repo.ObterConfigAsync(schoolId, ct);
            if (!cfgR.Ok)
            {
                return (null, Erros.Externo(cfgR.Erro));
            }

            if (cfgR.Valor is not { TemCredencial: true } cfg)
            {
                return (null, Erros.Ruim("Cadastre a credencial primeiro"));
            }

            if (conexaoOk && cfg.ConnectionOk != true)
            {
                return (null, Erros.Ruim($"Teste a conexão com sucesso antes de {acao}"));
            }

            return (cfg, null);
        }
    }

    // ── leitura ───────────────────────────────────────────────────────────────

    private static Task<IResult> ObterAsync(Guid schoolId, Contexto x, CancellationToken ct) => x.TelaAsync(schoolId, ct);

    // ── credencial ────────────────────────────────────────────────────────────

    public sealed record CredencialRequisicao(string? ApiKey, string? ApiBaseUrl);

    /// <summary>
    /// Grava a Api Key e o endereço da API. Chave vazia = mantém a que está no cofre (a
    /// tela usa isso quando o admin só troca o endereço).
    /// </summary>
    private static async Task<IResult> SalvarCredencialAsync(Guid schoolId, CredencialRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var chave = corpo.ApiKey?.Trim() ?? string.Empty;
        if (CredencialNextFit.Normalizar(string.IsNullOrWhiteSpace(corpo.ApiBaseUrl) ? CredencialNextFit.BaseUrlPadrao : corpo.ApiBaseUrl)
            is not { } url)
        {
            return Erros.Ruim("O endereço da API precisa ser da Next Fit, com https (ex.: https://api.nextfit.com.br)");
        }

        if (chave.Length > 0)
        {
            if (ValidarChave(chave) is { } invalida)
            {
                return Erros.Ruim(invalida);
            }

            var r = await x.Repo.GravarCredencialAsync(schoolId, chave, url, ct);
            if (!r.Ok)
            {
                return Erros.Externo(r.Erro);
            }
        }
        else
        {
            var cfg = await x.Repo.ObterConfigAsync(schoolId, ct);
            if (!cfg.Ok)
            {
                return Erros.Externo(cfg.Erro);
            }

            if (cfg.Valor?.SecretId is null)
            {
                return Erros.Ruim("Cole a Api Key da Next Fit para continuar");
            }

            // Trocar o endereço invalida o veredito do teste anterior.
            var erro = await x.AtualizarAsync(schoolId, new()
            {
                ["api_base_url"] = url,
                ["connection_ok"] = null,
                ["connection_checked_at"] = null,
                ["connection_students_visible"] = null,
            }, ct);
            if (erro is not null)
            {
                return erro;
            }
        }

        return await x.TelaAsync(schoolId, ct);
    }

    /// <summary>
    /// O swagger não fixa o formato da chave. Só as recusas que poupam um teste fadado
    /// a falhar.
    /// </summary>
    internal static string? ValidarChave(string chave) =>
        chave.Length is < 8 or > 500 || chave.Any(char.IsWhiteSpace)
            ? "A Api Key não parece completa — copie de novo do sistema Next Fit"
            : null;

    /// <summary>
    /// Testa a credencial. Volta o veredito e quantos clientes ativos a chave enxerga —
    /// nunca o corpo da resposta, que carrega dados de aluno.
    /// </summary>
    private static async Task<IResult> TestarAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var (cfg, erroCfg) = await x.ExigirAsync(schoolId, conexaoOk: false, "testar", ct);
        if (erroCfg is not null)
        {
            return erroCfg;
        }

        var cliente = await x.Fabrica.CriarAsync(cfg!, ct);
        var teste = cliente.Ok ? await cliente.Valor.TestarAsync(ct) : cliente.PropagarFalha<int>();

        var erro = await x.AtualizarAsync(schoolId, new()
        {
            ["connection_ok"] = teste.Ok,
            ["connection_checked_at"] = x.Tempo.GetUtcNow(),
            ["connection_students_visible"] = teste.Ok ? teste.Valor : null,
        }, ct);
        if (erro is not null)
        {
            return erro;
        }

        return await x.TelaAsync(
            schoolId,
            ct,
            teste.Ok ? new { ok = true, alunosVisiveis = teste.Valor } : new { ok = false, erro = teste.Erro });
    }

    // ── escopo ────────────────────────────────────────────────────────────────

    /// <summary>
    /// O catálogo do picker "O que é natação": os planos da academia, ativos e inativos.
    /// A Next Fit manda no catálogo; a Azulia só guarda a escolha.
    /// </summary>
    private static async Task<IResult> ListarPlanosAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var (cfg, erroCfg) = await x.ExigirAsync(schoolId, conexaoOk: true, "listar os planos", ct);
        if (erroCfg is not null)
        {
            return erroCfg;
        }

        var cliente = await x.Fabrica.CriarAsync(cfg!, ct);
        if (!cliente.Ok)
        {
            return Erros.Externo(cliente.Erro);
        }

        var planos = await cliente.Valor.ListarPlanosAsync(ct);
        return planos.Ok
            ? Results.Ok(new { planos = planos.Valor.Select(p => new { id = p.Id, nome = p.Descricao, inativo = p.Inativo }) })
            : Erros.Externo(planos.Erro);
    }

    public sealed record PlanoEscolhido(long Id, string? Nome);

    public sealed record PlanosRequisicao(IReadOnlyList<PlanoEscolhido>? Planos);

    private static async Task<IResult> SalvarPlanosAsync(Guid schoolId, PlanosRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var planos = (corpo.Planos ?? [])
            .Where(p => p.Id > 0)
            .DistinctBy(p => p.Id)
            .ToList();

        var campos = new Dictionary<string, object?>
        {
            ["contract_base_ids"] = planos.Select(p => p.Id).ToArray(),
            ["contract_base_names"] = planos.Select(p => (p.Nome ?? p.Id.ToString(CultureInfo.InvariantCulture)).Trim()).ToArray(),
        };

        // Sem plano marcado não há conciliação possível: desmarcar tudo a desliga.
        if (planos.Count == 0)
        {
            campos["reconciliation_active"] = false;
        }

        var erro = await x.AtualizarAsync(schoolId, campos, ct);
        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    public sealed record FiltroIdadeRequisicao(bool Ativo, int? IdadeMaxima);

    /// <summary>Só afeta matrícula NOVA — nunca desativa quem já está no Azulia.</summary>
    private static async Task<IResult> SalvarFiltroIdadeAsync(Guid schoolId, FiltroIdadeRequisicao corpo, Contexto x, CancellationToken ct)
    {
        if (corpo.Ativo && corpo.IdadeMaxima is not (>= 0 and <= 120))
        {
            return Erros.Ruim("Idade máxima inválida (0 a 120 anos)");
        }

        var erro = await x.AtualizarAsync(schoolId, new()
        {
            ["age_filter_active"] = corpo.Ativo,
            ["age_filter_max_age"] = corpo.Ativo ? corpo.IdadeMaxima : null,
        }, ct);

        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    public sealed record LimiteRequisicao(int Pct);

    private static async Task<IResult> SalvarLimiteAsync(Guid schoolId, LimiteRequisicao corpo, Contexto x, CancellationToken ct)
    {
        if (corpo.Pct is < 1 or > 100)
        {
            return Erros.Ruim("O limite precisa estar entre 1% e 100%");
        }

        var erro = await x.AtualizarAsync(schoolId, new() { ["deactivation_limit_pct"] = corpo.Pct }, ct);
        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    public sealed record Ativacao(bool Ativa);

    private static async Task<IResult> AlternarReconciliacaoAsync(Guid schoolId, Ativacao corpo, Contexto x, CancellationToken ct)
    {
        if (corpo.Ativa)
        {
            var cfg = (await x.Repo.ObterConfigAsync(schoolId, ct)).Valor;
            if (cfg?.TemCredencial != true || cfg.ConnectionOk != true)
            {
                return Erros.Ruim("Teste a conexão com sucesso antes de ligar");
            }

            if (cfg.ContractBaseIds.Length == 0)
            {
                return Erros.Ruim("Marque pelo menos um plano em \"O que é natação\" antes de ligar a conciliação");
            }
        }

        var erro = await x.AtualizarAsync(schoolId, new() { ["reconciliation_active"] = corpo.Ativa }, ct);
        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    // ── sincronização ─────────────────────────────────────────────────────────

    public sealed record SincronizacaoRequisicao(bool Aplicar);

    /// <summary>
    /// Carga inicial: <c>aplicar=false</c> é a prévia; <c>aplicar=true</c> aplica. A
    /// rodada roda em segundo plano e este endpoint devolve o id dela na hora; a tela
    /// acompanha em <c>GET /sincronizacoes/{id}</c>.
    /// </summary>
    private static async Task<IResult> SincronizarAsync(
        Guid schoolId,
        SincronizacaoRequisicao corpo,
        HttpContext http,
        ServicoDeSincronizacaoNextFit servico,
        IHostApplicationLifetime vida,
        Contexto x,
        CancellationToken ct)
    {
        var (cfg, erroCfg) = await x.ExigirAsync(schoolId, conexaoOk: true, "sincronizar", ct);
        if (erroCfg is not null)
        {
            return erroCfg;
        }

        if (cfg!.ContractBaseIds.Length == 0)
        {
            return Erros.Ruim("Marque o que é natação antes de sincronizar");
        }

        var modo = corpo.Aplicar ? ModoRodada.CargaInicial : ModoRodada.Previa;
        var r = await servico.IniciarAsync(schoolId, modo, http.Chamador().UserId, vida.ApplicationStopping);
        if (!r.Ok)
        {
            return Erros.Status(StatusCodes.Status409Conflict, r.Erro);
        }

        return await x.TelaAsync(schoolId, ct, new { rodadaId = r.Valor });
    }

    /// <summary>Uma rodada: situação, progresso e — quando terminou — o plano, no formato da prévia.</summary>
    private static async Task<IResult> ObterRodadaAsync(Guid schoolId, Guid rodadaId, Contexto x, CancellationToken ct)
    {
        var r = await x.Repo.ObterRodadaAsync(schoolId, rodadaId, ct);
        if (!r.Ok)
        {
            return Erros.Externo(r.Erro);
        }

        if (r.Valor is not { } rodada)
        {
            return Erros.Status(StatusCodes.Status404NotFound, "Rodada não encontrada");
        }

        var progresso = ServicoDeSincronizacaoNextFit.Progresso(rodada.Id);

        return Results.Ok(new
        {
            id = rodada.Id,
            tipo = rodada.Kind,
            // "running" sem ninguém rodando é rodada órfã (a API reiniciou no meio).
            status = rodada.Status == "running" && progresso is null && rodada.FinishedAt is null && x.Tempo.GetUtcNow() - rodada.StartedAt > TimeSpan.FromHours(2)
                ? "error"
                : rodada.Status,
            progresso,
            aplicada = rodada.Applied,
            mensagem = rodada.Message,
            requisicoes = rodada.ApiCalls,
            plano = rodada.Plan is { ValueKind: JsonValueKind.Object } p ? p : (JsonElement?)null,
        });
    }

    /// <summary>
    /// Sai da pausa da Trava B. Só limpa o estado: a próxima rodada recalcula do zero.
    /// Não existe "retomar e aplicar".
    /// </summary>
    private static async Task<IResult> RetomarAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var erro = await x.AtualizarAsync(schoolId, new()
        {
            ["paused_at"] = null,
            ["paused_reason"] = null,
            ["paused_run_id"] = null,
        }, ct);

        return erro ?? await x.TelaAsync(schoolId, ct);
    }
}
