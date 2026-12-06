using System.Net;
using System.Text;
using System.Text.Json;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Evo;
using Microsoft.Extensions.Logging.Abstractions;

namespace AzuliaEvo.Tests;

/// <summary>Responde cada requisição com uma função. Nunca sai da máquina.</summary>
internal sealed class HandlerFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    public List<HttpRequestMessage> Pedidos { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Pedidos.Add(request);
        return Task.FromResult(responder(request));
    }

    public static HttpResponseMessage Json(object corpo, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json") };
}

public class ClienteEvoTests
{
    private static (ClienteEvo Cliente, HandlerFalso Handler) Criar(
        Func<HttpRequestMessage, HttpResponseMessage> responder,
        long? filial = null,
        Func<Resultado<Nada>>? reservar = null)
    {
        var handler = new HandlerFalso(responder);
        var cliente = new ClienteEvo(
            new HttpClient(handler),
            new CredencialEvo(CredencialEvo.BaseUrlPadrao, "minhaacademia", "segredo-123", filial),
            _ => Task.FromResult(reservar?.Invoke() ?? Resultado.Ok()),
            NullLogger.Instance);
        return (cliente, handler);
    }

    private static object[] Pagina(int tamanho, int inicio = 0) =>
        Enumerable.Range(inicio, tamanho).Select(i => (object)new { idMember = i + 1, firstName = "A" }).ToArray();

    [Fact]
    public async Task Autentica_com_Basic_DNS_e_secret()
    {
        var (cliente, handler) = Criar(_ => HandlerFalso.Json(Array.Empty<object>()));

        await cliente.TestarAsync(CancellationToken.None);

        var auth = handler.Pedidos[0].Headers.Authorization!;
        Assert.Equal("Basic", auth.Scheme);
        Assert.Equal("minhaacademia:segredo-123", Encoding.UTF8.GetString(Convert.FromBase64String(auth.Parameter!)));
    }

    [Fact]
    public async Task Paginacao_para_na_pagina_curta()
    {
        var (cliente, handler) = Criar(req =>
            req.RequestUri!.Query.Contains("skip=0", StringComparison.Ordinal)
                ? HandlerFalso.Json(Pagina(ClienteEvo.TamanhoPagina))
                : HandlerFalso.Json(Pagina(3, ClienteEvo.TamanhoPagina)));

        var r = await cliente.ListarMembrosAsync(null, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(ClienteEvo.TamanhoPagina + 3, r.Valor.Count);
        Assert.Equal(2, handler.Pedidos.Count);
    }

    [Fact]
    public async Task Pagina_que_falha_derruba_a_varredura_inteira()
    {
        // Trava A: lista parcial seria lida como "o resto saiu da academia".
        var (cliente, _) = Criar(req =>
            req.RequestUri!.Query.Contains("skip=0", StringComparison.Ordinal)
                ? HandlerFalso.Json(Pagina(ClienteEvo.TamanhoPagina))
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var r = await cliente.ListarMembrosAsync(null, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("indisponível", r.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Teto_de_paginas_e_falha_e_nao_lista_truncada()
    {
        var (cliente, _) = Criar(_ => HandlerFalso.Json(Pagina(ClienteEvo.TamanhoPagina)));

        var r = await cliente.ListarMembrosAsync(null, CancellationToken.None);

        Assert.False(r.Ok);
    }

    [Fact]
    public async Task Cota_recusada_nao_chega_a_chamar_a_EVO()
    {
        var (cliente, handler) = Criar(
            _ => HandlerFalso.Json(Array.Empty<object>()),
            reservar: () => Resultado.Falha("a cota diária da API EVO desta academia acabou"));

        var r = await cliente.TestarAsync(CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("cota", r.Erro, StringComparison.Ordinal);
        Assert.Empty(handler.Pedidos);
        Assert.Equal(0, cliente.RequisicoesFeitas);
    }

    [Fact]
    public async Task Credencial_recusada_vira_texto_para_o_admin_sem_query_string()
    {
        var (cliente, _) = Criar(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var r = await cliente.ListarMembrosAsync(new DateOnly(2026, 10, 1), CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("DNS da academia", r.Erro, StringComparison.Ordinal);
        Assert.DoesNotContain("updateDate", r.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Filial_vai_na_query_quando_configurada()
    {
        var (cliente, handler) = Criar(_ => HandlerFalso.Json(Array.Empty<object>()), filial: 3);

        await cliente.ListarPlanosAsync(CancellationToken.None);

        Assert.Contains("idBranch=3", handler.Pedidos[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Incremental_pede_quem_mudou_sem_filtrar_status()
    {
        // Sem status=1: é assim que a incremental vê quem CANCELOU.
        var (cliente, handler) = Criar(_ => HandlerFalso.Json(Array.Empty<object>()));

        await cliente.ListarMembrosAsync(new DateOnly(2026, 10, 5), CancellationToken.None);

        var q = handler.Pedidos[0].RequestUri!.Query;
        Assert.Contains("updateDate=2026-10-05", q, StringComparison.Ordinal);
        Assert.DoesNotContain("status=1", q, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Catraca_filtra_pela_filial_e_manda_janela_sem_fuso()
    {
        var (cliente, handler) = Criar(
            _ => HandlerFalso.Json(new object[]
            {
                new { idMember = 1, date = "2026-10-06T08:00:00", idBranch = 3 },
                new { idMember = 2, date = "2026-10-06T08:00:00", idBranch = 4 },
            }),
            filial: 3);

        var r = await cliente.ListarAcessosAsync(new DateTime(2026, 10, 6, 7, 0, 0), new DateTime(2026, 10, 6, 9, 0, 0), CancellationToken.None);

        Assert.Single(r.Valor!);
        Assert.Contains("registerDateStart=2026-10-06T07:00:00&", handler.Pedidos[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lista_dentro_de_envelope_tambem_e_lida()
    {
        var (cliente, _) = Criar(_ => HandlerFalso.Json(new { data = new[] { new { idBranch = 1, name = "Matriz" }, new { idBranch = 2, name = "Filial Sul" } } }));

        var r = await cliente.ListarUnidadesAsync(CancellationToken.None);

        Assert.Equal(["Filial Sul", "Matriz"], r.Valor!.Select(u => u.Nome));
    }

    [Fact]
    public async Task Credencial_nunca_aparece_no_ToString()
    {
        var cred = new CredencialEvo(CredencialEvo.BaseUrlPadrao, "dns", "super-secreto", null);
        Assert.DoesNotContain("super-secreto", cred.ToString(), StringComparison.Ordinal);
        await Task.CompletedTask;
    }
}
