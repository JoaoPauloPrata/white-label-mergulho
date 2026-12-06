namespace AzuliaEvo.Api.Seguranca;

/// <summary>
/// Quem pode chamar esta API do navegador. Só as origens do Azulia: a tela manda o
/// token de sessão do admin, e um CORS aberto deixaria qualquer página usá-lo.
/// </summary>
public static class Cors
{
    /// <param name="origem">O cabeçalho <c>Origin</c> recebido.</param>
    /// <param name="permitidas">
    /// Origens exatas (<c>https://plataformaazulia.lovable.app</c>) ou, com
    /// <c>*.</c> na frente, um domínio cujos subdomínios HTTPS valem (as prévias da Lovable).
    /// </param>
    public static bool OrigemPermitida(string origem, IReadOnlyList<string> permitidas)
    {
        ArgumentNullException.ThrowIfNull(permitidas);

        if (!Uri.TryCreate(origem, UriKind.Absolute, out var uri))
        {
            return false;
        }

        foreach (var p in permitidas)
        {
            if (p.StartsWith("*.", StringComparison.Ordinal))
            {
                // ".lovable.app" — o ponto na frente impede "evil-lovable.app".
                if (uri.Scheme == Uri.UriSchemeHttps && uri.Host.EndsWith(p[1..], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            else if (string.Equals(origem.TrimEnd('/'), p.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
