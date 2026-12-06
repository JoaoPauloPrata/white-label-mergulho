using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaEvo.Api.Endpoints;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Evo;
using AzuliaEvo.Core.NextFit;
using AzuliaEvo.Core.Tecnofit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using static AzuliaEvo.Tests.MontarNextFit;

namespace AzuliaEvo.Tests;

// Nenhum destes testes fala com a Next Fit nem com o Supabase de verdade: a
// integração foi escrita só pelo swagger, e é aqui que cada leitura dele fica
// registrada como comportamento esperado.

public class ClienteNextFitTests
{
    private static (ClienteNextFit Cliente, HandlerFalso Handler) Criar(
        Func<HttpRequestMessage, HttpResponseMessage> responder, string baseUrl = CredencialNextFit.BaseUrlPadrao)
    {
        var handler = new HandlerFalso(responder);
        var cliente = new ClienteNextFit(
            new HttpClient(handler),
            new CredencialNextFit(baseUrl, Chave),
            TimeProvider.System,
            NullLogger.Instance);
        return (cliente, handler);
    }

    private static HttpResponseMessage Pagina(IEnumerable<object> itens, bool proxima) =>
        HandlerFalso.Json(new { items = itens, temProximaPagina = proxima });

    private static IEnumerable<object> Pessoas(int de, int quantos) =>
        Enumerable.Range(de, quantos).Select(i => (object)new { id = i, nome = "A" });

    [Fact]
    public async Task Manda_a_Api_Key_no_cabecalho_e_a_versao_no_caminho()
    {
        var (cliente, handler) = Criar(_ => Pagina([], false));

        await cliente.ListarClientesAsync(CancellationToken.None);

        var pedido = Assert.Single(handler.Pedidos);
        Assert.Equal(Chave, pedido.Headers.GetValues("X-Api-Key").Single());
        Assert.Equal("/api/v1/Pessoa/GetClientes", pedido.RequestUri!.AbsolutePath);
        Assert.Contains("Skip=0&Take=100", pedido.RequestUri.Query, StringComparison.Ordinal);
        Assert.Null(pedido.Headers.Authorization);
    }

    [Fact]
    public async Task Paginacao_segue_temProximaPagina()
    {
        var (cliente, handler) = Criar(req => req.RequestUri!.Query.Contains("Skip=0&", StringComparison.Ordinal)
            ? Pagina(Pessoas(1, 100), proxima: true)
            : Pagina(Pessoas(101, 3), proxima: false));

        var r = await cliente.ListarClientesAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(103, r.Valor.Count);
        Assert.Equal(2, handler.Pedidos.Count);
        Assert.Contains("Skip=100&Take=100", handler.Pedidos[1].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_temProximaPagina_a_pagina_incompleta_encerra()
    {
        var (cliente, handler) = Criar(_ => HandlerFalso.Json(new { items = Pessoas(1, 7) }));

        var r = await cliente.ListarClientesAsync(CancellationToken.None);

        Assert.Equal(7, r.Valor!.Count);
        Assert.Single(handler.Pedidos);
    }

    [Fact]
    public async Task Pagina_que_falha_no_meio_derruba_a_listagem_inteira()
    {
        var (cliente, _) = Criar(req => req.RequestUri!.Query.Contains("Skip=0&", StringComparison.Ordinal)
            ? Pagina(Pessoas(1, 100), proxima: true)
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var r = await cliente.ListarContratosAsync(CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("503", r.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Formato_inesperado_e_falha_nao_lista_vazia()
    {
        var (cliente, _) = Criar(_ => HandlerFalso.Json(new { items = "nada" }));

        var r = await cliente.ListarContratosAsync(CancellationToken.None);

        Assert.False(r.Ok);
    }

    [Fact]
    public async Task Chave_recusada_diz_para_conferir_e_nao_ecoa_a_chave()
    {
        var (cliente, _) = Criar(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var r = await cliente.TestarAsync(CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("401", r.Erro, StringComparison.Ordinal);
        Assert.DoesNotContain(Chave, r.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Em_429_espera_o_Retry_After_e_tenta_de_novo()
    {
        var chamadas = 0;
        var (cliente, _) = Criar(_ =>
        {
            if (chamadas++ == 0)
            {
                var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(10));
                return r;
            }

            return Pagina(Pessoas(1, 1), false);
        });

        var lista = await cliente.ListarClientesAsync(CancellationToken.None);

        Assert.True(lista.Ok);
        Assert.Equal(2, chamadas);
    }

    [Fact]
    public async Task Teste_conta_so_os_clientes_ativos()
    {
        var (cliente, handler) = Criar(_ => Pagina(Pessoas(1, 42), false));

        var r = await cliente.TestarAsync(CancellationToken.None);

        Assert.Equal(42, r.Valor);
        Assert.Contains("Inativo=false", handler.Pedidos[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Planos_vem_ativos_e_inativos_com_o_inativo_marcado()
    {
        var (cliente, _) = Criar(req => req.RequestUri!.Query.Contains("Inativo=true", StringComparison.Ordinal)
            ? Pagina([new { id = 7, descricao = "NATAÇÃO ANTIGA" }, new { id = 60, descricao = "NATAÇÃO" }], false)
            : Pagina([new { id = 60, descricao = "NATAÇÃO" }, new { id = 90, descricao = "MUSCULAÇÃO" }], false));

        var r = await cliente.ListarPlanosAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal([90L, 60L, 7L], r.Valor.Select(p => p.Id)); // ativos primeiro, por nome; 60 não se repete
        Assert.True(r.Valor.Single(p => p.Id == 7).Inativo);
        Assert.False(r.Valor.Single(p => p.Id == 60).Inativo);
    }

    [Fact]
    public async Task Endereco_fora_da_Next_Fit_nao_recebe_a_chave()
    {
        var (cliente, handler) = Criar(_ => Pagina([], false), baseUrl: "https://atacante.com");

        var r = await cliente.TestarAsync(CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Empty(handler.Pedidos);
    }

    [Theory]
    [InlineData("https://api.nextfit.com.br", true)]
    [InlineData("https://nextfit.com.br", true)]
    [InlineData("http://api.nextfit.com.br", false)]
    [InlineData("https://api.nextfit.com.br.atacante.com", false)]
    [InlineData("https://nextfit.com.br@atacante.com", false)]
    [InlineData("https://api.nextfit.com.br/outro", false)]
    [InlineData("https://api.nextfit.com.br:8443", false)]
    [InlineData("api.nextfit.com.br", false)]
    public void Host_permitido(string url, bool esperado) =>
        Assert.Equal(esperado, CredencialNextFit.HostPermitido(url));

    [Fact]
    public void Endereco_e_gravado_no_formato_do_CHECK() =>
        Assert.Equal("https://api.nextfit.com.br", CredencialNextFit.Normalizar(" https://API.NextFit.com.br/ "));

    [Fact]
    public void Erro_nunca_carrega_a_query_string() =>
        Assert.DoesNotContain("Cpf", ClienteNextFit.MensagemDeStatus(HttpStatusCode.BadRequest, "api/v1/Pessoa/GetClientes?Cpf=123"),
            StringComparison.Ordinal);

    [Fact]
    public void Enum_numerico_nao_derruba_a_leitura()
    {
        var c = JsonSerializer.Deserialize<NextFitContratoCliente>(
            """{"id":1,"codigoCliente":2,"codigoContratoBase":60,"status":0,"dataInicio":"2026-01-15T00:00:00"}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal("0", c.Status);
        Assert.False(NextFitMapeador.Vigente(c)); // fora da allowlist: não conta
    }
}

public class NextFitMapeadorTests
{
    private static readonly HashSet<long> Escopo = [PlanoNatacao];

    private static AlunoEvo? Aluno(NextFitPessoa p, params NextFitContratoCliente[] contratos) =>
        NextFitMapeador.ParaAluno(p, NextFitMapeador.ContratosPorCliente(contratos, Escopo).GetValueOrDefault(p.Id ?? 0) ?? []);

    [Theory]
    [InlineData("Ativo", true)]
    [InlineData("Suspenso", true)]
    [InlineData("Agendado", true)]
    [InlineData("Bloqueado", false)]
    [InlineData("Cancelado", false)]
    [InlineData("Encerrado", false)]
    [InlineData("Erro", false)]
    [InlineData("Inventado", false)]
    public void Situacoes_vigentes_sao_allowlist(string status, bool vigente) =>
        Assert.Equal(vigente, Aluno(Cliente(1), Contrato(10, 1, status))!.Ativo);

    [Fact]
    public void Sem_contrato_no_plano_marcado_nao_e_aluno_da_natacao() =>
        Assert.Null(Aluno(Cliente(1), Contrato(10, 1, plano: PlanoMusculacao)));

    [Fact]
    public void Prefere_o_contrato_vigente_entre_dois_de_natacao()
    {
        var a = Aluno(
            Cliente(1),
            Contrato(10, 1, "Encerrado", inicio: "2026-06-01T00:00:00"),
            Contrato(11, 1, "Ativo", inicio: "2026-01-15T00:00:00"))!;

        Assert.True(a.Ativo);
        Assert.Equal(11L, a.IdMemberMembership);
        Assert.Equal(new DateOnly(2026, 1, 15), a.InicioContrato);
    }

    [Fact]
    public void Sem_vigente_le_o_mais_recente()
    {
        var a = Aluno(
            Cliente(1),
            Contrato(10, 1, "Cancelado", inicio: "2025-01-01T00:00:00"),
            Contrato(11, 1, "Encerrado", inicio: "2026-01-01T00:00:00"))!;

        Assert.False(a.Ativo);
        Assert.Equal(11L, a.IdMemberMembership);
    }

    [Fact]
    public void Identidade_e_a_pessoa_e_a_data_e_lida_como_esta_escrita()
    {
        var a = Aluno(Cliente(5, nascimento: "2018-05-10T23:30:00-03:00"), Contrato(10, 5))!;

        Assert.Equal(5L, a.IdMember);
        Assert.Equal(new DateOnly(2018, 5, 10), a.Nascimento); // nada de virar dia 11 em UTC
        Assert.Equal("F", a.Sexo);
    }

    [Fact]
    public void Sem_responsavel_e_telefone_junta_ddd_e_numero()
    {
        var a = Aluno(Cliente(1) with { CodigoClienteResponsavel = 99 }, Contrato(10, 1))!;

        Assert.Null(a.ResponsavelNome);
        Assert.Equal("31999990000", a.Telefone);
    }

    [Theory]
    [InlineData("31", "99999-0000", "31999990000")]
    [InlineData(null, "(31) 99999-0000", "31999990000")]
    [InlineData("", "99999-0000", null)]
    [InlineData("31", "", null)]
    public void Telefone(string? ddd, string? fone, string? esperado) =>
        Assert.Equal(esperado, NextFitMapeador.Telefone(ddd, fone));

    [Fact]
    public void Pessoa_sem_id_ou_nome_nao_vira_aluno()
    {
        Assert.Null(Aluno(Cliente(1) with { Nome = " " }, Contrato(10, 1)));
        Assert.Null(NextFitMapeador.ParaAluno(new NextFitPessoa { Nome = "X" }, [Contrato(10, 0)]));
    }
}

public class ServicoDeSincronizacaoNextFitTests
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly BancoNextFitFalso _banco = new();
    private readonly NextFitFalsa _nextFit = new();
    private readonly ServicoDeSincronizacaoNextFit _servico;

    public ServicoDeSincronizacaoNextFitTests()
    {
        _banco.Config = Config(_escola);
        _servico = new ServicoDeSincronizacaoNextFit(
            _banco,
            new FabricaNextFitFalsa(_nextFit),
            new RelogioFixo(new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero)),
            NullLogger<ServicoDeSincronizacaoNextFit>.Instance);
    }

    private static PlanoSincronizacao Plano(ResultadoRodada r) => r.Plano ?? throw new InvalidOperationException(r.Mensagem);

    [Fact]
    public async Task Previa_monta_o_plano_sem_escrever_nada()
    {
        var conhecido = Guid.NewGuid();
        _banco.Alunos.Add(Montar.Local(conhecido, 4));
        _banco.Mapa[4] = conhecido;
        _nextFit.Clientes.AddRange([Cliente(1), Cliente(2), Cliente(4)]);
        _nextFit.Contratos.AddRange(
        [
            Contrato(10, 1),
            Contrato(20, 2, plano: PlanoMusculacao),
            Contrato(40, 4, "Cancelado"),
        ]);

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Previa, null, CancellationToken.None);
        var plano = Plano(r);

        Assert.Equal("ok", r.Status);
        Assert.Equal([1L], plano.Criar.Select(c => c.Aluno.IdMember));
        Assert.Equal([conhecido], plano.Desativar.Select(d => d.StudentId));
        Assert.Equal(2, _nextFit.RequisicoesFeitas); // contratos + clientes, nada por aluno
        Assert.Empty(_banco.Criados);
        Assert.Empty(_banco.Desativados);
        Assert.Equal(TiposRodada.Previa, _banco.RodadasAbertas.Single().Tipo);
    }

    [Fact]
    public async Task Contratos_incompletos_e_Trava_A_nada_se_aplica()
    {
        _nextFit.FalhaNosContratos = "a Next Fit está indisponível agora (HTTP 503)";

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.CargaInicial, null, CancellationToken.None);

        Assert.Equal("partial", r.Status);
        Assert.Empty(_banco.Criados);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Clientes_incompletos_e_Trava_A_nada_se_aplica()
    {
        var aluno = Guid.NewGuid();
        _banco.Alunos.Add(Montar.Local(aluno, 1));
        _banco.Mapa[1] = aluno;
        _nextFit.Contratos.Add(Contrato(10, 1));
        _nextFit.FalhaNosClientes = "a Next Fit está indisponível agora (HTTP 503)";

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("partial", r.Status);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Nenhum_contrato_nos_planos_marcados_para_antes_de_desativar_a_escola()
    {
        var aluno = Guid.NewGuid();
        _banco.Alunos.Add(Montar.Local(aluno, 1));
        _banco.Mapa[1] = aluno;
        _nextFit.Clientes.Add(Cliente(1));
        _nextFit.Contratos.Add(Contrato(10, 1, plano: PlanoMusculacao));

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Carga_cria_na_turma_de_espera_com_o_placeholder_de_responsavel_e_vincula()
    {
        _nextFit.Clientes.Add(Cliente(1));
        _nextFit.Contratos.Add(Contrato(10, 1));

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.CargaInicial, null, CancellationToken.None);

        Assert.Equal("ok", r.Status);
        var criado = Assert.Single(_banco.Criados);
        Assert.Null(criado.Aluno.ResponsavelNome);
        Assert.Equal("31999990000", criado.Aluno.Telefone);
        Assert.Equal(1L, Assert.Single(_banco.Vinculos).IdCliente);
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
            _nextFit.Clientes.Add(Cliente(id));
            _nextFit.Contratos.Add(Contrato(id * 10, id, "Cancelado"));
        }

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("paused", r.Status);
        Assert.Empty(_banco.Desativados);
        Assert.Single(_banco.Pausas);
        Assert.NotNull(_banco.Config!.PausedAt);
    }

    [Fact]
    public async Task Contrato_suspenso_nao_desativa_ninguem()
    {
        var aluno = Guid.NewGuid();
        _banco.Alunos.Add(Montar.Local(aluno, 1));
        _banco.Mapa[1] = aluno;
        _nextFit.Clientes.Add(Cliente(1));
        _nextFit.Contratos.Add(Contrato(10, 1, "Suspenso"));

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("ok", r.Status);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Sem_plano_marcado_nao_roda()
    {
        _banco.Config = _banco.Config! with { ContractBaseIds = [], ContractBaseNames = [] };

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Equal(0, _nextFit.RequisicoesFeitas);
    }

    [Fact]
    public async Task Pausada_so_roda_previa()
    {
        _banco.Config = _banco.Config! with { PausedAt = DateTimeOffset.UtcNow };

        var r = await _servico.ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Empty(_banco.RodadasAbertas);
    }

    [Fact]
    public async Task Rodada_em_segundo_plano_devolve_o_id_e_fecha_sozinha()
    {
        _nextFit.Clientes.Add(Cliente(1));
        _nextFit.Contratos.Add(Contrato(10, 1));

        var r = await _servico.IniciarAsync(_escola, ModoRodada.Previa, null, CancellationToken.None);
        Assert.True(r.Ok);

        for (var i = 0; i < 100 && !_banco.RodadasFechadas.ContainsKey(r.Valor); i++)
        {
            await Task.Delay(20);
        }

        var fechada = _banco.RodadasFechadas[r.Valor];
        Assert.Equal("ok", fechada["status"]);
        Assert.Equal(1, fechada["created_count"]);
        Assert.Equal(2, fechada["api_calls"]);
    }
}

/// <summary>A API inteira em memória, pelo lado da Next Fit.</summary>
public sealed class NextFitApiTests : IDisposable
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly BancoFalso _azulia = new();
    private readonly BancoNextFitFalso _banco = new();
    private readonly NextFitFalsa _nextFit = new();
    private readonly WebApplicationFactory<Program> _fabrica;

    public NextFitApiTests()
    {
        _azulia.Escola = _azulia.Escola with { IntegrationVendor = "nextfit" };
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
                s.RemoveAll<IRepositorioNextFit>();
                s.RemoveAll<IFabricaClienteNextFit>();
                s.RemoveAll<ClienteSupabase>();
                s.AddSingleton<IRepositorioEvo>(_azulia);
                s.AddSingleton<IRepositorioAlunos>(_azulia);
                s.AddSingleton<IRepositorioTecnofit>(new BancoTecnofitFalso());
                s.AddSingleton<IRepositorioNextFit>(_banco);
                s.AddSingleton<IFabricaClienteNextFit>(new FabricaNextFitFalsa(_nextFit));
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

    private string Rota(string resto = "") => $"/v1/escolas/{_escola}/nextfit{resto}";

    [Fact]
    public async Task Tela_nao_devolve_a_chave()
    {
        var r = await Http().GetAsync(Rota());
        var corpo = await r.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain(Chave, corpo, StringComparison.Ordinal);
        Assert.Contains("\"configurada\":true", corpo, StringComparison.Ordinal);
        Assert.Contains("NATAÇÃO KIDS MENSAL", corpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Escola_EVO_nao_abre_a_tela_da_Next_Fit()
    {
        _azulia.Escola = _azulia.Escola with { IntegrationVendor = "evo" };

        var r = await Http().GetAsync(Rota());

        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Contains("VENDOR_MISMATCH", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Escola_Next_Fit_nao_abre_a_tela_da_Tecnofit()
    {
        var r = await Http().GetAsync($"/v1/escolas/{_escola}/tecnofit");
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task Credencial_vai_para_o_cofre_com_o_endereco()
    {
        var r = await Http().PutAsJsonAsync(Rota("/credencial"), new { apiKey = Chave, apiBaseUrl = "https://api.nextfit.com.br/" });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal((Chave, "https://api.nextfit.com.br"), Assert.Single(_banco.Credenciais));
    }

    [Fact]
    public async Task Endereco_fora_da_Next_Fit_e_recusado_antes_do_cofre()
    {
        var r = await Http().PutAsJsonAsync(Rota("/credencial"), new { apiKey = Chave, apiBaseUrl = "https://atacante.com" });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(_banco.Credenciais);
    }

    [Fact]
    public async Task So_trocar_o_endereco_invalida_o_teste()
    {
        var r = await Http().PutAsJsonAsync(Rota("/credencial"), new { apiKey = "", apiBaseUrl = "https://app.nextfit.com.br" });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Empty(_banco.Credenciais);
        var campos = Assert.Single(_banco.AtualizacoesConfig);
        Assert.Equal("https://app.nextfit.com.br", campos["api_base_url"]);
        Assert.Null(campos["connection_ok"]);
    }

    [Fact]
    public async Task Catalogo_lista_os_planos_com_o_inativo_marcado()
    {
        _nextFit.Planos.Add(new NextFitPlanoCatalogo(7, "NATAÇÃO ANTIGA", true));

        var r = await Http().GetFromJsonAsync<JsonElement>(Rota("/planos"));

        var planos = r.GetProperty("planos").EnumerateArray().ToList();
        Assert.Equal(3, planos.Count);
        Assert.True(planos.Single(p => p.GetProperty("id").GetInt64() == 7).GetProperty("inativo").GetBoolean());
    }

    [Fact]
    public async Task Salvar_planos_grava_ids_e_nomes_juntos()
    {
        await Http().PutAsJsonAsync(Rota("/planos"), new { planos = new[] { new { id = 60, nome = "NATAÇÃO" }, new { id = 60, nome = "dup" } } });

        var campos = Assert.Single(_banco.AtualizacoesConfig);
        Assert.Equal(new long[] { 60 }, campos["contract_base_ids"]);
        Assert.Equal(new[] { "NATAÇÃO" }, campos["contract_base_names"]);
    }

    [Fact]
    public async Task Desmarcar_todos_os_planos_desliga_a_conciliacao()
    {
        await Http().PutAsJsonAsync(Rota("/planos"), new { planos = Array.Empty<object>() });

        Assert.Equal(false, Assert.Single(_banco.AtualizacoesConfig)["reconciliation_active"]);
    }

    [Fact]
    public async Task Conciliacao_exige_plano_marcado()
    {
        _banco.Config = _banco.Config! with { ContractBaseIds = [], ContractBaseNames = [] };

        var r = await Http().PutAsJsonAsync(Rota("/reconciliacao"), new { ativa = true });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(_banco.AtualizacoesConfig);
    }

    [Fact]
    public async Task Previa_roda_em_segundo_plano_e_a_tela_acompanha_ate_o_plano()
    {
        _nextFit.Clientes.Add(Cliente(1));
        _nextFit.Contratos.Add(Contrato(10, 1));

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
    [InlineData("curta")]
    [InlineData("com espaco no meio")]
    public void Chave_incompleta_e_recusada(string chave) =>
        Assert.NotNull(EndpointsNextFit.ValidarChave(chave));
}
