using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaEvo.Api.Endpoints;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Evo;
using AzuliaEvo.Core.Tecnofit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using static AzuliaEvo.Tests.MontarTecnofit;

namespace AzuliaEvo.Tests;

// Nenhum destes testes fala com a Tecnofit nem com o Supabase de verdade: a
// integração foi escrita só pela documentação, e é aqui que cada leitura dela
// fica registrada como comportamento esperado.

public class ClienteTecnofitTests
{
    private const string Login = "/v1/auth/login";

    private static (ClienteTecnofit Cliente, HandlerFalso Handler) Criar(
        Func<HttpRequestMessage, HttpResponseMessage> responder, long? empresa = null, ICofreDeTokens? tokens = null)
    {
        var handler = new HandlerFalso(req => req.RequestUri!.AbsolutePath == Login
            ? HandlerFalso.Json(new { token = "tok-" + Guid.NewGuid().ToString("N")[..6], token_type = "Bearer", expiration_at = "2099-01-01T00:00:00.000Z" })
            : responder(req));

        var cliente = new ClienteTecnofit(
            new HttpClient(handler),
            new CredencialTecnofit(CredencialTecnofit.BaseUrlPadrao, "pk_tf1111111111111111", "sk_tfaaaaaaaaaaaaaaaaaaaaa", empresa),
            new LimitadorTecnofit(TimeProvider.System),
            tokens ?? new CofreDeTokens(),
            TimeProvider.System,
            NullLogger.Instance);
        return (cliente, handler);
    }

    private static HttpResponseMessage Pagina(IEnumerable<object> itens, int paginas = 1) =>
        HandlerFalso.Json(new { data = itens, meta = new { total = 0, page = 1, limit_per_page = 100, pages = paginas, count = 0 } });

    [Fact]
    public async Task Faz_login_e_usa_o_Bearer_devolvido()
    {
        var (cliente, handler) = Criar(_ => Pagina([], 1));

        await cliente.ListarModalidadesAsync(CancellationToken.None);

        Assert.Equal(Login, handler.Pedidos[0].RequestUri!.AbsolutePath);
        Assert.Equal(HttpMethod.Post, handler.Pedidos[0].Method);
        var auth = handler.Pedidos[1].Headers.Authorization!;
        Assert.Equal("Bearer", auth.Scheme);
        Assert.StartsWith("tok-", auth.Parameter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Token_e_reaproveitado_entre_clientes_da_mesma_credencial()
    {
        var tokens = new CofreDeTokens();
        var (a, ha) = Criar(_ => Pagina([]), tokens: tokens);
        var (b, hb) = Criar(_ => Pagina([]), tokens: tokens);

        await a.ListarModalidadesAsync(CancellationToken.None);
        await b.ListarModalidadesAsync(CancellationToken.None);

        Assert.Single(ha.Pedidos, p => p.RequestUri!.AbsolutePath == Login);
        Assert.DoesNotContain(hb.Pedidos, p => p.RequestUri!.AbsolutePath == Login);
    }

    [Fact]
    public async Task Em_401_faz_login_de_novo_uma_vez_so()
    {
        var chamadas = 0;
        var (cliente, handler) = Criar(_ => ++chamadas == 1 ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : Pagina([new { id = 1, name = "Natação" }]));

        var r = await cliente.ListarModalidadesAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(2, handler.Pedidos.Count(p => p.RequestUri!.AbsolutePath == Login));
    }

    [Fact]
    public async Task Login_recusado_diz_para_conferir_a_chave_e_nao_ecoa_o_segredo()
    {
        var handler = new HandlerFalso(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var cliente = new ClienteTecnofit(
            new HttpClient(handler),
            new CredencialTecnofit(CredencialTecnofit.BaseUrlPadrao, "pk_tf1111111111111111", "sk_tfSEGREDO", null),
            new LimitadorTecnofit(TimeProvider.System),
            new CofreDeTokens(),
            TimeProvider.System,
            NullLogger.Instance);

        var r = await cliente.TestarAsync(CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("API_KEY", r.Erro, StringComparison.Ordinal);
        Assert.DoesNotContain("SEGREDO", r.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Em_429_espera_o_Retry_After_e_tenta_de_novo()
    {
        var chamadas = 0;
        var (cliente, _) = Criar(_ =>
        {
            if (++chamadas == 1)
            {
                var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
                return r;
            }

            return Pagina([new { id = 1, name = "Natação" }]);
        });

        var lista = await cliente.ListarModalidadesAsync(CancellationToken.None);

        Assert.True(lista.Ok);
        Assert.Equal(2, chamadas);
    }

    [Fact]
    public async Task Paginacao_segue_meta_pages()
    {
        var (cliente, handler) = Criar(req => req.RequestUri!.Query.Contains("page=1&", StringComparison.Ordinal)
            ? Pagina(Enumerable.Range(1, 100).Select(i => (object)new { id = i, name = "A" }), paginas: 2)
            : Pagina(Enumerable.Range(101, 3).Select(i => (object)new { id = i, name = "A" }), paginas: 2));

        var r = await cliente.ListarClientesAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(103, r.Valor.Count);
        Assert.Equal(2, handler.Pedidos.Count(p => p.RequestUri!.AbsolutePath == "/v1/customers"));
        Assert.Contains("type=customer", handler.Pedidos[1].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pagina_que_falha_no_meio_derruba_a_listagem_inteira()
    {
        var (cliente, _) = Criar(req => req.RequestUri!.Query.Contains("page=1&", StringComparison.Ordinal)
            ? Pagina(Enumerable.Range(1, 100).Select(i => (object)new { id = i, name = "A" }), paginas: 2)
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var r = await cliente.ListarClientesAsync(CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("503", r.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chave_de_rede_manda_X_Company_Id_e_filtra_a_unidade()
    {
        var (cliente, handler) = Criar(
            _ => Pagina([new { id = 1, name = "A", company = new { id = 7 } }, new { id = 2, name = "B", company = new { id = 8 } }]),
            empresa: 7);

        var r = await cliente.ListarClientesAsync(CancellationToken.None);

        Assert.Equal([1L], r.Valor!.Select(c => c.Id!.Value));
        Assert.Equal("7", handler.Pedidos[1].Headers.GetValues("X-Company-Id").Single());
    }

    [Fact]
    public async Task Catraca_pede_turnstile_por_data_com_50_por_pagina()
    {
        var (cliente, handler) = Criar(_ => Pagina([]));

        await cliente.ListarCatracaAsync(new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 6), CancellationToken.None);

        var q = handler.Pedidos[1].RequestUri!.Query;
        Assert.Contains("type=turnstile", q, StringComparison.Ordinal);
        Assert.Contains("startDate=2026-10-05", q, StringComparison.Ordinal);
        Assert.Contains("endDate=2026-10-06", q, StringComparison.Ordinal);
        Assert.Contains("limit=50", q, StringComparison.Ordinal);
    }

    [Fact]
    public void Nome_de_modalidade_numerico_nao_derruba_a_leitura()
    {
        // O OpenAPI declara `modality.name` como integer, com exemplo "PILATES".
        var plano = JsonSerializer.Deserialize<TecnofitPlano>(
            """{"id":1,"name":"X","modality":{"id":6,"name":123}}""", new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Equal("123", plano!.Modality!.Name);
    }

    [Fact]
    public void Erro_nunca_carrega_a_query_string()
    {
        var m = ClienteTecnofit.MensagemDeStatus(HttpStatusCode.UnprocessableEntity, "v1/customers?cpf=12345678900");
        Assert.DoesNotContain("12345678900", m, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("v1/customers/12/contracts?page=2", "/v1/customers/{id}/contracts")]
    [InlineData("v1/customers?page=1", "/v1/customers")]
    [InlineData("/v1/attendances", "/v1/attendances")]
    public void Limitador_conta_o_endpoint_sem_os_ids(string caminho, string modelo) =>
        Assert.Equal(modelo, LimitadorTecnofit.Modelo(caminho));

    [Fact]
    public async Task Limitador_nao_segura_quem_esta_abaixo_do_limite()
    {
        var limitador = new LimitadorTecnofit(TimeProvider.System, porEndpoint: 5, global: 10);
        var inicio = DateTime.UtcNow;

        for (var i = 0; i < 5; i++)
        {
            await limitador.AguardarAsync("v1/customers", CancellationToken.None);
        }

        Assert.True(DateTime.UtcNow - inicio < TimeSpan.FromSeconds(1));
    }
}

public class TecnofitMapeadorTests
{
    private static readonly HashSet<long> Escopo = [PlanoNatacao];

    [Theory]
    [InlineData("active", true)]
    [InlineData("onLeave", true)]
    [InlineData("pendingPayment", true)]
    [InlineData("waitingStart", true)]
    [InlineData("blocked", false)]
    [InlineData("cancelled", false)]
    [InlineData("finished", false)]
    [InlineData("algoNovo", false)] // allowlist: vocabulário novo nunca vira ativo
    public void Situacao_do_contrato_decide_se_e_vigente(string status, bool vigente)
    {
        var aluno = TecnofitMapeador.ParaAluno(Cliente(1), [Contrato(10, status)], Escopo);
        Assert.Equal(vigente, aluno!.Ativo);
    }

    [Fact]
    public void Sem_contrato_de_natacao_nao_e_aluno_da_natacao()
    {
        Assert.Null(TecnofitMapeador.ParaAluno(Cliente(1), [Contrato(10, plano: PlanoMusculacao)], Escopo));
    }

    [Fact]
    public void Prefere_o_contrato_vigente_entre_dois_de_natacao()
    {
        var aluno = TecnofitMapeador.ParaAluno(Cliente(1), [Contrato(10, "finished"), Contrato(11, "active")], Escopo)!;

        Assert.True(aluno.Ativo);
        Assert.Equal(11, aluno.IdMemberMembership);
        Assert.Equal(1, aluno.IdMember); // a pessoa, não o contrato
    }

    [Fact]
    public void Planos_do_escopo_incluem_plano_fora_de_venda()
    {
        var escopo = TecnofitMapeador.PlanosDasModalidades([PlanoDeNatacao(), PlanoDeMusculacao()], [ModalidadeNatacao]);
        Assert.Equal([PlanoNatacao], escopo);
    }

    [Theory]
    [InlineData("cancelled", false)]
    [InlineData("noContract", false)]
    [InlineData("prospect", false)]
    [InlineData("active", true)]
    [InlineData("blocked", true)]
    [InlineData("situacaoNova", true)] // na dúvida, consulta
    public void So_economiza_a_consulta_de_quem_certamente_nao_tem_contrato(string status, bool consulta) =>
        Assert.Equal(consulta, TecnofitMapeador.PodeTerContratoVigente(Cliente(1, status)));

    [Fact]
    public void Telefone_vem_do_contato_do_tipo_celular()
    {
        var fone = TecnofitMapeador.PrimeiroTelefone(
        [
            new TecnofitContato { Type = "email", Contact = "a@b.com" },
            new TecnofitContato { Type = "Celular", Contact = "(41) 99999-0000" },
        ]);

        Assert.Equal("(41) 99999-0000", fone);
    }

    [Fact]
    public void Passagem_le_a_hora_como_esta_escrita()
    {
        var a = TecnofitMapeador.ParaAcesso(Catraca(5, "2026-10-06 08:20:00"))!;

        Assert.Equal(new DateOnly(2026, 10, 6), a.Data);
        Assert.Equal(new TimeOnly(8, 20), a.Hora);
        Assert.Equal("c5|2026-10-06T08:20:00|turnstile", a.Chave);
    }

    [Theory]
    [InlineData("turnstile", VereditoAcesso.Liberado)]
    [InlineData("class", VereditoAcesso.VocabularioDesconhecido)]
    [InlineData("crossfit", VereditoAcesso.VocabularioDesconhecido)]
    [InlineData("qrcode", VereditoAcesso.VocabularioDesconhecido)]
    public void So_check_in_de_catraca_vale_como_chegada(string tipo, VereditoAcesso esperado)
    {
        var a = TecnofitMapeador.ParaAcesso(Catraca(5, "2026-10-06 08:20:00", tipo))!;
        Assert.Equal(esperado, FrequenciasLiberadas.Avaliar(a, out _));
    }
}

public class ServicoDeSincronizacaoTecnofitTests
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly BancoTecnofitFalso _banco = new();
    private readonly TecnofitFalsa _tecnofit = new();
    private readonly ServicoDeSincronizacaoTecnofit _servico;

    public ServicoDeSincronizacaoTecnofitTests()
    {
        _banco.Config = Config(_escola);
        _servico = new ServicoDeSincronizacaoTecnofit(
            _banco,
            new FabricaTecnofitFalsa(_tecnofit),
            new RelogioFixo(new DateTimeOffset(2026, 10, 6, 15, 0, 0, TimeSpan.Zero)),
            NullLogger<ServicoDeSincronizacaoTecnofit>.Instance);
    }

    private PlanoSincronizacao Plano(ResultadoRodada r) => r.Plano ?? throw new InvalidOperationException(r.Mensagem);

    [Fact]
    public async Task Previa_monta_o_plano_sem_escrever_nada()
    {
        var conhecido = Guid.NewGuid();
        _banco.Alunos.Add(Montar.Local(conhecido, 4));
        _tecnofit.Clientes.AddRange([Cliente(1), Cliente(2), Cliente(3, "cancelled"), Cliente(4, "cancelled")]);
        _tecnofit.Contratos[1] = [Contrato(10)];
        _tecnofit.Contratos[2] = [Contrato(20, plano: PlanoMusculacao)];

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Previa, null, CancellationToken.None);
        var plano = Plano(r);

        Assert.Equal("ok", r.Status);
        Assert.Equal([1L], plano.Criar.Select(c => c.Aluno.IdMember));
        Assert.Equal([conhecido], plano.Desativar.Select(d => d.StudentId)); // conhecido e cancelado: sem consulta
        Assert.Equal([1L, 2L], _tecnofit.ContratosConsultados);             // 3 e 4 não gastaram requisição
        Assert.Empty(_banco.Criados);
        Assert.Empty(_banco.Desativados);
        Assert.Equal(TiposRodada.Previa, _banco.RodadasAbertas.Single().Tipo);
    }

    [Fact]
    public async Task Contrato_que_nao_pode_ser_lido_e_Trava_A_nada_se_aplica()
    {
        var mapeado = Guid.NewGuid();
        _banco.Alunos.Add(Montar.Local(mapeado, 2));
        _banco.Mapa[2] = mapeado;
        _tecnofit.Clientes.AddRange([Cliente(1), Cliente(2)]);
        _tecnofit.Contratos[1] = [Contrato(10)];
        _tecnofit.ContratosQueFalham.Add(2);

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("partial", r.Status);
        Assert.Contains("contratos incompletos", r.Mensagem, StringComparison.Ordinal);
        Assert.Empty(_banco.Criados);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Listagem_de_alunos_incompleta_e_Trava_A()
    {
        _tecnofit.FalhaNaListagem = "a Tecnofit está indisponível agora (HTTP 503)";

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("partial", r.Status);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Carga_cria_na_turma_de_espera_com_o_telefone_dos_contatos()
    {
        _tecnofit.Clientes.Add(Cliente(1));
        _tecnofit.Contratos[1] = [Contrato(10)];
        _tecnofit.Contatos[1] = [new TecnofitContato { Type = "celular", Contact = "41999990000" }];

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.CargaInicial, null, CancellationToken.None);

        Assert.Equal("ok", r.Status);
        var criado = Assert.Single(_banco.Criados);
        Assert.Equal("41999990000", criado.Aluno.Telefone);
        Assert.Equal(new DateOnly(2026, 1, 15), criado.DataMatricula);
        Assert.Equal([1L], _banco.Vinculos.Select(v => v.IdCliente));
        Assert.Equal(1, _banco.Chegadas);
    }

    [Fact]
    public async Task Rodada_automatica_que_desativaria_demais_pausa_e_nao_aplica()
    {
        foreach (var id in new long[] { 1, 2, 3 })
        {
            var aluno = Guid.NewGuid();
            _banco.Alunos.Add(Montar.Local(aluno, id));
            _banco.Mapa[id] = aluno;
            _tecnofit.Clientes.Add(Cliente(id));
            _tecnofit.Contratos[id] = [Contrato(id * 10, "cancelled")];
        }

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("paused", r.Status);
        Assert.Empty(_banco.Desativados);
        Assert.Single(_banco.Pausas);
        Assert.NotNull(_banco.Config!.PausedAt);
    }

    [Fact]
    public async Task Parcela_em_aberto_nao_desativa_ninguem()
    {
        var aluno = Guid.NewGuid();
        _banco.Alunos.Add(Montar.Local(aluno, 1));
        _banco.Mapa[1] = aluno;
        _tecnofit.Clientes.Add(Cliente(1));
        _tecnofit.Contratos[1] = [Contrato(10, "pendingPayment")];

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("ok", r.Status);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Sem_modalidade_marcada_nao_roda()
    {
        _banco.Config = _banco.Config! with { ModalityIds = [], ModalityNames = [] };

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Empty(_tecnofit.ContratosConsultados);
    }

    [Fact]
    public async Task Rodada_em_segundo_plano_devolve_o_id_e_fecha_sozinha()
    {
        _tecnofit.Clientes.Add(Cliente(1));
        _tecnofit.Contratos[1] = [Contrato(10)];

        var r = await _servico.IniciarAsync(_escola, ModoRodada.Previa, null, CancellationToken.None);
        Assert.True(r.Ok);

        for (var i = 0; i < 100 && !_banco.RodadasFechadas.ContainsKey(r.Valor); i++)
        {
            await Task.Delay(20);
        }

        var fechada = _banco.RodadasFechadas[r.Valor];
        Assert.Equal("ok", fechada["status"]);
        Assert.Equal(1, fechada["created_count"]);
    }
}

public class CatracaTecnofitTests
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly Guid _aluno = Guid.NewGuid();
    private readonly BancoTecnofitFalso _banco = new();
    private readonly TecnofitFalsa _tecnofit = new();
    private readonly ServicoDePollingTecnofit _polling;

    public CatracaTecnofitTests()
    {
        // 2026-10-06 11:40 UTC = 08:40 em São Paulo.
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 10, 6, 11, 40, 0, TimeSpan.Zero));
        _banco.Config = Config(_escola) with
        {
            TurnstileActive = true,
            AutoAttendanceActive = true,
            LastAttendancesReadUntil = new DateTime(2026, 10, 6, 8, 0, 0),
            TecnofitCompanyId = 1,
            TecnofitCompanyName = "Matriz",
        };
        _banco.AlunosDaCatraca[5] = new AlunoDaCatraca(_aluno, "Ana", true);
        _polling = new ServicoDePollingTecnofit(
            _banco, new FabricaTecnofitFalsa(_tecnofit), new ProcessadorDeAcessoTecnofit(_banco), relogio);
    }

    [Fact]
    public async Task Le_desde_a_marca_com_sobreposicao_e_marca_presenca()
    {
        _tecnofit.Frequencias.AddRange(
        [
            Catraca(5, "2026-10-06 07:30:00"), // antes da marca menos 10 min: já foi lida
            Catraca(5, "2026-10-06 07:55:00"), // na sobreposição
            Catraca(5, "2026-10-06 08:35:00"),
            Catraca(5, "2026-10-06 08:36:00", empresa: "Filial Centro"), // outra unidade da rede
        ]);

        var r = await _polling.LerAsync(_banco.Config!, CancellationToken.None);

        Assert.True(r.Ok, r.Erro);
        Assert.Equal(2, r.Lidas);
        Assert.Equal([new TimeOnly(7, 55), new TimeOnly(8, 35)], _banco.Presencas.Select(p => p.Hora));
        Assert.Equal((new DateOnly(2026, 10, 6), new DateOnly(2026, 10, 6)), _tecnofit.LeiturasDaCatraca.Single());
        Assert.Contains(_banco.AtualizacoesConfig, c => (string?)c.GetValueOrDefault("last_attendances_read_until") == "2026-10-06T08:40:00");
    }

    [Fact]
    public async Task Ler_de_novo_nao_duplica_a_passagem()
    {
        _tecnofit.Frequencias.Add(Catraca(5, "2026-10-06 08:35:00"));

        await _polling.LerAsync(_banco.Config!, CancellationToken.None);
        var r = await _polling.LerAsync(_banco.Config!, CancellationToken.None);

        Assert.Equal(StatusEvento.Duplicado, Assert.Single(r.PorStatus).Key);
        Assert.Single(_banco.Presencas);
    }

    [Fact]
    public async Task Fase_de_escuta_grava_no_log_e_nao_marca_presenca()
    {
        _banco.Config = _banco.Config! with { AutoAttendanceActive = false };
        _tecnofit.Frequencias.Add(Catraca(5, "2026-10-06 08:35:00"));

        await _polling.LerAsync(_banco.Config!, CancellationToken.None);

        Assert.Empty(_banco.Presencas);
        Assert.Contains("escuta", Assert.Single(_banco.Eventos).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cliente_desconhecido_nunca_vira_aluno()
    {
        _tecnofit.Frequencias.Add(Catraca(999, "2026-10-06 08:35:00"));

        await _polling.LerAsync(_banco.Config!, CancellationToken.None);

        Assert.Empty(_banco.Presencas);
        Assert.Empty(_banco.Criados);
        Assert.Equal(StatusEvento.Ignorado, Assert.Single(_banco.Eventos).Status);
    }
}

/// <summary>A API inteira em memória, pelo lado da Tecnofit.</summary>
public sealed class TecnofitApiTests : IDisposable
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly BancoFalso _azulia = new();
    private readonly BancoTecnofitFalso _banco = new();
    private readonly TecnofitFalsa _tecnofit = new();
    private readonly WebApplicationFactory<Program> _fabrica;

    public TecnofitApiTests()
    {
        _azulia.Escola = _azulia.Escola with { IntegrationVendor = "tecnofit" };
        _banco.Config = Config(_escola);

        var usuario = Guid.NewGuid();
        var auth = new HandlerFalso(req =>
            req.Headers.Authorization?.Parameter == "valido"
                ? HandlerFalso.Json(new { id = usuario })
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));

        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("AZULIA_SERVICE_ROLE_KEY", "chave-de-teste");
            b.ConfigureServices(s =>
            {
                s.RemoveAll<RepositorioAzulia>();
                s.RemoveAll<IRepositorioEvo>();
                s.RemoveAll<IRepositorioAlunos>();
                s.RemoveAll<IRepositorioTecnofit>();
                s.RemoveAll<IFabricaClienteTecnofit>();
                s.RemoveAll<ClienteSupabase>();
                s.AddSingleton<IRepositorioEvo>(_azulia);
                s.AddSingleton<IRepositorioAlunos>(_azulia);
                s.AddSingleton<IRepositorioTecnofit>(_banco);
                s.AddSingleton<IFabricaClienteTecnofit>(new FabricaTecnofitFalsa(_tecnofit));
                s.AddSingleton(new ClienteSupabase(new HttpClient(auth), new OpcoesSupabase { Url = "https://sb.teste", ServiceRoleKey = "x" }));
            });
        });
    }

    public void Dispose() => _fabrica.Dispose();

    private HttpClient Http()
    {
        var c = _fabrica.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "valido");
        return c;
    }

    private string Rota(string resto = "") => $"/v1/escolas/{_escola}/tecnofit{resto}";

    [Fact]
    public async Task Tela_nao_devolve_a_chave_nem_o_segredo()
    {
        var r = await Http().GetAsync(Rota());
        var corpo = await r.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain("sk_tf", corpo, StringComparison.Ordinal);
        Assert.DoesNotContain("pk_tf", corpo, StringComparison.Ordinal);
        Assert.Contains("\"configurada\":true", corpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Escola_Tecnofit_nao_abre_a_tela_da_EVO()
    {
        var r = await Http().GetAsync($"/v1/escolas/{_escola}/evo");
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task Escola_EVO_nao_abre_a_tela_da_Tecnofit()
    {
        _azulia.Escola = _azulia.Escola with { IntegrationVendor = "evo" };

        var r = await Http().GetAsync(Rota());

        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Contains("VENDOR_MISMATCH", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chave_e_segredo_trocados_sao_recusados_antes_do_cofre()
    {
        var r = await Http().PutAsJsonAsync(Rota("/credencial"), new { apiKey = "sk_tfaaaaaaaaaaaaaaaaaaaaa", apiSecret = "pk_tf1111111111111111" });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(_banco.Credenciais);
    }

    [Fact]
    public async Task Credencial_vai_para_o_cofre_com_a_unidade()
    {
        var r = await Http().PutAsJsonAsync(
            Rota("/credencial"),
            new { apiKey = "pk_tf1111111111111111", apiSecret = "sk_tfaaaaaaaaaaaaaaaaaaaaa", companyId = 3, companyName = "Matriz" });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(("pk_tf1111111111111111", "sk_tfaaaaaaaaaaaaaaaaaaaaa", (long?)3), Assert.Single(_banco.Credenciais));
    }

    [Fact]
    public async Task Presenca_automatica_exige_a_catraca_ligada()
    {
        var r = await Http().PutAsJsonAsync(Rota("/presenca-automatica"), new { ativa = true });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(_banco.AtualizacoesConfig);
    }

    [Fact]
    public async Task Desligar_a_catraca_desliga_a_presenca_automatica()
    {
        await Http().PutAsJsonAsync(Rota("/catraca"), new { ativa = false });

        var campos = Assert.Single(_banco.AtualizacoesConfig);
        Assert.Equal(false, campos["auto_attendance_active"]);
    }

    [Fact]
    public async Task Previa_roda_em_segundo_plano_e_a_tela_acompanha_ate_o_plano()
    {
        _tecnofit.Clientes.Add(Cliente(1));
        _tecnofit.Contratos[1] = [Contrato(10)];

        var inicio = await Http().PostAsJsonAsync(Rota("/sincronizacoes"), new { aplicar = false });
        Assert.Equal(HttpStatusCode.OK, inicio.StatusCode);
        var id = (await inicio.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("resultado").GetProperty("rodadaId").GetGuid();

        JsonElement rodada = default;
        for (var i = 0; i < 100; i++)
        {
            rodada = await Http().GetFromJsonAsync<JsonElement>(Rota($"/sincronizacoes/{id}"));
            if (rodada.GetProperty("status").GetString() != "running")
            {
                break;
            }

            await Task.Delay(20);
        }

        Assert.Equal("ok", rodada.GetProperty("status").GetString());
        Assert.Equal(1, rodada.GetProperty("plano").GetProperty("toCreate").GetArrayLength());
        Assert.Empty(_banco.Criados);
    }

    [Theory]
    [InlineData("pk_tf1", "", "juntas")]
    [InlineData("sk_tfaaaaaaaa", "pk_tf11111111", "trocadas")]
    [InlineData("pk_tf 111111", "sk_tfaaaaaaaa", "completa")]
    public void Validacao_do_par(string chave, string segredo, string trecho) =>
        Assert.Contains(trecho, EndpointsTecnofit.ValidarPar(chave, segredo), StringComparison.Ordinal);
}
