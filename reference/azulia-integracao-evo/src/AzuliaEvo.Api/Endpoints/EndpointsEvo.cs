using System.Globalization;
using AzuliaEvo.Api.Seguranca;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Catraca;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Api.Endpoints;

/// <summary>
/// Os endpoints que a tela <c>/integracao-evo</c> consome. Um para cada server
/// function de <c>pacto-credencial.functions.ts</c>, mais o que a EVO tem e a Pacto
/// não (plano da API, cota, polling).
/// </summary>
/// <remarks>
/// Todos passam por <see cref="ExigirAdminAzulia"/>. Toda escrita devolve o estado
/// completo da tela, como as funções da Pacto devolvem <c>config</c> — a tela nunca
/// precisa adivinhar o efeito de um clique.
/// </remarks>
public static class EndpointsEvo
{
    public static void MapEndpointsEvo(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var g = app.MapGroup("/v1/escolas/{schoolId:guid}/evo").AddEndpointFilter<ExigirAdminAzulia>();

        g.MapGet("", ObterAsync);
        g.MapPut("/credencial", SalvarCredencialAsync);
        g.MapPost("/unidades", DescobrirUnidadesAsync);
        g.MapPost("/teste", TestarAsync);
        g.MapGet("/grupos-atividade", ListarGruposAsync);
        g.MapPut("/grupos-atividade", SalvarGruposAsync);
        g.MapPut("/plano", SalvarPlanoAsync);
        g.MapPut("/polling", SalvarPollingAsync);
        g.MapPut("/filtro-idade", SalvarFiltroIdadeAsync);
        g.MapPut("/limite-desativacao", SalvarLimiteAsync);
        g.MapPut("/catraca", (Guid schoolId, Ativacao c, Contexto x, CancellationToken ct) => Alternar(schoolId, "turnstile_active", c, x, ct));
        g.MapPut("/presenca-automatica", (Guid schoolId, Ativacao c, Contexto x, CancellationToken ct) => Alternar(schoolId, "auto_attendance_active", c, x, ct));
        g.MapPut("/reconciliacao", (Guid schoolId, Ativacao c, Contexto x, CancellationToken ct) => Alternar(schoolId, "reconciliation_active", c, x, ct));
        g.MapPost("/webhook", GerarWebhookAsync);
        g.MapDelete("/webhook", RevogarWebhookAsync);
        g.MapPost("/sincronizacoes", SincronizarAsync);
        g.MapPost("/retomar", RetomarAsync);
        g.MapPost("/catraca/ler-agora", LerCatracaAgoraAsync);
        g.MapGet("/consumo", AtualizarConsumoAsync);
    }

    /// <summary>As dependências que todo endpoint usa, num pacote só.</summary>
    public sealed class Contexto(IRepositorioEvo evo, IRepositorioAlunos alunos, IFabricaClienteEvo fabrica, TimeProvider tempo)
    {
        public IRepositorioEvo Evo { get; } = evo;

        public IRepositorioAlunos Alunos { get; } = alunos;

        public IFabricaClienteEvo Fabrica { get; } = fabrica;

        public TimeProvider Tempo { get; } = tempo;

        public async Task<IResult> TelaAsync(Guid schoolId, CancellationToken ct, object? extra = null)
        {
            var tela = await TelaEvo.MontarAsync(schoolId, Evo, Alunos, Tempo, ct);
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
            var r = await Evo.AtualizarConfigAsync(schoolId, campos, ct);
            return r.Ok ? null : Erros.Externo(r.Erro);
        }
    }

    // ── leitura ───────────────────────────────────────────────────────────────

    private static Task<IResult> ObterAsync(Guid schoolId, Contexto x, CancellationToken ct) => x.TelaAsync(schoolId, ct);

    // ── credencial ────────────────────────────────────────────────────────────

    public sealed record CredencialRequisicao(string? Dns, string? SecretKey, long? BranchId, string? BranchName);

    /// <summary>
    /// Grava DNS, unidade e secret key. Secret vazia = mantém a que está no cofre
    /// (a tela usa isso quando o admin só corrige o DNS ou a unidade).
    /// </summary>
    private static async Task<IResult> SalvarCredencialAsync(Guid schoolId, CredencialRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var dns = corpo.Dns?.Trim() ?? string.Empty;
        if (dns.Length == 0 || dns.Length > 200 || dns.Contains(' ', StringComparison.Ordinal))
        {
            return Erros.Ruim("Informe o DNS da academia na EVO (sem espaços)");
        }

        var nomeUnidade = corpo.BranchId is null ? null : corpo.BranchName?.Trim();
        var secret = corpo.SecretKey?.Trim() ?? string.Empty;

        if (secret.Length > 0)
        {
            if (secret.Length < 8)
            {
                return Erros.Ruim("A secret key parece curta demais — confira no painel da EVO");
            }

            var r = await x.Evo.GravarCredencialAsync(schoolId, dns, corpo.BranchId, nomeUnidade, secret, ct);
            if (!r.Ok)
            {
                return Erros.Externo(r.Erro);
            }
        }
        else
        {
            var cfg = await x.Evo.ObterConfigAsync(schoolId, ct);
            if (!cfg.Ok)
            {
                return Erros.Externo(cfg.Erro);
            }

            if (cfg.Valor?.SecretId is null)
            {
                return Erros.Ruim("Cadastre a secret key da EVO para continuar");
            }

            // Trocar DNS ou unidade invalida o veredito do teste anterior.
            var erro = await x.AtualizarAsync(schoolId, new()
            {
                ["evo_dns"] = dns,
                ["evo_branch_id"] = corpo.BranchId,
                ["evo_branch_name"] = nomeUnidade,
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

    public sealed record UnidadesRequisicao(string? Dns, string? SecretKey);

    /// <summary>
    /// Lista as unidades que a credencial enxerga, para o admin escolher numa lista
    /// em vez de digitar um código às cegas. Usa a credencial digitada agora (antes
    /// de salvar) ou, sem ela, a do cofre. Devolve só id e nome.
    /// </summary>
    private static async Task<IResult> DescobrirUnidadesAsync(Guid schoolId, UnidadesRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var cfgR = await x.Evo.ObterConfigAsync(schoolId, ct);
        if (!cfgR.Ok)
        {
            return Erros.Externo(cfgR.Erro);
        }

        // A reserva de cota precisa da linha da escola; a primeira descoberta a cria.
        if (cfgR.Valor is null)
        {
            var erro = await x.AtualizarAsync(schoolId, [], ct);
            if (erro is not null)
            {
                return erro;
            }
        }

        var cfg = cfgR.Valor ?? new ConfigEscolaEvo { SchoolId = schoolId };
        var dns = string.IsNullOrWhiteSpace(corpo.Dns) ? cfg.EvoDns : corpo.Dns.Trim();
        if (string.IsNullOrWhiteSpace(dns))
        {
            return Erros.Ruim("Informe o DNS da academia para descobrir as unidades");
        }

        IClienteEvo cliente;
        if (!string.IsNullOrWhiteSpace(corpo.SecretKey))
        {
            // Sem filtro de unidade: queremos justamente ver todas.
            cliente = x.Fabrica.CriarComCredencial(
                schoolId, new CredencialEvo(cfg.ApiBaseUrl, dns, corpo.SecretKey.Trim(), null), cfg.ApiPlan, PrioridadeCota.Essencial);
        }
        else
        {
            var r = await x.Fabrica.CriarAsync(cfg with { EvoDns = dns, EvoBranchId = null }, PrioridadeCota.Essencial, ct);
            if (!r.Ok)
            {
                return Erros.Ruim("Cole a secret key para descobrir as unidades");
            }

            cliente = r.Valor;
        }

        var unidades = await cliente.ListarUnidadesAsync(ct);
        if (!unidades.Ok)
        {
            return Erros.Externo(unidades.Erro);
        }

        return Results.Ok(new { unidades = unidades.Valor.Select(u => new { id = u.Id, nome = u.Nome }) });
    }

    /// <summary>
    /// Testa a credencial contra a EVO. Volta o veredito e quantos ativos vieram numa
    /// página — nunca o corpo da resposta, que carrega dados de aluno.
    /// </summary>
    private static async Task<IResult> TestarAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var cfgR = await x.Evo.ObterConfigAsync(schoolId, ct);
        if (!cfgR.Ok)
        {
            return Erros.Externo(cfgR.Erro);
        }

        if (cfgR.Valor is not { TemCredencial: true } cfg)
        {
            return Erros.Ruim("Cadastre a credencial primeiro");
        }

        var cliente = await x.Fabrica.CriarAsync(cfg, PrioridadeCota.Essencial, ct);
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
            teste.Ok
                ? new { ok = true, alunosVisiveis = teste.Valor, noTeto = teste.Valor >= ClienteEvo.TamanhoPagina }
                : new { ok = false, erro = teste.Erro });
    }

    // ── escopo ────────────────────────────────────────────────────────────────

    /// <summary>O catálogo do picker "O que é natação". A EVO manda no catálogo; o Azulia só guarda a escolha.</summary>
    private static async Task<IResult> ListarGruposAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var cfgR = await x.Evo.ObterConfigAsync(schoolId, ct);
        if (!cfgR.Ok)
        {
            return Erros.Externo(cfgR.Erro);
        }

        if (cfgR.Valor is not { TemCredencial: true } cfg)
        {
            return Erros.Ruim("Cadastre a credencial primeiro");
        }

        if (cfg.ConnectionOk != true)
        {
            return Erros.Ruim("Teste a conexão com sucesso antes de listar os grupos de atividade");
        }

        var cliente = await x.Fabrica.CriarAsync(cfg, PrioridadeCota.Essencial, ct);
        if (!cliente.Ok)
        {
            return Erros.Externo(cliente.Erro);
        }

        var grupos = await cliente.Valor.ListarGruposAsync(ct);
        return grupos.Ok
            ? Results.Ok(new { grupos = grupos.Valor.Select(gr => new { id = gr.Id, nome = gr.Nome, atividades = gr.Atividades }) })
            : Erros.Externo(grupos.Erro);
    }

    public sealed record GrupoEscolhido(long Id, string? Nome);

    public sealed record GruposRequisicao(IReadOnlyList<GrupoEscolhido>? Grupos);

    private static async Task<IResult> SalvarGruposAsync(Guid schoolId, GruposRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var grupos = (corpo.Grupos ?? [])
            .Where(gr => gr.Id > 0)
            .DistinctBy(gr => gr.Id)
            .ToList();

        var erro = await x.AtualizarAsync(schoolId, new()
        {
            ["activity_group_ids"] = grupos.Select(gr => gr.Id).ToArray(),
            ["activity_group_names"] = grupos.Select(gr => (gr.Nome ?? gr.Id.ToString(CultureInfo.InvariantCulture)).Trim()).ToArray(),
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

    // ── plano da API e catraca ────────────────────────────────────────────────

    public sealed record PlanoRequisicao(string? Plano, string? ModoCatraca);

    /// <summary>
    /// O plano que a academia contratou na EVO. Plus não tem webhook: escolher Plus
    /// força o polling. Webhook só no Pro.
    /// </summary>
    private static async Task<IResult> SalvarPlanoAsync(Guid schoolId, PlanoRequisicao corpo, Contexto x, CancellationToken ct)
    {
        var plano = corpo.Plano?.Trim().ToLowerInvariant();
        if (plano is not (PlanosApi.Plus or PlanosApi.Pro))
        {
            return Erros.Ruim("Plano inválido — escolha Plus ou Pro");
        }

        var modo = corpo.ModoCatraca?.Trim().ToLowerInvariant() ?? ModosAcesso.Polling;
        if (modo is not (ModosAcesso.Polling or ModosAcesso.Webhook))
        {
            return Erros.Ruim("Modo da catraca inválido");
        }

        if (plano == PlanosApi.Plus && modo == ModosAcesso.Webhook)
        {
            return Erros.Ruim("O plano Plus da EVO não tem webhook — a catraca é lida por polling");
        }

        var erro = await x.AtualizarAsync(schoolId, new() { ["api_plan"] = plano, ["access_mode"] = modo }, ct);
        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    public sealed record PollingRequisicao(int IntervaloMinutos, string? JanelaInicio, string? JanelaFim);

    private static async Task<IResult> SalvarPollingAsync(Guid schoolId, PollingRequisicao corpo, Contexto x, CancellationToken ct)
    {
        if (corpo.IntervaloMinutos is < 15 or > 1440)
        {
            return Erros.Ruim("O intervalo precisa estar entre 15 minutos e 24 horas");
        }

        if (!TimeOnly.TryParseExact(corpo.JanelaInicio, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ini) ||
            !TimeOnly.TryParseExact(corpo.JanelaFim, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fim) ||
            ini >= fim)
        {
            return Erros.Ruim("Janela de horário inválida (use HH:mm, início antes do fim)");
        }

        // No Plus, recusar uma configuração que sozinha já estoura a cota do dia.
        var cfg = (await x.Evo.ObterConfigAsync(schoolId, ct)).Valor ?? new ConfigEscolaEvo { SchoolId = schoolId };
        var simulada = cfg with { PollingIntervalMinutes = corpo.IntervaloMinutos, PollingWindowStart = ini, PollingWindowEnd = fim };
        var porDia = TelaEvo.EstimarPollingPorDia(simulada);
        if (cfg.ApiPlan == PlanosApi.Plus && porDia * 30 > 850)
        {
            return Erros.Ruim(
                $"Essa configuração faz {porDia} leituras por dia (~{porDia * 30}/mês) e passa da cota do plano Plus " +
                "reservada para a catraca (850/mês). Aumente o intervalo ou encurte a janela.");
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
            var cfg = (await x.Evo.ObterConfigAsync(schoolId, ct)).Valor;
            if (cfg?.TemCredencial != true || cfg.ConnectionOk != true)
            {
                return Erros.Ruim("Teste a conexão com sucesso antes de ligar");
            }

            if (coluna == "reconciliation_active" && cfg.ActivityGroupIds.Length == 0)
            {
                return Erros.Ruim("Marque pelo menos um grupo de atividade em \"O que é natação\" antes de ligar a conciliação");
            }
        }

        var erro = await x.AtualizarAsync(schoolId, new() { [coluna] = corpo.Ativa }, ct);
        return erro ?? await x.TelaAsync(schoolId, ct);
    }

    // ── webhook (plano Pro) ───────────────────────────────────────────────────

    public sealed record WebhookRequisicao(bool Rotacionar, bool RegistrarNaEvo, string? EventType);

    /// <summary>
    /// Gera (ou rotaciona) o token do webhook. A URL completa volta UMA vez. Na
    /// rotação o anterior ganha 48 h de graça. Opcionalmente já registra a URL na
    /// EVO — o único momento em que temos o token em claro para isso.
    /// </summary>
    private static async Task<IResult> GerarWebhookAsync(
        Guid schoolId, WebhookRequisicao corpo, HttpContext http, Contexto x, IConfiguration config, CancellationToken ct)
    {
        var cfgR = await x.Evo.ObterConfigAsync(schoolId, ct);
        if (!cfgR.Ok)
        {
            return Erros.Externo(cfgR.Erro);
        }

        if (cfgR.Valor is not { TemCredencial: true, ConnectionOk: true } cfg)
        {
            return Erros.Ruim("Teste a conexão com sucesso antes de gerar a URL");
        }

        if (cfg.ApiPlan != PlanosApi.Pro)
        {
            return Erros.Ruim("Webhook é recurso do plano Pro da API EVO — no Plus a catraca é lida por polling");
        }

        var baseUrl = (config["API_PUBLIC_BASE_URL"] ?? string.Empty).TrimEnd('/');
        if (baseUrl.Length == 0)
        {
            return Erros.Status(StatusCodes.Status500InternalServerError, "API_PUBLIC_BASE_URL não configurada no servidor");
        }

        var agora = x.Tempo.GetUtcNow();
        var vivos = await x.Evo.ListarTokensVivosAsync(schoolId, ct);

        var revogar = new Dictionary<string, object?> { ["revoked_at"] = agora, ["grace_until"] = null };
        Resultado<Nada> r;
        if (corpo.Rotacionar)
        {
            // Quem JÁ estava em graça (de uma rotação anterior) sai agora; só o vigente
            // ganha as 48 h. Sem isto, rotacionar de novo daria mais 48 h a um token
            // antigo cuja graça já tinha vencido — ressuscitando-o.
            r = await x.Evo.AtualizarTokensVivosAsync(schoolId, revogar, ct, "grace_until=not.is.null");
            if (r.Ok)
            {
                r = await x.Evo.AtualizarTokensVivosAsync(
                    schoolId,
                    new Dictionary<string, object?> { ["grace_until"] = agora + TokensWebhook.GracaRotacao },
                    ct,
                    "grace_until=is.null");
            }
        }
        else
        {
            r = await x.Evo.AtualizarTokensVivosAsync(schoolId, revogar, ct);
        }

        if (!r.Ok)
        {
            return Erros.Externo(r.Erro);
        }

        var token = TokensWebhook.Novo();
        var inserido = await x.Evo.InserirTokenAsync(
            schoolId, TokensWebhook.Sha256(token), TokensWebhook.PrefixoExibido(token), http.Chamador().UserId, ct);
        if (!inserido.Ok)
        {
            return Erros.Externo(inserido.Erro);
        }

        var url = $"{baseUrl}/webhooks/evo/{token}";
        string? avisoEvo = null;

        // O tipo de evento da catraca NÃO está documentado pela EVO (o swagger só
        // cita NewSale, CreateMember, AlterMember). Não chutamos: sem tipo
        // informado, a URL é gerada e o admin a cadastra no painel da EVO.
        if (corpo.RegistrarNaEvo && string.IsNullOrWhiteSpace(corpo.EventType))
        {
            avisoEvo = "Informe o tipo de evento para registrar na EVO automaticamente, ou cadastre a URL no painel da EVO.";
        }
        else if (corpo.RegistrarNaEvo)
        {
            var evento = corpo.EventType!.Trim();
            var cliente = await x.Fabrica.CriarAsync(cfg, PrioridadeCota.Essencial, ct);
            var reg = cliente.Ok ? await cliente.Valor.RegistrarWebhookAsync(evento, url, ct) : cliente.PropagarFalha<long?>();

            if (reg.Ok)
            {
                await x.Evo.AtualizarTokenAsync(inserido.Valor.Id, new Dictionary<string, object?> { ["evo_webhook_id"] = reg.Valor }, ct);
            }
            else
            {
                avisoEvo = "A URL foi gerada, mas a EVO recusou o registro automático: " + reg.Erro +
                           ". Cadastre a URL manualmente no painel da EVO.";
            }
        }

        // Na primeira geração, o token antigo saiu sem graça: tirar o webhook dele da EVO.
        if (!corpo.Rotacionar && vivos.Ok)
        {
            await RemoverDaEvoAsync(cfg, vivos.Valor, x, ct);
        }

        var erro = await x.AtualizarAsync(schoolId, new() { ["access_mode"] = ModosAcesso.Webhook }, ct);
        return erro ?? await x.TelaAsync(schoolId, ct, new { url, avisoEvo });
    }

    /// <summary>Derruba o webhook na hora, sem graça — o botão de quem suspeita de vazamento.</summary>
    private static async Task<IResult> RevogarWebhookAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var vivos = await x.Evo.ListarTokensVivosAsync(schoolId, ct);
        var r = await x.Evo.AtualizarTokensVivosAsync(
            schoolId, new Dictionary<string, object?> { ["revoked_at"] = x.Tempo.GetUtcNow(), ["grace_until"] = null }, ct);
        if (!r.Ok)
        {
            return Erros.Externo(r.Erro);
        }

        if (vivos.Ok && (await x.Evo.ObterConfigAsync(schoolId, ct)).Valor is { TemCredencial: true } cfg)
        {
            await RemoverDaEvoAsync(cfg, vivos.Valor, x, ct);
        }

        return await x.TelaAsync(schoolId, ct);
    }

    private static async Task RemoverDaEvoAsync(ConfigEscolaEvo cfg, IEnumerable<TokenWebhook> tokens, Contexto x, CancellationToken ct)
    {
        var ids = tokens.Select(t => t.EvoWebhookId).OfType<long>().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var cliente = await x.Fabrica.CriarAsync(cfg, PrioridadeCota.Essencial, ct);
        if (!cliente.Ok)
        {
            return;
        }

        foreach (var id in ids)
        {
            await cliente.Valor.RemoverWebhookAsync(id, ct);
        }
    }

    // ── sincronização ─────────────────────────────────────────────────────────

    public sealed record SincronizacaoRequisicao(bool Aplicar);

    /// <summary>
    /// Carga inicial: <c>aplicar=false</c> é a prévia (os quatro baldes, nada escrito);
    /// <c>aplicar=true</c> aplica — o admin só chega aqui depois de ver a prévia.
    /// </summary>
    private static async Task<IResult> SincronizarAsync(
        Guid schoolId, SincronizacaoRequisicao corpo, HttpContext http, ServicoDeSincronizacao servico, Contexto x, CancellationToken ct)
    {
        var modo = corpo.Aplicar ? ModoRodada.CargaInicial : ModoRodada.Previa;
        var r = await servico.ExecutarAsync(schoolId, modo, http.Chamador().UserId, ct);

        return await x.TelaAsync(schoolId, ct, new
        {
            status = r.Status,
            aplicada = r.Aplicada,
            mensagem = r.Mensagem,
            erros = r.Erros,
            requisicoes = r.Requisicoes,
            plano = r.Plano is null ? null : ResumoDoPlano.De(r.Plano),
        });
    }

    /// <summary>
    /// Sai da pausa da Trava B. Só limpa o estado: a próxima rodada recalcula do
    /// zero e, se o volume continuar anômalo, pausa de novo. Não existe "retomar e aplicar".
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

    /// <summary>Lê a catraca agora — útil na fase de escuta, para não esperar o próximo ciclo.</summary>
    private static async Task<IResult> LerCatracaAgoraAsync(Guid schoolId, ServicoDePolling polling, Contexto x, CancellationToken ct)
    {
        var cfgR = await x.Evo.ObterConfigAsync(schoolId, ct);
        if (!cfgR.Ok)
        {
            return Erros.Externo(cfgR.Erro);
        }

        if (cfgR.Valor is not { TemCredencial: true, ConnectionOk: true } cfg)
        {
            return Erros.Ruim("Teste a conexão com sucesso antes de ler a catraca");
        }

        var r = await polling.LerAsync(cfg, PrioridadeCota.Essencial, ct);
        return await x.TelaAsync(schoolId, ct, new { ok = r.Ok, erro = r.Erro, lidas = r.Lidas, porStatus = r.PorStatus });
    }

    /// <summary>O número oficial de requisições do mês, direto da EVO. Custa uma requisição.</summary>
    private static async Task<IResult> AtualizarConsumoAsync(Guid schoolId, Contexto x, CancellationToken ct)
    {
        var cfgR = await x.Evo.ObterConfigAsync(schoolId, ct);
        if (cfgR.Valor is not { TemCredencial: true } cfg)
        {
            return Erros.Ruim("Cadastre a credencial primeiro");
        }

        var cliente = await x.Fabrica.CriarAsync(cfg, PrioridadeCota.Essencial, ct);
        var consumo = cliente.Ok ? await cliente.Valor.ConsumoAsync(ct) : cliente.PropagarFalha<EvoConsumo>();
        if (!consumo.Ok)
        {
            return Erros.Externo(consumo.Erro);
        }

        var erro = await x.AtualizarAsync(schoolId, new()
        {
            ["api_usage_hits"] = consumo.Valor.Requisicoes,
            ["api_usage_checked_at"] = x.Tempo.GetUtcNow(),
        }, ct);

        return erro ?? await x.TelaAsync(schoolId, ct, new { requisicoes = consumo.Valor.Requisicoes, custo = consumo.Valor.Custo });
    }
}
