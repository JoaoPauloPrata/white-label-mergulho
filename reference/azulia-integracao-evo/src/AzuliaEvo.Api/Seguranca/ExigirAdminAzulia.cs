using AzuliaEvo.Core.Azulia;

namespace AzuliaEvo.Api.Seguranca;

/// <summary>Quem chamou e para qual escola — preenchido pelo filtro.</summary>
public sealed record Chamador(Guid UserId, EscolaAzulia Escola);

/// <summary>
/// O sistema que a escola precisa ter escolhido para usar um grupo de endpoints.
/// Sem esta marca no grupo, o filtro exige <c>evo</c> — o comportamento de antes.
/// </summary>
public sealed record VendorExigido(string Vendor);

/// <summary>
/// As duas checagens das server functions da Pacto, feitas aqui:
/// <c>exigirAdminAzulia</c> (o token de sessão é de alguém em <c>azulia_admins</c>) e
/// <c>exigirVendorPacto</c> (a escola escolheu <c>evo</c> — ou <c>tecnofit</c>, conforme o
/// <see cref="VendorExigido"/> do grupo — em <c>/integracoes</c>).
/// </summary>
/// <remarks>
/// <para>
/// O navegador manda o token de sessão do Supabase em <c>Authorization: Bearer</c>.
/// Validamos chamando o próprio Auth do Supabase — o mesmo que
/// <c>admin.auth.getUser(accessToken)</c> faz do lado da Pacto. Não há chave desta
/// API no navegador.
/// </para>
/// <para>
/// A escolha do sistema é a fronteira real: sem a checagem de vendor, trocar de
/// escola no seletor global manteria a tela da EVO de pé para uma escola que nunca
/// escolheu a EVO.
/// </para>
/// </remarks>
public sealed class ExigirAdminAzulia(IRepositorioAlunos alunos, Core.Azulia.ClienteSupabase supabase) : IEndpointFilter
{
    public const string ChaveItem = "chamador";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext contexto, EndpointFilterDelegate proximo)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(proximo);

        var http = contexto.HttpContext;
        var ct = http.RequestAborted;

        var cabecalho = http.Request.Headers.Authorization.ToString();
        if (!cabecalho.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Erros.Status(StatusCodes.Status401Unauthorized, "Sessão inválida");
        }

        var usuario = await supabase.UsuarioDoTokenAsync(cabecalho["Bearer ".Length..].Trim(), ct);
        if (!usuario.Ok)
        {
            return Erros.Status(StatusCodes.Status401Unauthorized, usuario.Erro);
        }

        var admin = await alunos.EhAdminAzuliaAsync(usuario.Valor, ct);
        if (!admin.Ok)
        {
            return Erros.Status(StatusCodes.Status502BadGateway, admin.Erro);
        }

        if (!admin.Valor)
        {
            return Erros.Status(StatusCodes.Status403Forbidden, "Acesso negado");
        }

        if (!Guid.TryParse(http.Request.RouteValues["schoolId"]?.ToString(), out var schoolId))
        {
            return Erros.Status(StatusCodes.Status400BadRequest, "school_id inválido");
        }

        var escola = await alunos.ObterEscolaAsync(schoolId, ct);
        if (!escola.Ok)
        {
            return Erros.Status(StatusCodes.Status502BadGateway, escola.Erro);
        }

        if (escola.Valor is null)
        {
            return Erros.Status(StatusCodes.Status404NotFound, "Escola não encontrada");
        }

        var exigido = http.GetEndpoint()?.Metadata.GetMetadata<VendorExigido>()?.Vendor ?? "evo";
        if (escola.Valor.IntegrationVendor != exigido)
        {
            // Mesmo código que a tela da Pacto já sabe tratar.
            return Erros.Status(StatusCodes.Status409Conflict, "VENDOR_MISMATCH");
        }

        http.Items[ChaveItem] = new Chamador(usuario.Valor, escola.Valor);
        return await proximo(contexto);
    }
}

public static class Erros
{
    public static IResult Status(int status, string mensagem) =>
        Results.Json(new { error = mensagem }, statusCode: status);

    public static IResult Ruim(string mensagem) => Status(StatusCodes.Status400BadRequest, mensagem);

    /// <summary>Falha ao falar com o sistema de gestão ou com o banco — não é culpa de quem chamou.</summary>
    public static IResult Externo(string mensagem) => Status(StatusCodes.Status502BadGateway, mensagem);

    public static Chamador Chamador(this HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return (Chamador)http.Items[ExigirAdminAzulia.ChaveItem]!;
    }
}
