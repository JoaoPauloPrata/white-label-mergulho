using System.Globalization;
using System.Text.Json;
using AzuliaEvo.Api.Seguranca;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Tecnofit;

namespace AzuliaEvo.Api.Endpoints;

/// <summary>
/// Os endpoints que a tela <c>/integracao-tecnofit</c> consome — os mesmos da EVO,
/// menos o que a Tecnofit não tem (plano de API, cota, webhook) e mais o
/// acompanhamento da rodada, que aqui roda em segundo plano.
/// </summary>
/// <remarks>
/// Todos passam por <see cref="ExigirAdminAzulia"/> com <c>integration_vendor =
/// 'tecnofit'</c>. Toda escrita devolve o estado completo da tela.
/// </remarks>
public static class EndpointsTecnofit
{
    public const string Vendor = "tecnofit";

    public static void MapEndpointsTecnofit(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var g = app.MapGroup("/v1/escolas/{schoolId:guid}/tecnofit")
            .WithMetadata(new VendorExigido(Vendor))
            .AddEndpointFilter<ExigirAdminAzulia>();

        g.MapGet("", ObterAsync);
        g.MapPut("/credencial", SalvarCredencialAsync);
        g.MapPost("/unidades", DescobrirUnidadesAsync);
        g.MapPost("/teste", TestarAsync);
        g.MapGet("/modalidades", ListarModalidadesAsync);
        g.MapPut("/modalidades", SalvarModalidadesAsync);
        g.MapPut("/filtro-idade", SalvarFiltroIdadeAsync);
        g.MapPut("/limite-desativacao", SalvarLimiteAsync);
        g.MapPut("/polling", SalvarPollingAsync);
        g.MapPut("/catraca", (Guid schoolId, Ativacao c, Contexto x, CancellationToken ct) => Alternar(schoolId, "turnstile_active", c, x, ct));
        g.MapPut("/presenca-automatica", (Guid schoolId, Ativacao c, Contexto x, CancellationToken ct) => Alternar(schoolId, "auto_attendance_active", c, x, ct));
        g.MapPut("/reconciliacao", (Guid schoolId, Ativacao c, Contexto x, CancellationToken ct) => Alternar(schoolId, "reconciliation_active", c, x, ct));
        g.MapPost("/sincronizacoes", SincronizarAsync);
        g.MapGet("/sincronizacoes/{rodadaId:guid}", ObterRodadaAsync);
        g.MapPost("/retomar", RetomarAsync);
        g.MapPost("/catraca/ler-agora", LerCatracaAgoraAsync);
    }

    /// <summary>As dependências que todo endpoint usa, num pacote só.</summary>
    public sealed class Contexto(IRepositorioTecnofit repo, IFabricaClienteTecnofit fabrica, TimeProvider tempo)
    {
        public IRepositorioTecnofit Repo { get; } = repo;

        public IFabricaClienteTecnofit Fabrica { get; } = fabrica;

        public TimeProvider Tempo { get; } = tempo;

        public async Task<IResult> TelaAsync(Guid schoolId, CancellationToken ct, object? extra = null)
        {
            var tela = await TelaTecnofit.MontarAsync(schoolId, Repo, Tempo, ct);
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
        public async Task<(ConfigEscolaTecnofit? Config, IResult? Erro)> ExigirAsync(Guid schoolId, bool conexaoOk, string acao, CancellationToken ct)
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

    public sealed record CredencialRequisicao(string? ApiKey, string? ApiSecret, long? CompanyId, string? CompanyName);

    /// <summary>
    /// Grava a chave, o segredo e a unidade. Chave e segredo vazios = mantém o par que
    /// está no cofre (a tela usa isso quando o admin só troca a unidade).
    /// </summary>
    private static async Task<IResult> SalvarCredencialAsync(Guid schoolId, CredencialRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var chave = corpo.ApiKey?.Trim() ?? string.Empty;
        var segredo = corpo.ApiSecret?.Trim() ?? string.Empty;
        var nomeUnidade = corpo.CompanyId is null ? null : corpo.CompanyName?.Trim();

        if (chave.Length > 0 || segredo.Length > 0)
        {
            if (ValidarPar(chave, segredo) is { } invalido)
            {
                return Erros.Ruim(invalido);
            }

            var r = await x.Repo.GravarCredencialAsync(schoolId, chave, segredo, corpo.CompanyId, nomeUnidade, ct);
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
                return Erros.Ruim("Cadastre a API_KEY e a API_SECRET da Tecnofit para continuar");
            }

            // Trocar a unidade invalida o veredito do teste anterior.
            var erro = await x.AtualizarAsync(schoolId, new()
            {
                ["tecnofit_company_id"] = corpo.CompanyId,
                ["tecnofit_company_name"] = nomeUnidade,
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
    /// A documentação fixa o formato: <c>pk_tf…</c> com 21 caracteres e <c>sk_tf…</c>
    /// com 26. Só as recusas que poupam um teste fadado a falhar — o comprimento exato
    /// não é exigido, para um formato novo da Tecnofit não travar a tela.
    /// </summary>
    internal static string? ValidarPar(string chave, string segredo)
    {
        if (chave.Length == 0 || segredo.Length == 0)
        {
            return "Informe a API_KEY e a API_SECRET juntas — as duas vêm do mesmo cadastro em Gerencial → API ABERTA";
        }

        if (chave.StartsWith("sk_", StringComparison.Ordinal) && segredo.StartsWith("pk_", StringComparison.Ordinal))
        {
            return "A API_KEY e a API_SECRET parecem trocadas: a chave começa com pk_ e o segredo com sk_";
        }

        if (chave.Length is < 8 or > 200 || segredo.Length is < 8 or > 200 ||
            chave.Any(char.IsWhiteSpace) || segredo.Any(char.IsWhiteSpace))
        {
            return "A API_KEY ou a API_SECRET não parece completa — copie de novo do sistema Tecnofit";
        }

        return null;
    }

    public sealed record UnidadesRequisicao(string? ApiKey, string? ApiSecret);

    /// <summary>
    /// Lista as unidades que a chave enxerga (a chave multiempresa enxerga a rede
    /// inteira), para o admin escolher numa lista. Usa o par digitado agora ou, sem
    /// ele, o do cofre. Devolve só id e nome.
    /// </summary>
    private static async Task<IResult> DescobrirUnidadesAsync(Guid schoolId, UnidadesRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var chave = corpo.ApiKey?.Trim() ?? string.Empty;
        var segredo = corpo.ApiSecret?.Trim() ?? string.Empty;

        IClienteTecnofit cliente;
        if (chave.Length > 0 || segredo.Length > 0)
        {
            if (ValidarPar(chave, segredo) is { } invalido)
            {
                return Erros.Ruim(invalido);
            }

            // Sem filtro de unidade: queremos justamente ver todas.
            cliente = x.Fabrica.CriarComCredencial(new CredencialTecnofit(CredencialTecnofit.BaseUrlPadrao, chave, segredo, null));
        }
        else
        {
            var cfgR = await x.Repo.ObterConfigAsync(schoolId, ct);
            if (!cfgR.Ok)
            {
                return Erros.Externo(cfgR.Erro);
            }

            if (cfgR.Valor is not { TemCredencial: true } cfg)
            {
                return Erros.Ruim("Cole a API_KEY e a API_SECRET para descobrir as unidades");
            }

            var r = await x.Fabrica.CriarAsync(cfg with { TecnofitCompanyId = null }, ct);
            if (!r.Ok)
            {
                return Erros.Externo(r.Erro);
            }

            cliente = r.Valor;
        }

        var unidades = await cliente.ListarUnidadesAsync(ct);
        return unidades.Ok
            ? Results.Ok(new { unidades = unidades.Valor.Select(u => new { id = u.Id, nome = u.Nome }) })
            : Erros.Externo(unidades.Erro);
    }

    /// <summary>
    /// Testa a credencial. Volta o veredito e quantos alunos ativos a chave enxerga —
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
    /// O catálogo do picker "O que é natação": as modalidades da academia, cada uma
    /// com quantos planos a liberam. A Tecnofit manda no catálogo; a Azulia só guarda
    /// a escolha.
    /// </summary>
    private static async Task<IResult> ListarModalidadesAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var (cfg, erroCfg) = await x.ExigirAsync(schoolId, conexaoOk: true, "listar as modalidades", ct);
        if (erroCfg is not null)
        {
            return erroCfg;
        }

        var cliente = await x.Fabrica.CriarAsync(cfg!, ct);
        if (!cliente.Ok)
        {
            return Erros.Externo(cliente.Erro);
        }

        var modalidades = await cliente.Valor.ListarModalidadesAsync(ct);
        if (!modalidades.Ok)
        {
            return Erros.Externo(modalidades.Erro);
        }

        var planos = await cliente.Valor.ListarPlanosAsync(ct);
        if (!planos.Ok)
        {
            return Erros.Externo(planos.Erro);
        }

        return Results.Ok(new
        {
            modalidades = TecnofitMapeador.Catalogo(modalidades.Valor, planos.Valor)
                .Select(m => new { id = m.Id, nome = m.Nome, descricao = m.Descricao, planos = m.Planos }),
        });
    }

    public sealed record ModalidadeEscolhida(long Id, string? Nome);

    public sealed record ModalidadesRequisicao(IReadOnlyList<ModalidadeEscolhida>? Modalidades);

    private static async Task<IResult> SalvarModalidadesAsync(Guid schoolId, ModalidadesRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var modalidades = (corpo.Modalidades ?? [])
            .Where(m => m.Id > 0)
            .DistinctBy(m => m.Id)
            .ToList();

        var erro = await x.AtualizarAsync(schoolId, new()
        {
            ["modality_ids"] = modalidades.Select(m => m.Id).ToArray(),
            ["modality_names"] = modalidades.Select(m => (m.Nome ?? m.Id.ToString(CultureInfo.InvariantCulture)).Trim()).ToArray(),
        }, ct);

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

    // ── catraca ───────────────────────────────────────────────────────────────

    public sealed record PollingRequisicao(int IntervaloMinutos, string? JanelaInicio, string? JanelaFim);

    /// <summary>Sem cota mensal na Tecnofit: o piso de 5 minutos é para não martelar a API à toa.</summary>
    private static async Task<IResult> SalvarPollingAsync(Guid schoolId, PollingRequisicao corpo, Contexto x, CancellationToken ct)
    {
        if (corpo.IntervaloMinutos is < 5 or > 1440)
        {
            return Erros.Ruim("O intervalo precisa estar entre 5 minutos e 24 horas");
        }

        if (!TimeOnly.TryParseExact(corpo.JanelaInicio, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ini) ||
            !TimeOnly.TryParseExact(corpo.JanelaFim, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fim) ||
            ini >= fim)
        {
            return Erros.Ruim("Janela de horário inválida (use HH:mm, início antes do fim)");
        }

        var erro = await x.AtualizarAsync(schoolId, new()
        {
            ["polling_interval_minutes"] = corpo.IntervaloMinutos,
            ["polling_window_start"] = ini.ToString("HH:mm", CultureInfo.InvariantCulture),
            ["polling_window_end"] = fim.ToString("HH:mm", CultureInfo.InvariantCulture),
        }, ct);

        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    public sealed record Ativacao(bool Ativa);

    /// <summary>Os três liga/desliga: catraca, presença automática, conciliação diária.</summary>
    private static async Task<IResult> Alternar(Guid schoolId, string coluna, Ativacao corpo, Contexto x, CancellationToken ct)
    {
        if (corpo.Ativa)
        {
            var cfg = (await x.Repo.ObterConfigAsync(schoolId, ct)).Valor;
            if (cfg?.TemCredencial != true || cfg.ConnectionOk != true)
            {
                return Erros.Ruim("Teste a conexão com sucesso antes de ligar");
            }

            if (coluna == "reconciliation_active" && cfg.ModalityIds.Length == 0)
            {
                return Erros.Ruim("Marque pelo menos uma modalidade em \"O que é natação\" antes de ligar a conciliação");
            }

            if (coluna == "auto_attendance_active" && !cfg.TurnstileActive)
            {
                return Erros.Ruim("Ligue a leitura da catraca antes da presença automática");
            }
        }

        var campos = new Dictionary<string, object?> { [coluna] = corpo.Ativa };

        // Sem leitura da catraca não há presença automática: desligar uma desliga a outra.
        if (coluna == "turnstile_active" && !corpo.Ativa)
        {
            campos["auto_attendance_active"] = false;
        }

        var erro = await x.AtualizarAsync(schoolId, campos, ct);
        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    /// <summary>Lê a catraca agora — útil na fase de escuta, para não esperar o próximo ciclo.</summary>
    private static async Task<IResult> LerCatracaAgoraAsync(Guid schoolId, ServicoDePollingTecnofit polling, Contexto x, CancellationToken ct)
    {
        var (cfg, erroCfg) = await x.ExigirAsync(schoolId, conexaoOk: true, "ler a catraca", ct);
        if (erroCfg is not null)
        {
            return erroCfg;
        }

        var r = await polling.LerAsync(cfg!, ct);
        return await x.TelaAsync(schoolId, ct, new { ok = r.Ok, erro = r.Erro, lidas = r.Lidas, porStatus = r.PorStatus });
    }

    // ── sincronização ─────────────────────────────────────────────────────────

    public sealed record SincronizacaoRequisicao(bool Aplicar);

    /// <summary>
    /// Carga inicial: <c>aplicar=false</c> é a prévia; <c>aplicar=true</c> aplica. A
    /// rodada roda em SEGUNDO PLANO — ler o contrato de cada aluno leva minutos — e
    /// este endpoint devolve o id dela na hora. A tela acompanha em
    /// <c>GET /sincronizacoes/{id}</c>.
    /// </summary>
    private static async Task<IResult> SincronizarAsync(
        Guid schoolId,
        SincronizacaoRequisicao corpo,
        HttpContext http,
        ServicoDeSincronizacaoTecnofit servico,
        IHostApplicationLifetime vida,
        Contexto x,
        CancellationToken ct)
    {
        var (cfg, erroCfg) = await x.ExigirAsync(schoolId, conexaoOk: true, "sincronizar", ct);
        if (erroCfg is not null)
        {
            return erroCfg;
        }

        if (cfg!.ModalityIds.Length == 0)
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

        var progresso = ServicoDeSincronizacaoTecnofit.Progresso(rodada.Id);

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
