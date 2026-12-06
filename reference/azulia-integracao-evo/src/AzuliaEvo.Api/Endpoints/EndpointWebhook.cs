using System.Text.Json;
using AzuliaEvo.Api.Seguranca;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Catraca;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Api.Endpoints;

/// <summary>
/// <c>POST /webhooks/evo/{token}</c> — por onde a EVO entrega eventos no plano Pro.
/// </summary>
/// <remarks>
/// <para>
/// O token no caminho é a ÚNICA coisa que diz de qual escola é o evento. Nenhum
/// campo do corpo decide isso — na Pacto, a defesa por código de unidade no corpo
/// procurava um campo que o corpo real não tinha e nunca disparou.
/// </para>
/// <para>
/// Token desconhecido ou expirado: 404 seco, sem gravar nada (não há escola a quem
/// atribuir). Token válido: <b>200 sempre</b> que o evento foi registrado, mesmo
/// que ignorado — um 4xx faria a EVO reenviar em laço algo que nunca será aceito.
/// </para>
/// </remarks>
public static class EndpointWebhook
{
    /// <summary>Corpo maior que isto não é passagem de catraca.</summary>
    private const int TamanhoMaximo = 256 * 1024;

    public static void MapEndpointWebhook(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapPost("/webhooks/evo/{token}", ReceberAsync);
    }

    private static async Task<IResult> ReceberAsync(
        string token,
        HttpRequest req,
        IRepositorioEvo evo,
        ProcessadorDeAcesso processador,
        TimeProvider tempo,
        CancellationToken ct)
    {
        if (!token.StartsWith(TokensWebhook.Prefixo, StringComparison.Ordinal) || token.Length > 100)
        {
            return Results.NotFound();
        }

        var registro = await evo.ResolverTokenAsync(TokensWebhook.Sha256(token), ct);
        if (!registro.Ok)
        {
            // Banco fora: 503 para a EVO tentar de novo mais tarde.
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (registro.Valor is not { } t || !t.ValeEm(tempo.GetUtcNow()))
        {
            return Results.NotFound();
        }

        if (req.ContentLength > TamanhoMaximo)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        JsonElement corpo;
        try
        {
            using var doc = await JsonDocument.ParseAsync(req.Body, cancellationToken: ct);
            corpo = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            await evo.RegistrarEventoAsync(
                new EventoEvo
                {
                    SchoolId = t.SchoolId,
                    Origin = OrigensAcesso.Webhook,
                    EventType = "desconhecido",
                    Status = StatusEvento.Erro,
                    Detail = "corpo do webhook não é JSON",
                    TokenId = t.Id,
                },
                null,
                ct);
            return Results.Ok(new { ok = true });
        }

        var cfgR = await evo.ObterConfigAsync(t.SchoolId, ct);
        if (!cfgR.Ok || cfgR.Valor is not { } cfg)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var tipo = LeitorDeWebhook.TipoDoEvento(corpo);

        if (!cfg.TurnstileActive || cfg.AccessMode != ModosAcesso.Webhook)
        {
            await Ignorar(evo, t, tipo, corpo, "catraca desligada ou em modo polling — evento registrado e não processado", ct);
            return Results.Ok(new { ok = true });
        }

        var passagens = LeitorDeWebhook.Passagens(corpo);
        if (passagens.Count == 0)
        {
            // Não é passagem (cadastro, venda…) ou o formato é outro. Fica no log com
            // o corpo bruto: é a fase de escuta que vai dizer o que a EVO manda.
            // E NUNCA cria aluno, seja qual for o evento.
            await Ignorar(evo, t, tipo, corpo, $"evento \"{tipo}\" sem formato de passagem na catraca — registrado para análise", ct);
            return Results.Ok(new { ok = true });
        }

        foreach (var entrada in passagens)
        {
            if (EvoMapeador.ParaAcesso(entrada) is { } acesso)
            {
                await processador.ProcessarAsync(cfg, acesso, OrigensAcesso.Webhook, t.Id, corpo, ct);
            }
        }

        return Results.Ok(new { ok = true });
    }

    private static Task Ignorar(IRepositorioEvo evo, TokenWebhook t, string tipo, JsonElement corpo, string detalhe, CancellationToken ct) =>
        evo.RegistrarEventoAsync(
            new EventoEvo
            {
                SchoolId = t.SchoolId,
                Origin = OrigensAcesso.Webhook,
                EventType = tipo,
                Status = StatusEvento.Ignorado,
                Detail = detalhe,
                TokenId = t.Id,
            },
            corpo,
            ct);
}
