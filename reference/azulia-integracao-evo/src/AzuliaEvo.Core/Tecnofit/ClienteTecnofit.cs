using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.Tecnofit;

/// <summary>
/// Credencial Tecnofit de UMA escola: o par gerado em Gerencial → API ABERTA. Os dois
/// valem como segredo — a própria Tecnofit pede sigilo da chave pública também.
/// </summary>
public sealed record CredencialTecnofit(string BaseUrl, string ApiKey, string ApiSecret, long? IdEmpresa)
{
    public const string BaseUrlPadrao = "https://integracao.tecnofit.com.br";

    /// <summary>Nunca imprime a chave nem o segredo — nem em log, nem em exceção.</summary>
    public override string ToString() => $"CredencialTecnofit {{ IdEmpresa = {IdEmpresa} }}";
}

/// <summary>O token de acesso e quando ele vence (UTC).</summary>
public sealed record TokenTecnofit(string Valor, DateTimeOffset VenceEm);

/// <summary>O que esta integração pede à Tecnofit. Interface para os testes não falarem com a Tecnofit real.</summary>
public interface IClienteTecnofit
{
    /// <summary>Quantas requisições este cliente já fez (login incluído) — vai para <c>tecnofit_sync_runs.api_calls</c>.</summary>
    int RequisicoesFeitas { get; }

    /// <summary>Quantos alunos ativos a credencial enxerga. Uma requisição (mais o login).</summary>
    Task<Resultado<int>> TestarAsync(CancellationToken ct);

    Task<Resultado<IReadOnlyList<TecnofitUnidade>>> ListarUnidadesAsync(CancellationToken ct);

    Task<Resultado<IReadOnlyList<TecnofitModalidade>>> ListarModalidadesAsync(CancellationToken ct);

    /// <summary>Todos os planos — sem filtro de "à venda" (ver a observação em <see cref="ClienteTecnofit"/>).</summary>
    Task<Resultado<IReadOnlyList<TecnofitPlano>>> ListarPlanosAsync(CancellationToken ct);

    /// <summary>Todos os clientes do tipo aluno (<c>type=customer</c>), de todas as situações.</summary>
    Task<Resultado<IReadOnlyList<TecnofitCliente>>> ListarClientesAsync(CancellationToken ct);

    Task<Resultado<IReadOnlyList<TecnofitContratoDoCliente>>> ListarContratosDoClienteAsync(long idCliente, CancellationToken ct);

    Task<Resultado<IReadOnlyList<TecnofitContato>>> ListarContatosAsync(long idCliente, CancellationToken ct);

    /// <summary>Passagens na catraca entre duas DATAS de parede, inclusive.</summary>
    Task<Resultado<IReadOnlyList<TecnofitFrequencia>>> ListarCatracaAsync(DateOnly de, DateOnly ate, CancellationToken ct);
}

/// <summary>
/// Cliente HTTP da API externa da Tecnofit para uma escola.
/// </summary>
/// <remarks>
/// <para>
/// <b>Autenticação.</b> <c>POST /v1/auth/login</c> com a chave e o segredo devolve um
/// Bearer com validade. O token é guardado pela fábrica entre um cliente e outro
/// (login também conta no limite de requisições); um 401 no meio do caminho força
/// um login novo, uma vez só.
/// </para>
/// <para>
/// <b>Limite.</b> Antes de CADA requisição, <see cref="LimitadorTecnofit"/>. Um 429
/// que escape espera o <c>Retry-After</c> (ou 30 s) e tenta de novo até três vezes;
/// depois vira falha, e falha na varredura é Trava A.
/// </para>
/// <para>
/// <b>Unidade.</b> Com chave multiempresa, a unidade vai no cabeçalho
/// <c>X-Company-Id</c>. A documentação só o lista em alguns endpoints, então ele vai
/// em todos e, onde a resposta traz a empresa, o filtro é refeito aqui.
/// </para>
/// <para>
/// <b>Mensagens de erro</b> são para o admin na tela. Nunca carregam a query string
/// (que pode levar CPF ou e-mail) nem o corpo da resposta.
/// </para>
/// </remarks>
public sealed class ClienteTecnofit : IClienteTecnofit
{
    /// <summary>O máximo que a Tecnofit aceita em quase todas as listagens.</summary>
    public const int TamanhoPagina = 100;

    /// <summary><c>/v1/attendances</c> aceita no máximo 50 por página.</summary>
    public const int TamanhoPaginaFrequencia = 50;

    /// <summary>Rede de segurança: 500 páginas de 100 = 50 mil registros, muito além de qualquer academia.</summary>
    internal const int MaxPaginas = 500;

    internal const int TentativasEm429 = 3;

    internal static readonly TimeSpan EsperaPadrao429 = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly CredencialTecnofit _credencial;
    private readonly LimitadorTecnofit _limitador;
    private readonly ICofreDeTokens _tokens;
    private readonly TimeProvider _tempo;
    private readonly ILogger _log;
    private int _requisicoes;

    public ClienteTecnofit(
        HttpClient http,
        CredencialTecnofit credencial,
        LimitadorTecnofit limitador,
        ICofreDeTokens tokens,
        TimeProvider tempo,
        ILogger log)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(credencial);
        ArgumentNullException.ThrowIfNull(limitador);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(tempo);
        ArgumentNullException.ThrowIfNull(log);

        _http = http;
        _credencial = credencial;
        _limitador = limitador;
        _tokens = tokens;
        _tempo = tempo;
        _log = log;

        _http.BaseAddress = new Uri(credencial.BaseUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public int RequisicoesFeitas => _requisicoes;

    public async Task<Resultado<int>> TestarAsync(CancellationToken ct)
    {
        var r = await PaginaAsync<TecnofitCliente>("v1/customers?type=customer&status=active&page=1&limit=1", ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<int>();
        }

        // Sem `meta.total`, o número é o que veio — melhor subestimar que inventar.
        return r.Valor.Meta?.Total ?? r.Valor.Data?.Count ?? 0;
    }

    public async Task<Resultado<IReadOnlyList<TecnofitUnidade>>> ListarUnidadesAsync(CancellationToken ct)
    {
        var r = await PaginarAsync<TecnofitEmpresa>(p => $"v1/companies?page={p}&limit=50", 50, ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<IReadOnlyList<TecnofitUnidade>>();
        }

        return r.Valor
            .Where(e => e.Id is > 0 && !string.IsNullOrWhiteSpace(e.Name))
            .Select(e => new TecnofitUnidade(e.Id!.Value, e.Name!.Trim()))
            .DistinctBy(u => u.Id)
            .OrderBy(u => u.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public Task<Resultado<IReadOnlyList<TecnofitModalidade>>> ListarModalidadesAsync(CancellationToken ct) =>
        PaginarAsync<TecnofitModalidade>(p => $"v1/modalities?page={p}&limit={TamanhoPagina}", TamanhoPagina, ct);

    /// <remarks>
    /// SEM filtrar por <c>isSaleActive</c>, de propósito — a mesma lição da EVO: um
    /// plano que a academia parou de vender continua sendo o contrato vigente de quem
    /// o comprou. Tirá-lo do escopo faria esses alunos parecerem "ausentes" e serem
    /// desativados.
    /// </remarks>
    public Task<Resultado<IReadOnlyList<TecnofitPlano>>> ListarPlanosAsync(CancellationToken ct) =>
        PaginarAsync<TecnofitPlano>(p => $"v1/contracts?page={p}&limit={TamanhoPagina}", TamanhoPagina, ct);

    public async Task<Resultado<IReadOnlyList<TecnofitCliente>>> ListarClientesAsync(CancellationToken ct)
    {
        var r = await PaginarAsync<TecnofitCliente>(
            p => $"v1/customers?type=customer&page={p}&limit={TamanhoPagina}&order=id&sort=asc",
            TamanhoPagina,
            ct);

        if (!r.Ok || _credencial.IdEmpresa is not { } empresa)
        {
            return r;
        }

        // A resposta traz a empresa; com chave de rede, só os desta unidade.
        return r.Valor.Where(c => c.Company?.Id is null || c.Company.Id == empresa).ToList();
    }

    public Task<Resultado<IReadOnlyList<TecnofitContratoDoCliente>>> ListarContratosDoClienteAsync(long idCliente, CancellationToken ct) =>
        PaginarAsync<TecnofitContratoDoCliente>(
            p => $"v1/customers/{idCliente.ToString(CultureInfo.InvariantCulture)}/contracts?page={p}&limit={TamanhoPagina}",
            TamanhoPagina,
            ct);

    public Task<Resultado<IReadOnlyList<TecnofitContato>>> ListarContatosAsync(long idCliente, CancellationToken ct) =>
        PaginarAsync<TecnofitContato>(
            p => $"v1/customers/{idCliente.ToString(CultureInfo.InvariantCulture)}/contacts?page={p}&limit={TamanhoPagina}",
            TamanhoPagina,
            ct);

    public Task<Resultado<IReadOnlyList<TecnofitFrequencia>>> ListarCatracaAsync(DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var ini = de.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var fim = ate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return PaginarAsync<TecnofitFrequencia>(
            p => $"v1/attendances?type=turnstile&startDate={ini}&endDate={fim}&page={p}&limit={TamanhoPaginaFrequencia}",
            TamanhoPaginaFrequencia,
            ct);
    }

    // ── Infra ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Todas as páginas, ou falha. Uma página que falhe derruba a varredura
    /// inteira — e bater no teto de páginas também, porque o resto da lista
    /// ficaria de fora em silêncio (Trava A).
    /// </summary>
    internal async Task<Resultado<IReadOnlyList<T>>> PaginarAsync<T>(Func<int, string> rota, int tamanho, CancellationToken ct)
    {
        var todos = new List<T>();

        for (var pagina = 1; pagina <= MaxPaginas; pagina++)
        {
            var r = await PaginaAsync<T>(rota(pagina), ct);
            if (!r.Ok)
            {
                return r.PropagarFalha<IReadOnlyList<T>>();
            }

            var itens = r.Valor.Data ?? [];
            todos.AddRange(itens.Where(i => i is not null));

            // `meta.pages` encerra quando vem; sem ele, a página incompleta encerra.
            var ultima = r.Valor.Meta?.Pages is { } paginas
                ? pagina >= paginas
                : itens.Count < tamanho;

            if (ultima || itens.Count == 0)
            {
                return todos;
            }
        }

        return Resultado<IReadOnlyList<T>>.Falha(
            $"a listagem da Tecnofit passou de {MaxPaginas} páginas e foi interrompida sem aplicar nada");
    }

    private async Task<Resultado<TecnofitPagina<T>>> PaginaAsync<T>(string rota, CancellationToken ct)
    {
        var r = await EnviarAsync(rota, ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<TecnofitPagina<T>>();
        }

        if (r.Valor.ValueKind != JsonValueKind.Object)
        {
            return Resultado<TecnofitPagina<T>>.Falha(
                $"a Tecnofit respondeu num formato inesperado em {Rotulo(rota)} — nada foi aplicado");
        }

        try
        {
            var pagina = r.Valor.Deserialize<TecnofitPagina<T>>(Json);
            if (pagina is null || (r.Valor.TryGetProperty("data", out var data) && data.ValueKind is not (JsonValueKind.Array or JsonValueKind.Null)))
            {
                return Resultado<TecnofitPagina<T>>.Falha(
                    $"a Tecnofit respondeu num formato inesperado em {Rotulo(rota)} — nada foi aplicado");
            }

            return pagina;
        }
        catch (JsonException)
        {
            return Resultado<TecnofitPagina<T>>.Falha($"a Tecnofit devolveu uma resposta ilegível em {Rotulo(rota)}");
        }
    }

    /// <summary>GET autenticado, com limitador, um novo login em 401 e espera em 429.</summary>
    private async Task<Resultado<JsonElement>> EnviarAsync(string rota, CancellationToken ct)
    {
        var token = await TokenAsync(forcarLogin: false, ct);
        if (!token.Ok)
        {
            return token.PropagarFalha<JsonElement>();
        }

        var relogou = false;

        for (var tentativa = 0; ; tentativa++)
        {
            await _limitador.AguardarAsync(rota, ct);
            Interlocked.Increment(ref _requisicoes);

            var bearer = token.Valor;
            var resposta = await ChamarAsync(async () =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, rota);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                if (_credencial.IdEmpresa is { } empresa)
                {
                    req.Headers.Add("X-Company-Id", empresa.ToString(CultureInfo.InvariantCulture));
                }

                return await _http.SendAsync(req, ct);
            }, rota, ct);

            if (resposta.Status == HttpStatusCode.Unauthorized && !relogou)
            {
                // Token vencido antes da hora, ou revogado: um login novo, uma vez.
                relogou = true;
                token = await TokenAsync(forcarLogin: true, ct);
                if (!token.Ok)
                {
                    return token.PropagarFalha<JsonElement>();
                }

                continue;
            }

            if (resposta.Status == HttpStatusCode.TooManyRequests && tentativa < TentativasEm429)
            {
                _log.LogWarning("Tecnofit {Rota}: HTTP 429, aguardando {Espera}", Rotulo(rota), resposta.Espera ?? EsperaPadrao429);
                await Task.Delay(resposta.Espera ?? EsperaPadrao429, _tempo, ct);
                continue;
            }

            return resposta.Resultado;
        }
    }

    private async Task<Resultado<string>> TokenAsync(bool forcarLogin, CancellationToken ct)
    {
        if (!forcarLogin && _tokens.Obter(_credencial, _tempo.GetUtcNow()) is { } guardado)
        {
            return guardado;
        }

        _tokens.Esquecer(_credencial);

        const string rota = "v1/auth/login";
        await _limitador.AguardarAsync(rota, ct);
        Interlocked.Increment(ref _requisicoes);

        var resposta = await ChamarAsync(
            () => _http.PostAsJsonAsync(rota, new { api_key = _credencial.ApiKey, api_secret = _credencial.ApiSecret }, Json, ct),
            rota,
            ct);

        if (!resposta.Resultado.Ok)
        {
            return resposta.Status is HttpStatusCode.Unauthorized or HttpStatusCode.UnprocessableEntity
                ? Resultado<string>.Falha(
                    $"a Tecnofit recusou a chave (HTTP {(int)resposta.Status!}) — confira a API_KEY e a API_SECRET e se a chave está ativa")
                : resposta.Resultado.PropagarFalha<string>();
        }

        var login = resposta.Resultado.Valor.ValueKind == JsonValueKind.Object
            ? resposta.Resultado.Valor.Deserialize<TecnofitLogin>(Json)
            : null;
        if (login?.Token is not { Length: > 0 } valor)
        {
            return Resultado<string>.Falha("a Tecnofit aceitou a chave mas não devolveu o token de acesso");
        }

        // Sem validade legível, uma hora — e cinco minutos de margem em qualquer caso.
        var vence = DateTimeOffset.TryParse(login.ExpirationAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var v)
            ? v
            : _tempo.GetUtcNow().AddHours(1);
        _tokens.Guardar(_credencial, new TokenTecnofit(valor, vence - TimeSpan.FromMinutes(5)));

        return valor;
    }

    private sealed record Resposta(Resultado<JsonElement> Resultado, HttpStatusCode? Status, TimeSpan? Espera);

    private async Task<Resposta> ChamarAsync(Func<Task<HttpResponseMessage>> enviar, string rota, CancellationToken ct)
    {
        try
        {
            using var resposta = await enviar();

            if (!resposta.IsSuccessStatusCode)
            {
                // O corpo NÃO vai para a mensagem: pode ecoar PII. O status basta.
                _log.LogWarning("Tecnofit {Rota} respondeu HTTP {Status}", Rotulo(rota), (int)resposta.StatusCode);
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
            return new Resposta(Resultado<JsonElement>.Falha($"a Tecnofit devolveu uma resposta ilegível em {Rotulo(rota)}"), null, null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Resposta(Resultado<JsonElement>.Falha($"a Tecnofit demorou demais para responder em {Rotulo(rota)}"), null, null);
        }
        catch (HttpRequestException e)
        {
            _log.LogWarning(e, "Tecnofit {Rota}: falha de rede", Rotulo(rota));
            return new Resposta(Resultado<JsonElement>.Falha("não foi possível falar com a Tecnofit agora"), null, null);
        }
    }

    internal static string MensagemDeStatus(HttpStatusCode status, string rota) => status switch
    {
        HttpStatusCode.Unauthorized =>
            "a Tecnofit recusou o acesso (HTTP 401) — confira a API_KEY e a API_SECRET e se a chave está ativa",
        HttpStatusCode.Forbidden =>
            $"a chave não tem permissão para {Rotulo(rota)} (HTTP 403) — marque essa consulta nas permissões da chave, em Gerencial → API ABERTA",
        HttpStatusCode.TooManyRequests =>
            "a Tecnofit recusou por limite de requisições (HTTP 429) — tente de novo em alguns minutos",
        HttpStatusCode.NotFound =>
            $"a Tecnofit não reconheceu o endereço {Rotulo(rota)} (HTTP 404)",
        HttpStatusCode.UnprocessableEntity =>
            $"a Tecnofit recusou os parâmetros de {Rotulo(rota)} (HTTP 422)",
        _ when (int)status >= 500 =>
            $"a Tecnofit está indisponível agora (HTTP {(int)status})",
        _ => $"a Tecnofit respondeu HTTP {(int)status} em {Rotulo(rota)}",
    };

    /// <summary>Só o caminho: a query string pode levar CPF ou e-mail.</summary>
    internal static string Rotulo(string rota)
    {
        var i = rota.IndexOf('?', StringComparison.Ordinal);
        return "/" + (i < 0 ? rota : rota[..i]);
    }
}
