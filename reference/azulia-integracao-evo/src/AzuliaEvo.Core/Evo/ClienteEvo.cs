using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.Evo;

/// <summary>Credencial EVO de UMA escola. A secret key existe aqui só durante o uso.</summary>
public sealed record CredencialEvo(string BaseUrl, string Dns, string SecretKey, long? IdBranch)
{
    public const string BaseUrlPadrao = "https://evo-integracao-api.w12app.com.br";

    /// <summary>Nunca imprime a secret key — nem em log, nem em exceção.</summary>
    public override string ToString() => $"CredencialEvo {{ Dns = {Dns}, IdBranch = {IdBranch} }}";
}

/// <summary>O que esta integração pede à EVO. Interface para os testes não falarem com a EVO real.</summary>
public interface IClienteEvo
{
    /// <summary>Quantas requisições este cliente já fez — vai para <c>evo_sync_runs.api_calls</c>.</summary>
    int RequisicoesFeitas { get; }

    Task<Resultado<int>> TestarAsync(CancellationToken ct);

    Task<Resultado<IReadOnlyList<EvoUnidade>>> ListarUnidadesAsync(CancellationToken ct);

    Task<Resultado<IReadOnlyList<EvoGrupo>>> ListarGruposAsync(CancellationToken ct);

    Task<Resultado<IReadOnlyList<EvoPlano>>> ListarPlanosAsync(CancellationToken ct);

    /// <param name="alteradosDesde">
    /// Nulo = varredura completa, só ativos. Preenchido = só quem mudou desde a
    /// data, ativos E inativos (é assim que a rodada incremental vê quem cancelou).
    /// </param>
    Task<Resultado<IReadOnlyList<EvoMembro>>> ListarMembrosAsync(DateOnly? alteradosDesde, CancellationToken ct);

    /// <summary>Passagens na catraca entre dois instantes de PAREDE da academia.</summary>
    Task<Resultado<IReadOnlyList<EvoEntrada>>> ListarAcessosAsync(DateTime de, DateTime ate, CancellationToken ct);

    Task<Resultado<EvoConsumo>> ConsumoAsync(CancellationToken ct);

    Task<Resultado<long?>> RegistrarWebhookAsync(string eventType, string urlCallback, CancellationToken ct);

    Task<Resultado<Nada>> RemoverWebhookAsync(long idWebhook, CancellationToken ct);
}

/// <summary>
/// Cliente HTTP da EVO para uma escola.
/// </summary>
/// <remarks>
/// <para>
/// <b>Autenticação Basic</b>: usuário = DNS da academia, senha = secret key.
/// </para>
/// <para>
/// <b>Cota.</b> Antes de CADA requisição, <c>reservar</c> é chamado — ele grava a
/// reserva no banco (<c>evo_reservar_requisicoes</c>) e pode recusar. Recusa vira
/// falha como qualquer outra: uma varredura que não pôde terminar por cota é uma
/// varredura incompleta, e a Trava A impede que ela desative alguém.
/// </para>
/// <para>
/// <b>Mensagens de erro</b> são para o admin na tela. Nunca carregam a query
/// string (que pode levar nome e documento) nem o corpo da resposta.
/// </para>
/// </remarks>
public sealed class ClienteEvo : IClienteEvo
{
    /// <summary>Tamanho de página. A EVO aceita até 10.000; 500 equilibra cota e tamanho de resposta.</summary>
    public const int TamanhoPagina = 500;

    /// <summary>Rede de segurança: 100 páginas de 500 = 50 mil registros, muito além de qualquer academia.</summary>
    internal const int MaxPaginas = 100;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly CredencialEvo _credencial;
    private readonly Func<CancellationToken, Task<Resultado<Nada>>> _reservar;
    private readonly ILogger _log;
    private int _requisicoes;

    public ClienteEvo(
        HttpClient http,
        CredencialEvo credencial,
        Func<CancellationToken, Task<Resultado<Nada>>> reservar,
        ILogger log)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(credencial);
        ArgumentNullException.ThrowIfNull(reservar);
        ArgumentNullException.ThrowIfNull(log);

        _http = http;
        _credencial = credencial;
        _reservar = reservar;
        _log = log;

        _http.BaseAddress = new Uri(credencial.BaseUrl.TrimEnd('/') + "/");
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credencial.Dns}:{credencial.SecretKey}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public int RequisicoesFeitas => _requisicoes;

    public async Task<Resultado<int>> TestarAsync(CancellationToken ct)
    {
        // Uma requisição só. A EVO não devolve total, então o número é "quantos
        // ativos vieram numa página" — a tela diz "500+" quando bate no teto.
        var r = await ListaAsync($"api/v2/members?status=1&take={TamanhoPagina}&skip=0{Filial()}", ct);
        return r.Ok ? r.Valor.Count : r.PropagarFalha<int>();
    }

    public async Task<Resultado<IReadOnlyList<EvoUnidade>>> ListarUnidadesAsync(CancellationToken ct)
    {
        // O formato da resposta não é documentado em detalhe; lemos o id e o nome
        // pelos nomes de campo mais prováveis, sem assumir um só.
        var r = await ListaAsync("api/v1/configuration/group-branches", ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<IReadOnlyList<EvoUnidade>>();
        }

        var unidades = new List<EvoUnidade>();
        foreach (var item in r.Valor)
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var id = LerLong(item, "idBranch", "branchId", "id");
            var nome = LerTexto(item, "name", "branchName", "fantasyName", "nome", "description");
            if (id is > 0 && nome is not null)
            {
                unidades.Add(new EvoUnidade(id.Value, nome));
            }
        }

        return unidades.DistinctBy(u => u.Id).OrderBy(u => u.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<Resultado<IReadOnlyList<EvoGrupo>>> ListarGruposAsync(CancellationToken ct)
    {
        var r = await PaginarAsync<EvoAtividade>((take, skip) => $"api/v1/activities?take={take}&skip={skip}{Filial()}", ct);
        return r.Ok ? Resultado<IReadOnlyList<EvoGrupo>>.Sucesso(EvoMapeador.GruposDoCatalogo(r.Valor)) : r.PropagarFalha<IReadOnlyList<EvoGrupo>>();
    }

    /// <remarks>
    /// SEM <c>active=true</c>, de propósito: um plano que a academia parou de vender
    /// continua sendo o contrato vigente de quem o comprou. Tirá-lo do escopo faria
    /// esses alunos parecerem "ausentes" na varredura e serem desativados.
    /// </remarks>
    public Task<Resultado<IReadOnlyList<EvoPlano>>> ListarPlanosAsync(CancellationToken ct) =>
        PaginarAsync<EvoPlano>(
            (take, skip) => $"api/v3/membership?showActivitiesGroups=true&take={take}&skip={skip}{Filial()}",
            ct);

    public Task<Resultado<IReadOnlyList<EvoMembro>>> ListarMembrosAsync(DateOnly? alteradosDesde, CancellationToken ct)
    {
        var filtro = alteradosDesde is { } d
            ? "&updateDate=" + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : "&status=1";

        return PaginarAsync<EvoMembro>(
            (take, skip) => $"api/v2/members?showMemberships=true&showsResponsibles=true{filtro}&take={take}&skip={skip}{Filial()}",
            ct);
    }

    public async Task<Resultado<IReadOnlyList<EvoEntrada>>> ListarAcessosAsync(DateTime de, DateTime ate, CancellationToken ct)
    {
        // Formato "s" SEM offset: mandar fuso faria a EVO ler a janela noutro fuso.
        var ini = de.ToString("s", CultureInfo.InvariantCulture);
        var fim = ate.ToString("s", CultureInfo.InvariantCulture);

        var r = await PaginarAsync<EvoEntrada>(
            (take, skip) => $"api/v1/entries?registerDateStart={ini}&registerDateEnd={fim}&take={take}&skip={skip}",
            ct);

        if (!r.Ok || _credencial.IdBranch is not { } filial)
        {
            return r;
        }

        // `/entries` não documenta filtro por unidade; filtramos aqui pelo campo da resposta.
        return r.Valor.Where(e => e.IdBranch is null || e.IdBranch == filial).ToList();
    }

    public async Task<Resultado<EvoConsumo>> ConsumoAsync(CancellationToken ct)
    {
        var r = await ObterJsonAsync("api/v1/configuration/api-usage", ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<EvoConsumo>();
        }

        var raiz = r.Valor;
        if (raiz.ValueKind == JsonValueKind.Array)
        {
            raiz = raiz.EnumerateArray().LastOrDefault();
        }

        if (raiz.ValueKind != JsonValueKind.Object)
        {
            return new EvoConsumo(null, null);
        }

        var hits = LerLong(raiz, "totalHits", "hits", "requests", "total");
        var custo = LerDecimal(raiz, "totalCost", "cost", "value");
        return new EvoConsumo(hits is { } h ? (int)Math.Min(h, int.MaxValue) : null, custo);
    }

    public async Task<Resultado<long?>> RegistrarWebhookAsync(string eventType, string urlCallback, CancellationToken ct)
    {
        var reserva = await ReservarAsync(ct);
        if (!reserva.Ok)
        {
            return reserva.PropagarFalha<long?>();
        }

        var corpo = new EvoWebhookRequisicao { EventType = eventType, UrlCallback = urlCallback, IdBranch = _credencial.IdBranch };
        var r = await EnviarAsync(() => _http.PostAsJsonAsync("api/v1/webhook", corpo, Json, ct), "api/v1/webhook", ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<long?>();
        }

        // A resposta pode trazer o id do webhook criado; se não trouxer, a remoção
        // posterior procura pela URL em `GET /api/v2/webhook`.
        return r.Valor.ValueKind == JsonValueKind.Object ? LerLong(r.Valor, "idWebhook", "id") : null;
    }

    public async Task<Resultado<Nada>> RemoverWebhookAsync(long idWebhook, CancellationToken ct)
    {
        var reserva = await ReservarAsync(ct);
        if (!reserva.Ok)
        {
            return reserva;
        }

        var rota = $"api/v1/webhook?IdWebhook={idWebhook.ToString(CultureInfo.InvariantCulture)}";
        var r = await EnviarAsync(() => _http.DeleteAsync(rota, ct), rota, ct);
        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    // ── Infra ────────────────────────────────────────────────────────────────

    private string Filial() =>
        _credencial.IdBranch is { } id ? "&idBranch=" + id.ToString(CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>
    /// Todas as páginas, ou falha. Uma página que falhe derruba a varredura
    /// inteira — e bater no teto de páginas também, porque o resto da lista
    /// ficaria de fora em silêncio.
    /// </summary>
    internal async Task<Resultado<IReadOnlyList<T>>> PaginarAsync<T>(Func<int, int, string> rota, CancellationToken ct)
    {
        var todos = new List<T>();

        for (var pagina = 0; pagina < MaxPaginas; pagina++)
        {
            var r = await ListaAsync(rota(TamanhoPagina, pagina * TamanhoPagina), ct);
            if (!r.Ok)
            {
                return r.PropagarFalha<IReadOnlyList<T>>();
            }

            foreach (var item in r.Valor)
            {
                var valor = item.Deserialize<T>(Json);
                if (valor is not null)
                {
                    todos.Add(valor);
                }
            }

            if (r.Valor.Count < TamanhoPagina)
            {
                return todos;
            }
        }

        return Resultado<IReadOnlyList<T>>.Falha(
            $"a listagem da EVO passou de {MaxPaginas} páginas e foi interrompida sem aplicar nada");
    }

    /// <summary>Um GET que devolve lista — aceita array direto ou objeto com a lista dentro.</summary>
    private async Task<Resultado<IReadOnlyList<JsonElement>>> ListaAsync(string rota, CancellationToken ct)
    {
        var r = await ObterJsonAsync(rota, ct);
        if (!r.Ok)
        {
            return r.PropagarFalha<IReadOnlyList<JsonElement>>();
        }

        var raiz = r.Valor;
        if (raiz.ValueKind == JsonValueKind.Object)
        {
            foreach (var nome in new[] { "list", "data", "items", "content", "result", "results" })
            {
                if (raiz.TryGetProperty(nome, out var dentro) && dentro.ValueKind == JsonValueKind.Array)
                {
                    raiz = dentro;
                    break;
                }
            }
        }

        if (raiz.ValueKind == JsonValueKind.Null || raiz.ValueKind == JsonValueKind.Undefined)
        {
            return Array.Empty<JsonElement>();
        }

        if (raiz.ValueKind != JsonValueKind.Array)
        {
            return Resultado<IReadOnlyList<JsonElement>>.Falha(
                $"a EVO respondeu num formato inesperado em {Rotulo(rota)} — nada foi aplicado");
        }

        return raiz.EnumerateArray().Select(e => e.Clone()).ToList();
    }

    private async Task<Resultado<JsonElement>> ObterJsonAsync(string rota, CancellationToken ct)
    {
        var reserva = await ReservarAsync(ct);
        if (!reserva.Ok)
        {
            return reserva.PropagarFalha<JsonElement>();
        }

        return await EnviarAsync(() => _http.GetAsync(rota, ct), rota, ct);
    }

    private async Task<Resultado<Nada>> ReservarAsync(CancellationToken ct)
    {
        var r = await _reservar(ct);
        if (r.Ok)
        {
            Interlocked.Increment(ref _requisicoes);
        }

        return r;
    }

    private async Task<Resultado<JsonElement>> EnviarAsync(Func<Task<HttpResponseMessage>> enviar, string rota, CancellationToken ct)
    {
        try
        {
            using var resposta = await enviar();

            if (!resposta.IsSuccessStatusCode)
            {
                // O corpo NÃO vai para a mensagem: pode ecoar PII ou o próprio
                // cabeçalho de autenticação. O status basta para o admin agir.
                _log.LogWarning("EVO {Rota} respondeu HTTP {Status}", Rotulo(rota), (int)resposta.StatusCode);
                return Resultado<JsonElement>.Falha(MensagemDeStatus(resposta.StatusCode, rota));
            }

            var texto = await resposta.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(texto))
            {
                return default(JsonElement);
            }

            using var doc = JsonDocument.Parse(texto);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Resultado<JsonElement>.Falha($"a EVO devolveu uma resposta ilegível em {Rotulo(rota)}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return Resultado<JsonElement>.Falha($"a EVO demorou demais para responder em {Rotulo(rota)}");
        }
        catch (HttpRequestException e)
        {
            _log.LogWarning(e, "EVO {Rota}: falha de rede", Rotulo(rota));
            return Resultado<JsonElement>.Falha("não foi possível falar com a EVO agora");
        }
    }

    internal static string MensagemDeStatus(HttpStatusCode status, string rota) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            $"a EVO recusou a credencial (HTTP {(int)status}) — confira o DNS da academia e a secret key",
        HttpStatusCode.TooManyRequests =>
            "a EVO recusou por limite de requisições (HTTP 429) — a cota do plano da academia pode ter acabado",
        HttpStatusCode.NotFound =>
            $"a EVO não reconheceu o endereço {Rotulo(rota)} (HTTP 404) — pode não estar liberado no plano da academia",
        _ when (int)status >= 500 =>
            $"a EVO está indisponível agora (HTTP {(int)status})",
        _ => $"a EVO respondeu HTTP {(int)status} em {Rotulo(rota)}",
    };

    /// <summary>Só o caminho: a query string pode levar nome e documento.</summary>
    internal static string Rotulo(string rota)
    {
        var i = rota.IndexOf('?', StringComparison.Ordinal);
        return "/" + (i < 0 ? rota : rota[..i]);
    }

    private static long? LerLong(JsonElement obj, params string[] nomes)
    {
        foreach (var p in obj.EnumerateObject())
        {
            if (!nomes.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out var n))
            {
                return n;
            }

            if (p.Value.ValueKind == JsonValueKind.String &&
                long.TryParse(p.Value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s))
            {
                return s;
            }
        }

        return null;
    }

    private static decimal? LerDecimal(JsonElement obj, params string[] nomes)
    {
        foreach (var p in obj.EnumerateObject())
        {
            if (nomes.Contains(p.Name, StringComparer.OrdinalIgnoreCase) &&
                p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetDecimal(out var d))
            {
                return d;
            }
        }

        return null;
    }

    private static string? LerTexto(JsonElement obj, params string[] nomes)
    {
        foreach (var nome in nomes)
        {
            foreach (var p in obj.EnumerateObject())
            {
                if (string.Equals(p.Name, nome, StringComparison.OrdinalIgnoreCase) &&
                    p.Value.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(p.Value.GetString()))
                {
                    return p.Value.GetString()!.Trim();
                }
            }
        }

        return null;
    }
}
