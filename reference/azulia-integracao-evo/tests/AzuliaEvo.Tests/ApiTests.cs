using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AzuliaEvo.Api.Seguranca;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Evo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static AzuliaEvo.Tests.Montar;

namespace AzuliaEvo.Tests;

/// <summary>A API inteira em memória, com banco, EVO e Auth falsos.</summary>
public sealed class ApiTests : IDisposable
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly Guid _usuario = Guid.NewGuid();
    private readonly BancoFalso _banco = new();
    private readonly EvoFalsa _evo = new();
    private readonly WebApplicationFactory<Program> _fabrica;

    public ApiTests()
    {
        _banco.Config = Config(_escola) with { TurnstileActive = true, AccessMode = ModosAcesso.Webhook, ApiPlan = PlanosApi.Pro };

        // O Auth do Supabase falso: o token "valido" pertence a _usuario.
        var auth = new HandlerFalso(req =>
            req.Headers.Authorization?.Parameter == "valido"
                ? HandlerFalso.Json(new { id = _usuario })
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));

        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("AZULIA_SERVICE_ROLE_KEY", "chave-de-teste");
            b.UseSetting("API_PUBLIC_BASE_URL", "https://api.teste");
            b.ConfigureServices(s =>
            {
                s.RemoveAll<RepositorioAzulia>();
                s.RemoveAll<IRepositorioEvo>();
                s.RemoveAll<IRepositorioAlunos>();
                s.RemoveAll<IFabricaClienteEvo>();
                s.RemoveAll<ClienteSupabase>();
                s.AddSingleton<IRepositorioEvo>(_banco);
                s.AddSingleton<IRepositorioAlunos>(_banco);
                s.AddSingleton<IFabricaClienteEvo>(new FabricaFalsa(_evo));
                s.AddSingleton(new ClienteSupabase(new HttpClient(auth), new OpcoesSupabase { Url = "https://sb.teste", ServiceRoleKey = "x" }));
            });
        });
    }

    public void Dispose() => _fabrica.Dispose();

    private HttpClient Cliente(string? token = "valido")
    {
        var c = _fabrica.CreateClient();
        if (token is not null)
        {
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return c;
    }

    private string RegistrarToken(bool revogado = false)
    {
        var token = TokensWebhook.Novo();
        _banco.Tokens[TokensWebhook.Sha256(token)] = new TokenWebhook
        {
            Id = Guid.NewGuid(),
            SchoolId = _escola,
            TokenPrefix = TokensWebhook.PrefixoExibido(token),
            RevokedAt = revogado ? DateTimeOffset.UtcNow : null,
        };
        return token;
    }

    // ── webhook ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Webhook_com_token_desconhecido_e_404_e_nao_grava_nada()
    {
        var r = await Cliente(null).PostAsJsonAsync($"/webhooks/evo/{TokensWebhook.Novo()}", new { idMember = 5, date = "2026-10-06T08:00:00" });

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Empty(_banco.Eventos);
    }

    [Fact]
    public async Task Webhook_com_token_revogado_e_404()
    {
        var token = RegistrarToken(revogado: true);

        var r = await Cliente(null).PostAsJsonAsync($"/webhooks/evo/{token}", new { idMember = 5, date = "2026-10-06T08:00:00" });

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Empty(_banco.Eventos);
    }

    [Fact]
    public async Task Webhook_de_cadastro_e_registrado_ignorado_e_nunca_cria_aluno()
    {
        var token = RegistrarToken();

        var r = await Cliente(null).PostAsJsonAsync(
            $"/webhooks/evo/{token}",
            new { eventType = "CreateMember", data = new { idMember = 77, firstName = "Visitante" } });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var e = Assert.Single(_banco.Eventos);
        Assert.Equal((StatusEvento.Ignorado, "CreateMember"), (e.Status, e.EventType));
        Assert.Empty(_banco.Criados);
    }

    [Fact]
    public async Task Webhook_de_passagem_e_processado_pelo_mesmo_caminho_do_polling()
    {
        _banco.Config = _banco.Config! with { AutoAttendanceActive = true };
        _banco.AlunosDaCatraca[5] = new AlunoDaCatraca(Guid.NewGuid(), "Ana", true);
        var token = RegistrarToken();

        var r = await Cliente(null).PostAsJsonAsync(
            $"/webhooks/evo/{token}",
            new { idMember = 5, date = "2026-10-06T08:10:00", entryAction = "Entry", idTurnstile = 1 });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Single(_banco.Presencas);
        Assert.Equal(StatusEvento.Processado, _banco.Eventos.Single().Status);
    }

    [Fact]
    public async Task Webhook_com_catraca_desligada_registra_e_responde_200()
    {
        // 200 e não 4xx: um 4xx faria a EVO reenviar em laço algo que nunca será aceito.
        _banco.Config = _banco.Config! with { TurnstileActive = false };
        var token = RegistrarToken();

        var r = await Cliente(null).PostAsJsonAsync($"/webhooks/evo/{token}", new { idMember = 5, date = "2026-10-06T08:00:00" });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(StatusEvento.Ignorado, _banco.Eventos.Single().Status);
        Assert.Empty(_banco.Presencas);
    }

    // ── autenticação da tela ──────────────────────────────────────────────────

    [Fact]
    public async Task Tela_sem_sessao_e_401()
    {
        var r = await Cliente(null).GetAsync($"/v1/escolas/{_escola}/evo");
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Tela_com_sessao_invalida_e_401()
    {
        var r = await Cliente("forjado").GetAsync($"/v1/escolas/{_escola}/evo");
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Quem_nao_e_admin_Azulia_leva_403()
    {
        _banco.Admin = false;
        var r = await Cliente().GetAsync($"/v1/escolas/{_escola}/evo");
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Escola_que_nao_escolheu_EVO_leva_409_VENDOR_MISMATCH()
    {
        _banco.Escola = _banco.Escola with { IntegrationVendor = "pacto" };
        var r = await Cliente().GetAsync($"/v1/escolas/{_escola}/evo");

        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Contains("VENDOR_MISMATCH", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tela_nao_devolve_a_secret_key()
    {
        var r = await Cliente().GetAsync($"/v1/escolas/{_escola}/evo");
        var corpo = await r.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain("segredo-de-teste", corpo, StringComparison.Ordinal);
        Assert.Contains("\"configurada\":true", corpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plus_nao_aceita_webhook()
    {
        var r = await Cliente().PutAsJsonAsync($"/v1/escolas/{_escola}/evo/plano", new { plano = "plus", modoCatraca = "webhook" });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(_banco.AtualizacoesConfig);
    }

    [Fact]
    public async Task Polling_que_estoura_a_cota_do_Plus_e_recusado()
    {
        _banco.Config = _banco.Config! with { ApiPlan = PlanosApi.Plus };

        // 15 em 15 min, das 6h às 22h = 65 leituras/dia ≈ 1.950/mês.
        var r = await Cliente().PutAsJsonAsync($"/v1/escolas/{_escola}/evo/polling", new { intervaloMinutos = 15, janelaInicio = "06:00", janelaFim = "22:00" });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("cota", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ligar_conciliacao_sem_grupo_de_atividade_e_recusado()
    {
        _banco.Config = _banco.Config! with { ActivityGroupIds = [], ActivityGroupNames = [] };

        var r = await Cliente().PutAsJsonAsync($"/v1/escolas/{_escola}/evo/reconciliacao", new { ativa = true });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Previa_devolve_o_plano_e_nao_escreve_aluno()
    {
        _evo.Planos.Add(PlanoDeNatacao());
        _evo.Membros.Add(Membro(1, "Ana"));

        var r = await Cliente().PostAsJsonAsync($"/v1/escolas/{_escola}/evo/sincronizacoes", new { aplicar = false });
        var corpo = await r.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("\"toCreate\"", corpo, StringComparison.Ordinal);
        Assert.Empty(_banco.Criados);
    }

    [Fact]
    public async Task Rotacao_revoga_quem_ja_estava_em_graca_e_so_da_graca_ao_vigente()
    {
        var r = await Cliente().PostAsJsonAsync($"/v1/escolas/{_escola}/evo/webhook", new { rotacionar = true, registrarNaEvo = false });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Collection(
            _banco.AtualizacoesTokens,
            a => Assert.Equal(("grace_until=not.is.null", true), (a.Filtro, a.Campos.ContainsKey("revoked_at"))),
            a => Assert.Equal(("grace_until=is.null", true), (a.Filtro, a.Campos.ContainsKey("grace_until") && !a.Campos.ContainsKey("revoked_at"))));
        Assert.Contains("https://api.teste/webhooks/evo/aze_", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Webhook_so_no_plano_Pro()
    {
        _banco.Config = _banco.Config! with { ApiPlan = PlanosApi.Plus, AccessMode = ModosAcesso.Polling };

        var r = await Cliente().PostAsJsonAsync($"/v1/escolas/{_escola}/evo/webhook", new { rotacionar = false, registrarNaEvo = false });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(_banco.AtualizacoesTokens);
    }

    // ── CORS ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("https://plataformaazulia.lovable.app", true)]
    [InlineData("https://id-preview--abc.lovable.app", true)]
    [InlineData("https://evil-lovable.app", false)]
    [InlineData("http://x.lovable.app", false)]
    [InlineData("https://plataformaazulia.lovable.app.evil.com", false)]
    [InlineData("null", false)]
    public void Cors_so_aceita_as_origens_do_Azulia(string origem, bool aceita) =>
        Assert.Equal(aceita, Cors.OrigemPermitida(origem, ["https://plataformaazulia.lovable.app", "*.lovable.app"]));
}
