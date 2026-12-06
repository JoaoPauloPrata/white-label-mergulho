using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.NextFit;

/// <summary>Credencial Next Fit de UMA escola: a Api Key, que vai no cabeçalho <c>X-Api-Key</c>.</summary>
public sealed record CredencialNextFit(string BaseUrl, string ApiKey)
{
    /// <summary>
    /// O swagger não traz <c>servers</c>: este endereço é PROVISÓRIO, a confirmar com a
    /// Next Fit. A tela deixa trocar, dentro de <see cref="HostPermitido"/>.
    /// </summary>
    public const string BaseUrlPadrao = "https://api.nextfit.com.br";

    /// <summary>
    /// A chave só pode ser mandada a um host da Next Fit. Sem isto, um endereço digitado
    /// errado (ou de propósito) entregaria a chave da academia a terceiros.
    /// </summary>
    public static bool HostPermitido(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        u.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(u.UserInfo) &&
        u.IsDefaultPort &&
        (u.AbsolutePath is "" or "/") &&
        string.IsNullOrEmpty(u.Query) &&
        (u.Host.Equals("nextfit.com.br", StringComparison.OrdinalIgnoreCase) ||
         u.Host.EndsWith(".nextfit.com.br", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// O endereço como é gravado: <c>https://host</c>, minúsculo, sem barra no fim — o
    /// formato que o CHECK de <c>school_nextfit_sync.api_base_url</c> aceita.
    /// </summary>
    public static string? Normalizar(string? url) =>
        HostPermitido(url?.Trim()) ? new Uri(url!.Trim()).GetLeftPart(UriPartial.Authority).ToLowerInvariant() : null;

    /// <summary>Nunca imprime a chave — nem em log, nem em exceção.</summary>
    public override string ToString() => $"CredencialNextFit {{ BaseUrl = {BaseUrl} }}";
}

/// <summary>O que esta integração pede à Next Fit. Interface para os testes não falarem com a Next Fit real.</summary>
public interface IClienteNextFit
{
    /// <summary>Quantas requisições este cliente já fez — vai para <c>nextfit_sync_runs.api_calls</c>.</summary>
    int RequisicoesFeitas { get; }

    /// <summary>Quantos clientes ativos a chave enxerga. Pagina a lista (a Next Fit não devolve total).</summary>
    Task<Resultado<int>> TestarAsync(CancellationToken ct);

    /// <summary>Todos os planos, ativos e inativos (ver a observação em <see cref="ClienteNextFit"/>).</summary>
    Task<Resultado<IReadOnlyList<NextFitPlanoCatalogo>>> ListarPlanosAsync(CancellationToken ct);

    /// <summary>Todos os clientes, ativos e inativos.</summary>
    Task<Resultado<IReadOnlyList<NextFitPessoa>>> ListarClientesAsync(CancellationToken ct);

    /// <summary>Os contratos de TODOS os clientes, de todas as situações, numa listagem só.</summary>
    Task<Resultado<IReadOnlyList<NextFitContratoCliente>>> ListarContratosAsync(CancellationToken ct);
}

/// <summary>
/// Cliente HTTP da API Pública da Next Fit para uma escola.
/// </summary>
/// <remarks>
/// <para>
/// <b>Autenticação.</b> A Api Key no cabeçalho <c>X-Api-Key</c>, em toda requisição.
/// Não há login nem token.
/// </para>
/// <para>
/// <b>Paginação.</b> <c>Skip</c>/<c>Take</c>, até <c>temProximaPagina = false</c>. Tudo ou
/// falha (Trava A): uma página que falhe derruba a listagem inteira.
/// </para>
/// <para>
/// <b>Limite.</b> O swagger não documenta limite de requisições. Um 429 espera o
/// <c>Retry-After</c> (ou 30 s) e tenta de novo até três vezes, como na Tecnofit.
/// </para>
/// <para>
/// <b>Mensagens de erro</b> são para o admin na tela. Nunca carregam a query string
/// nem o corpo da resposta.
/// </para>
/// </remarks>
public sealed class ClienteNextFit : IClienteNextFit
{
    /// <summary>O swagger não fixa máximo para <c>Take</c>; 100 é conservador.</summary>
    public const int TamanhoPagina = 100;

    /// <summary>A versão da API vai no caminho (<c>/api/v{version}/…</c>).</summary>
    internal const string Prefixo = "api/v1/";

    /// <summary>Rede de segurança: 2 mil páginas de 100 = 200 mil registros (contratos acumulam histórico).</summary>
    internal const int MaxPaginas = 2000;

    internal const int TentativasEm429 = 3;

    internal static readonly TimeSpan EsperaPadrao429 = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly CredencialNextFit _credencial;
    private readonly TimeProvider _tempo;
    private readonly ILogger _log;
    private int _requisicoes;

    public ClienteNextFit(HttpClient http, CredencialNextFit credencial, TimeProvider tempo, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(credencial);
        ArgumentNullException.ThrowIfNull(tempo);
        ArgumentNullException.ThrowIfNull(log);

        _http = http;
        _credencial = credencial;
        _tempo = tempo;
        _log = log;

        _http.BaseAddress = new Uri(credencial.BaseUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public int RequisicoesFeitas => _requisicoes;

    public async Task<Resultado<int>> TestarAsync(CancellationToken ct)
    {
        if (!CredencialNextFit.HostPermitido(_credencial.BaseUrl))
        {
            return Resultado<int>.Falha("o endereço da API não é um endereço da Next Fit (https://….nextfit.com.br)");
        }

        var r = await PaginarAsync<NextFitPessoa>("Pessoa/GetClientes?Inativo=false", ct);
        return r.Ok ? r.Valor.Count : r.PropagarFalha<int>();
    }

    /// <remarks>
    /// Ativos E inativos, de propósito — a mesma lição da EVO: um plano que a academia
    /// parou de vender continua sendo o contrato vigente de quem o comprou. O plano
    /// inativo vai para o picker marcado, e quem o escolher mantém esses alunos.
    /// </remarks>
    public async Task<Resultado<IReadOnlyList<NextFitPlanoCatalogo>>> ListarPlanosAsync(CancellationToken ct)
    {
        var ativos = await PaginarAsync<NextFitContratoBase>("ContratoBase?Inativo=false", ct);
        if (!ativos.Ok)
        {
            return ativos.PropagarFalha<IReadOnlyList<NextFitPlanoCatalogo>>();
        }

        var inativos = await PaginarAsync<NextFitContratoBase>("ContratoBase?Inativo=true", ct);
        if (!inativos.Ok)
        {
            return inativos.PropagarFalha<IReadOnlyList<NextFitPlanoCatalogo>>();
        }

        static IEnumerable<NextFitPlanoCatalogo> Ler(IEnumerable<NextFitContratoBase> planos, bool inativo) =>
            planos
                .Where(p => p.Id is > 0)
                .Select(p => new NextFitPlanoCatalogo(
                    p.Id!.Value,
                    string.IsNullOrWhiteSpace(p.Descricao) ? $"Plano {p.Id.Value.ToString(CultureInfo.InvariantCulture)}" : p.Descricao.Trim(),
                    inativo));

        // Ativo vence: se a Next Fit devolver o mesmo plano nas duas, ele não é inativo.
        return Ler(ativos.Valor, inativo: false)
            .Concat(Ler(inativos.Valor, inativo: true))
            .DistinctBy(p => p.Id)
            .OrderBy(p => p.Inativo)
            .ThenBy(p => p.Descricao, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public Task<Resultado<IReadOnlyList<NextFitPessoa>>> ListarClientesAsync(CancellationToken ct) =>
        PaginarAsync<NextFitPessoa>("Pessoa/GetClientes", ct);

    public Task<Resultado<IReadOnlyList<NextFitContratoCliente>>> ListarContratosAsync(CancellationToken ct) =>
        PaginarAsync<NextFitContratoCliente>("ContratoCliente", ct);

    // ── Infra ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Todas as páginas, ou falha. Bater no teto de páginas também é falha: o resto da
    /// lista ficaria de fora em silêncio (Trava A).
    /// </summary>
    internal async Task<Resultado<IReadOnlyList<T>>> PaginarAsync<T>(string recurso, CancellationToken ct)
    {
        var todos = new List<T>();
        var separador = recurso.Contains('?', StringComparison.Ordinal) ? '&' : '?';

        for (var pagina = 0; pagina < MaxPaginas; pagina++)
        {
            var skip = (pagina * TamanhoPagina).ToString(CultureInfo.InvariantCulture);
            var rota = $"{Prefixo}{recurso}{separador}Skip={skip}&Take={TamanhoPagina}";

            var r = await PaginaAsync<T>(rota, ct);
            if (!r.Ok)
            {
                return r.PropagarFalha<IReadOnlyList<T>>();
            }

            var itens = r.Valor.Items ?? [];
            todos.AddRange(itens.Where(i => i is not null));

            // `temProximaPagina` encerra quando vem; sem ele, a página incompleta encerra.
            var ultima = r.Valor.TemProximaPagina is { } tem ? !tem : itens.Count < TamanhoPagina;
            if (ultima || itens.Count == 0)
            {
                return todos;
            }
        }

        return Resultado<IReadOnlyList<T>>.Falha(
            $"a listagem da Next Fit passou de {MaxPaginas} páginas e foi interrompida sem aplicar nada");
    }

    private async Task<Resultado<NextFitPagina<T>>> PaginaAsync<T>(string rota, CancellationToken ct)
    {
        var r = await EnviarAsync(rota, ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<NextFitPagina<T>>();
        }

        if (r.Valor.ValueKind != JsonValueKind.Object ||
            (r.Valor.TryGetProperty("items", out var itens) && itens.ValueKind is not (JsonValueKind.Array or JsonValueKind.Null)))
        {
            return Resultado<NextFitPagina<T>>.Falha(
                $"a Next Fit respondeu num formato inesperado em {Rotulo(rota)} — nada foi aplicado");
        }

        try
        {
            return r.Valor.Deserialize<NextFitPagina<T>>(Json) is { } pagina
                ? pagina
                : Resultado<NextFitPagina<T>>.Falha($"a Next Fit respondeu num formato inesperado em {Rotulo(rota)} — nada foi aplicado");
        }
        catch (JsonException)
        {
            return Resultado<NextFitPagina<T>>.Falha($"a Next Fit devolveu uma resposta ilegível em {Rotulo(rota)}");
        }
    }

    /// <summary>GET com a Api Key e espera em 429.</summary>
    private async Task<Resultado<JsonElement>> EnviarAsync(string rota, CancellationToken ct)
    {
        for (var tentativa = 0; ; tentativa++)
        {
            Interlocked.Increment(ref _requisicoes);

            var resposta = await ChamarAsync(rota, ct);

            if (resposta.Status == HttpStatusCode.TooManyRequests && tentativa < TentativasEm429)
            {
                _log.LogWarning("Next Fit {Rota}: HTTP 429, aguardando {Espera}", Rotulo(rota), resposta.Espera ?? EsperaPadrao429);
                await Task.Delay(resposta.Espera ?? EsperaPadrao429, _tempo, ct);
                continue;
            }

            return resposta.Resultado;
        }
    }

    private sealed record Resposta(Resultado<JsonElement> Resultado, HttpStatusCode? Status, TimeSpan? Espera);

    private async Task<Resposta> ChamarAsync(string rota, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, rota);
            req.Headers.Add("X-Api-Key", _credencial.ApiKey);
            using var resposta = await _http.SendAsync(req, ct);

            if (!resposta.IsSuccessStatusCode)
            {
                // O corpo NÃO vai para a mensagem: pode ecoar PII. O status basta.
                _log.LogWarning("Next Fit {Rota} respondeu HTTP {Status}", Rotulo(rota), (int)resposta.StatusCode);
                var espera = resposta.Headers.RetryAfter?.Delta
                    ?? (resposta.Headers.RetryAfter?.Date is { } quando ? quando - _tempo.GetUtcNow() : null);
                return new Resposta(
                    Resultado<JsonElement>.Falha(MensagemDeStatus(resposta.StatusCode, rota)),
                    resposta.StatusCode,
                    espera is { } e && e > TimeSpan.Zero ? (e > TimeSpan.FromMinutes(2) ? TimeSpan.FromMinutes(2) : e) : null);
            }

            var texto = await resposta.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(texto))
            {
                return new Resposta(default(JsonElement), resposta.StatusCode, null);
            }

            using var doc = JsonDocument.Parse(texto);
            return new Resposta(doc.RootElement.Clone(), resposta.StatusCode, null);
        }
        catch (JsonException)
        {
            return new Resposta(Resultado<JsonElement>.Falha($"a Next Fit devolveu uma resposta ilegível em {Rotulo(rota)}"), null, null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Resposta(Resultado<JsonElement>.Falha($"a Next Fit demorou demais para responder em {Rotulo(rota)}"), null, null);
        }
        catch (HttpRequestException e)
        {
            _log.LogWarning(e, "Next Fit {Rota}: falha de rede", Rotulo(rota));
            return new Resposta(Resultado<JsonElement>.Falha("não foi possível falar com a Next Fit agora — confira o endereço da API"), null, null);
        }
    }

    internal static string MensagemDeStatus(HttpStatusCode status, string rota) => status switch
    {
        HttpStatusCode.Unauthorized =>
            "a Next Fit recusou a Api Key (HTTP 401) — confira se a chave foi copiada inteira e se está ativa",
        HttpStatusCode.Forbidden =>
            $"a Api Key não tem permissão para {Rotulo(rota)} (HTTP 403)",
        HttpStatusCode.TooManyRequests =>
            "a Next Fit recusou por limite de requisições (HTTP 429) — tente de novo em alguns minutos",
        HttpStatusCode.NotFound =>
            $"a Next Fit não reconheceu o endereço {Rotulo(rota)} (HTTP 404) — confira o endereço da API",
        HttpStatusCode.BadRequest =>
            $"a Next Fit recusou os parâmetros de {Rotulo(rota)} (HTTP 400)",
        _ when (int)status >= 500 =>
            $"a Next Fit está indisponível agora (HTTP {(int)status})",
        _ => $"a Next Fit respondeu HTTP {(int)status} em {Rotulo(rota)}",
    };

    /// <summary>Só o caminho: a query string pode levar CPF ou e-mail.</summary>
    internal static string Rotulo(string rota)
    {
        var i = rota.IndexOf('?', StringComparison.Ordinal);
        return "/" + (i < 0 ? rota : rota[..i]);
    }
}
