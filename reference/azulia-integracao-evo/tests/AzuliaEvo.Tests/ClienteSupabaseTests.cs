using System.Net;
using System.Text;
using AzuliaEvo.Core.Azulia;

namespace AzuliaEvo.Tests;

/// <summary>
/// O cliente PostgREST de verdade, contra um handler falso. Os demais testes trocam o
/// banco inteiro por <c>BancoFalso</c> — e por isso não pegaram que <c>Range: 0-999</c>
/// era recusado pelo .NET, o que derrubou toda consulta paginada no primeiro deploy.
/// </summary>
public class ClienteSupabaseTests
{
    private sealed record Linha(int N);

    private static (ClienteSupabase Cliente, HandlerFalso Handler) Criar(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var handler = new HandlerFalso(responder);
        return (new ClienteSupabase(new HttpClient(handler), new OpcoesSupabase { Url = "https://sb.teste", ServiceRoleKey = "chave" }), handler);
    }

    private static string Cabecalho(HttpRequestMessage req, string nome) =>
        req.Headers.TryGetValues(nome, out var v) ? string.Join(",", v) : string.Empty;

    [Fact]
    public async Task Paginacao_manda_Range_do_PostgREST_e_junta_as_paginas()
    {
        var (cliente, handler) = Criar(req =>
            Cabecalho(req, "Range") == "0-999"
                ? HandlerFalso.Json(Enumerable.Range(0, ClienteSupabase.Pagina).Select(i => new { n = i }).ToArray())
                : HandlerFalso.Json(new[] { new { n = 1000 }, new { n = 1001 } }));

        var r = await cliente.SelecionarTudoAsync<Linha>("students?select=id", CancellationToken.None);

        Assert.True(r.Ok, r.Erro);
        Assert.Equal(ClienteSupabase.Pagina + 2, r.Valor.Count);
        Assert.Equal(["0-999", "1000-1999"], handler.Pedidos.Select(p => Cabecalho(p, "Range")));
        Assert.All(handler.Pedidos, p => Assert.Equal("items", Cabecalho(p, "Range-Unit")));
    }

    [Fact]
    public async Task Contagem_le_o_total_do_Content_Range()
    {
        var (cliente, handler) = Criar(_ =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new StringContent(string.Empty) };
            resp.Content.Headers.TryAddWithoutValidation("Content-Range", "0-0/334");
            return resp;
        });

        var r = await cliente.ContarAsync("students?select=id", CancellationToken.None);

        Assert.Equal(334, r.Valor);
        Assert.Equal("count=exact", Cabecalho(handler.Pedidos[0], "Prefer"));
        Assert.Equal("0-0", Cabecalho(handler.Pedidos[0], "Range"));
    }

    [Fact]
    public async Task Service_role_vai_como_apikey_e_Bearer()
    {
        var (cliente, handler) = Criar(_ => HandlerFalso.Json(Array.Empty<object>()));

        await cliente.SelecionarAsync<Linha>("schools?select=id", CancellationToken.None);

        var req = handler.Pedidos[0];
        Assert.Equal("chave", req.Headers.Authorization!.Parameter);
        Assert.Equal("https://sb.teste/rest/v1/schools?select=id", req.RequestUri!.ToString());
    }

    [Fact]
    public async Task Upsert_manda_on_conflict_e_merge_duplicates()
    {
        var (cliente, handler) = Criar(_ => HandlerFalso.Json(Array.Empty<object>(), HttpStatusCode.Created));

        await cliente.InserirAsync<Linha>("school_evo_sync", new { school_id = 1 }, CancellationToken.None, onConflict: "school_id", mesclarDuplicado: true);

        var req = handler.Pedidos[0];
        Assert.Contains("on_conflict=school_id", req.RequestUri!.Query, StringComparison.Ordinal);
        Assert.Equal("return=representation,resolution=merge-duplicates", Cabecalho(req, "Prefer"));
    }

    [Fact]
    public async Task Erro_do_PostgREST_vira_mensagem_com_a_tabela()
    {
        var (cliente, _) = Criar(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("{\"message\":\"column x does not exist\"}", Encoding.UTF8, "application/json"),
        });

        var r = await cliente.SelecionarTudoAsync<Linha>("students?select=x", CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal("students: column x does not exist", r.Erro);
    }
}
