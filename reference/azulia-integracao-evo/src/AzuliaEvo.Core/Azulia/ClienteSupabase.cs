using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AzuliaEvo.Core.Azulia;

/// <summary>Endereço e chave do Supabase do Azulia.</summary>
public sealed record OpcoesSupabase
{
    public required string Url { get; init; }

    /// <summary>
    /// <c>service_role</c>. Variável de ambiente do host, nunca arquivo do
    /// repositório. Ignora o RLS: toda fronteira de escola é feita à mão aqui,
    /// filtrando por <c>school_id</c> em cada consulta.
    /// </summary>
    public required string ServiceRoleKey { get; init; }

    public override string ToString() => $"OpcoesSupabase {{ Url = {Url} }}";
}

/// <summary>
/// PostgREST + RPC + Auth do Supabase do Azulia, com <c>service_role</c> — o
/// mesmo acesso que a Edge Function da Pacto usa.
/// </summary>
public sealed class ClienteSupabase
{
    /// <summary>Página do PostgREST. O Supabase limita respostas a 1.000 linhas por padrão.</summary>
    internal const int Pagina = 1000;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly HttpClient _http;
    private readonly OpcoesSupabase _opcoes;

    public ClienteSupabase(HttpClient http, OpcoesSupabase opcoes)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(opcoes);

        _http = http;
        _opcoes = opcoes;
        _http.BaseAddress = new Uri(opcoes.Url.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Add("apikey", opcoes.ServiceRoleKey);
    }

    /// <summary>Escapa um valor para filtro do PostgREST (<c>?coluna=eq.{valor}</c>).</summary>
    public static string V(object valor) =>
        Uri.EscapeDataString(Convert.ToString(valor, CultureInfo.InvariantCulture) ?? string.Empty);

    /// <summary>GET de uma página.</summary>
    public async Task<Resultado<List<T>>> SelecionarAsync<T>(string consulta, CancellationToken ct)
    {
        using var req = Requisicao(HttpMethod.Get, "rest/v1/" + consulta);
        return await LerAsync<List<T>>(req, consulta, ct);
    }

    /// <summary>
    /// GET de TODAS as linhas, paginando por <c>Range</c>. Tudo ou falha: uma lista de
    /// alunos truncada em 1.000 seria lida como "o resto saiu".
    /// </summary>
    /// <remarks>
    /// O PostgREST usa <c>Range: 0-999</c> com <c>Range-Unit: items</c>, formato que o
    /// <c>HttpRequestHeaders.Add</c> do .NET recusa (ele só aceita <c>bytes=…</c>).
    /// Por isso todos os cabeçalhos do PostgREST entram com
    /// <c>TryAddWithoutValidation</c> — com <c>Add</c>, toda consulta paginada falhava
    /// em produção com <c>FormatException</c> (2026-10-07).
    /// </remarks>
    public async Task<Resultado<List<T>>> SelecionarTudoAsync<T>(string consulta, CancellationToken ct)
    {
        var todos = new List<T>();
        for (var de = 0; ; de += Pagina)
        {
            using var req = Requisicao(HttpMethod.Get, "rest/v1/" + consulta);
            req.Headers.TryAddWithoutValidation("Range-Unit", "items");
            req.Headers.TryAddWithoutValidation("Range", string.Create(CultureInfo.InvariantCulture, $"{de}-{de + Pagina - 1}"));

            var r = await LerAsync<List<T>>(req, consulta, ct);
            if (!r.Ok)
            {
                return r;
            }

            todos.AddRange(r.Valor);
            if (r.Valor.Count < Pagina)
            {
                return todos;
            }
        }
    }

    public async Task<Resultado<T?>> PrimeiroAsync<T>(string consulta, CancellationToken ct)
        where T : class
    {
        var r = await SelecionarAsync<T>(consulta + (consulta.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "limit=1", ct);
        return r.Ok ? Resultado<T?>.Sucesso(r.Valor.FirstOrDefault()) : r.PropagarFalha<T?>();
    }

    /// <summary>Conta linhas sem trazê-las (<c>Prefer: count=exact</c>).</summary>
    public async Task<Resultado<int>> ContarAsync(string consulta, CancellationToken ct)
    {
        using var req = Requisicao(HttpMethod.Head, "rest/v1/" + consulta);
        req.Headers.TryAddWithoutValidation("Prefer", "count=exact");
        req.Headers.TryAddWithoutValidation("Range-Unit", "items");
        req.Headers.TryAddWithoutValidation("Range", "0-0");

        try
        {
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return Resultado<int>.Falha($"{Tabela(consulta)}: HTTP {(int)resp.StatusCode}");
            }

            // Content-Range: "0-0/123" ou "*/0"
            var faixa = resp.Content.Headers.TryGetValues("Content-Range", out var v) ? v.FirstOrDefault() : null;
            var total = faixa?.Split('/').LastOrDefault();
            return int.TryParse(total, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                ? n
                : Resultado<int>.Falha($"{Tabela(consulta)}: contagem ilegível");
        }
        catch (HttpRequestException)
        {
            return Resultado<int>.Falha("não foi possível falar com o banco do Azulia agora");
        }
    }

    /// <summary>INSERT. Com <paramref name="ignorarDuplicado"/>, conflito de UNIQUE não é erro.</summary>
    public async Task<Resultado<List<T>>> InserirAsync<T>(
        string tabela,
        object corpo,
        CancellationToken ct,
        string? onConflict = null,
        bool ignorarDuplicado = false,
        bool mesclarDuplicado = false)
    {
        var rota = "rest/v1/" + tabela + (onConflict is null ? string.Empty : "?on_conflict=" + onConflict);
        using var req = Requisicao(HttpMethod.Post, rota);
        var prefer = "return=representation";
        if (ignorarDuplicado)
        {
            prefer += ",resolution=ignore-duplicates";
        }
        else if (mesclarDuplicado)
        {
            prefer += ",resolution=merge-duplicates";
        }

        req.Headers.TryAddWithoutValidation("Prefer", prefer);
        req.Content = JsonContent.Create(corpo, options: Json);
        return await LerAsync<List<T>>(req, tabela, ct);
    }

    /// <summary>PATCH com filtro. <paramref name="consulta"/> é <c>tabela?filtros</c>.</summary>
    public async Task<Resultado<Nada>> AtualizarAsync(string consulta, object corpo, CancellationToken ct)
    {
        using var req = Requisicao(HttpMethod.Patch, "rest/v1/" + consulta);
        req.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
        req.Content = JsonContent.Create(corpo, options: Json);
        var r = await LerAsync<JsonElement>(req, consulta, ct);
        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    /// <summary>DELETE com filtro.</summary>
    public async Task<Resultado<Nada>> ApagarAsync(string consulta, CancellationToken ct)
    {
        using var req = Requisicao(HttpMethod.Delete, "rest/v1/" + consulta);
        req.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
        var r = await LerAsync<JsonElement>(req, consulta, ct);
        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    /// <summary>Chama uma função do banco (<c>/rest/v1/rpc/{nome}</c>).</summary>
    public async Task<Resultado<JsonElement>> RpcAsync(string funcao, object argumentos, CancellationToken ct)
    {
        using var req = Requisicao(HttpMethod.Post, "rest/v1/rpc/" + funcao);
        req.Content = JsonContent.Create(argumentos, options: Json);
        return await LerAsync<JsonElement>(req, "rpc/" + funcao, ct);
    }

    /// <summary>
    /// Quem é o dono deste token de sessão. É o equivalente de
    /// <c>admin.auth.getUser(accessToken)</c> nas server functions da Pacto.
    /// </summary>
    public async Task<Resultado<Guid>> UsuarioDoTokenAsync(string accessToken, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "auth/v1/user");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        try
        {
            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Resultado<Guid>.Falha("sessão inválida ou expirada");
            }

            if (!resp.IsSuccessStatusCode)
            {
                return Resultado<Guid>.Falha($"auth: HTTP {(int)resp.StatusCode}");
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("id", out var id) && Guid.TryParse(id.GetString(), out var g)
                ? g
                : Resultado<Guid>.Falha("sessão inválida");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return Resultado<Guid>.Falha("não foi possível validar a sessão agora");
        }
    }

    private HttpRequestMessage Requisicao(HttpMethod metodo, string rota)
    {
        var req = new HttpRequestMessage(metodo, rota);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opcoes.ServiceRoleKey);
        return req;
    }

    private async Task<Resultado<T>> LerAsync<T>(HttpRequestMessage req, string consulta, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.SendAsync(req, ct);
            var texto = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                return Resultado<T>.Falha($"{Tabela(consulta)}: {MensagemDoPostgrest(texto, resp.StatusCode)}");
            }

            if (string.IsNullOrWhiteSpace(texto))
            {
                return typeof(T) == typeof(JsonElement)
                    ? Resultado<T>.Sucesso(default!)
                    : Resultado<T>.Falha($"{Tabela(consulta)}: resposta vazia");
            }

            var valor = JsonSerializer.Deserialize<T>(texto, Json);
            return valor is null ? Resultado<T>.Falha($"{Tabela(consulta)}: resposta vazia") : valor;
        }
        catch (JsonException e)
        {
            return Resultado<T>.Falha($"{Tabela(consulta)}: resposta ilegível ({e.Message})");
        }
        catch (HttpRequestException)
        {
            return Resultado<T>.Falha("não foi possível falar com o banco do Azulia agora");
        }
    }

    private static string MensagemDoPostgrest(string corpo, HttpStatusCode status)
    {
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("message", out var m) &&
                m.GetString() is { Length: > 0 } msg)
            {
                return msg.Length > 300 ? msg[..300] : msg;
            }
        }
        catch (JsonException)
        {
            // corpo não-JSON: cai no status
        }

        return $"HTTP {(int)status}";
    }

    private static string Tabela(string consulta)
    {
        var i = consulta.IndexOf('?', StringComparison.Ordinal);
        return i < 0 ? consulta : consulta[..i];
    }
}
