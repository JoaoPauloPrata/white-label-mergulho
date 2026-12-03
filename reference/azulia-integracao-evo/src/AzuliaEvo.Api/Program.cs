using AzuliaEvo.Api.Endpoints;
using AzuliaEvo.Api.Seguranca;
using AzuliaEvo.Api.Workers;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Catraca;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Evo;
using AzuliaEvo.Core.NextFit;
using AzuliaEvo.Core.Tecnofit;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ── Configuração obrigatória ──────────────────────────────────────────────────
// Recusa subir sem o que precisa, dizendo QUAL falta. Segredo vem de variável de
// ambiente do host — nunca de arquivo do repositório.
string Exigir(string nome) =>
    config[nome] is { Length: > 0 } v
        ? v
        : throw new InvalidOperationException($"variável de ambiente {nome} não configurada (ver .env.example)");

var supabase = new OpcoesSupabase
{
    Url = config["AZULIA_SUPABASE_URL"] ?? "https://dhpqltasfgcbcmrqokra.supabase.co",
    ServiceRoleKey = Exigir("AZULIA_SERVICE_ROLE_KEY"),
};

// Railway/Fly/Render injetam PORT.
if (config["PORT"] is { Length: > 0 } porta)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{porta}");
}

// ── Serviços ──────────────────────────────────────────────────────────────────
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(supabase);
builder.Services.AddSingleton(sp => new ClienteSupabase(
    new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = TimeSpan.FromSeconds(30),
    },
    sp.GetRequiredService<OpcoesSupabase>()));

builder.Services.AddSingleton<RepositorioAzulia>();
builder.Services.AddSingleton<IRepositorioEvo>(sp => sp.GetRequiredService<RepositorioAzulia>());
builder.Services.AddSingleton<IRepositorioAlunos>(sp => sp.GetRequiredService<RepositorioAzulia>());

builder.Services.AddHttpClient("evo", c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddSingleton<IFabricaClienteEvo>(sp => new FabricaClienteEvo(
    () => sp.GetRequiredService<IHttpClientFactory>().CreateClient("evo"),
    sp.GetRequiredService<IRepositorioEvo>(),
    sp.GetRequiredService<ILoggerFactory>()));

builder.Services.AddSingleton<ServicoDeSincronizacao>();
builder.Services.AddSingleton<ProcessadorDeAcesso>();
builder.Services.AddSingleton<ServicoDePolling>();
builder.Services.AddScoped<EndpointsEvo.Contexto>();

// ── Tecnofit ── mesma API, mesmo banco, tabelas `tecnofit_*` ──────────────────
// O limitador e o cache de token são singletons de propósito: o limite da
// Tecnofit é por IP, e todas as escolas saem por este mesmo processo.
builder.Services.AddSingleton<IRepositorioTecnofit>(sp => new RepositorioTecnofit(
    sp.GetRequiredService<ClienteSupabase>(),
    sp.GetRequiredService<RepositorioAzulia>()));
builder.Services.AddSingleton(sp => new LimitadorTecnofit(sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<ICofreDeTokens, CofreDeTokens>();
builder.Services.AddHttpClient("tecnofit", c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddSingleton<IFabricaClienteTecnofit>(sp => new FabricaClienteTecnofit(
    () => sp.GetRequiredService<IHttpClientFactory>().CreateClient("tecnofit"),
    sp.GetRequiredService<IRepositorioTecnofit>(),
    sp.GetRequiredService<LimitadorTecnofit>(),
    sp.GetRequiredService<ICofreDeTokens>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILoggerFactory>()));
builder.Services.AddSingleton<ServicoDeSincronizacaoTecnofit>();
builder.Services.AddSingleton<ProcessadorDeAcessoTecnofit>();
builder.Services.AddSingleton<ServicoDePollingTecnofit>();
builder.Services.AddScoped<EndpointsTecnofit.Contexto>();

// ── Next Fit ── mesma API, mesmo banco, tabelas `nextfit_*` ───────────────────
// Só conciliação: a API Pública da Next Fit não tem acessos de catraca.
builder.Services.AddSingleton<IRepositorioNextFit>(sp => new RepositorioNextFit(
    sp.GetRequiredService<ClienteSupabase>(),
    sp.GetRequiredService<RepositorioAzulia>()));
builder.Services.AddHttpClient("nextfit", c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddSingleton<IFabricaClienteNextFit>(sp => new FabricaClienteNextFit(
    () => sp.GetRequiredService<IHttpClientFactory>().CreateClient("nextfit"),
    sp.GetRequiredService<IRepositorioNextFit>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILoggerFactory>()));
builder.Services.AddSingleton<ServicoDeSincronizacaoNextFit>();
builder.Services.AddScoped<EndpointsNextFit.Contexto>();
builder.Services.AddScoped<ExigirAdminAzulia>();

// Os workers escrevem no banco de produção do Azulia. Ficam DESLIGADOS a menos que
// o host diga o contrário — rodar a API na máquina de alguém nunca deve, sozinho,
// disparar a conciliação de todas as escolas.
if (string.Equals(config["WORKERS_ATIVOS"], "true", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHostedService<ReconciliacaoDiariaWorker>();
    builder.Services.AddHostedService<PollingCatracaWorker>();
    builder.Services.AddHostedService<ReconciliacaoTecnofitWorker>();
    builder.Services.AddHostedService<PollingCatracaTecnofitWorker>();
    builder.Services.AddHostedService<ReconciliacaoNextFitWorker>();
}

// CORS: só as origens do Azulia (as telas /integracao-evo, /integracao-tecnofit e
// /integracao-nextfit).
// Entrada "*.dominio" aceita subdomínios (as prévias da Lovable). Nunca "*": a
// tela manda o token de sessão do admin.
var origens = (config["CORS_ORIGENS"] ?? "https://plataformaazulia.lovable.app")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .SetIsOriginAllowed(origem => Cors.OrigemPermitida(origem, origens))
    .WithMethods("GET", "POST", "PUT", "DELETE")
    .WithHeaders("Authorization", "Content-Type")
    .SetPreflightMaxAge(TimeSpan.FromHours(1))));

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);

var app = builder.Build();

app.UseCors();

app.MapGet("/saude", () => Results.Ok(new { ok = true }));
app.MapEndpointsEvo();
app.MapEndpointsTecnofit();
app.MapEndpointsNextFit();
app.MapEndpointWebhook();

app.Run();

/// <summary>Exposto para os testes de integração subirem a API em memória.</summary>
public partial class Program;
