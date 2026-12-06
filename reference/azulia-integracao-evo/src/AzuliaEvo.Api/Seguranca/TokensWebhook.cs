using System.Security.Cryptography;
using System.Text;

namespace AzuliaEvo.Api.Seguranca;

/// <summary>
/// Token do webhook: aparece em claro UMA vez, na resposta da geração. O banco
/// guarda só o sha256 — nem o suporte recupera a URL depois. É o mesmo desenho do
/// token da Pacto (<c>gerarWebhookToken</c>).
/// </summary>
public static class TokensWebhook
{
    /// <summary>Prefixo próprio da EVO, para não confundir com o <c>azw_</c> da Pacto.</summary>
    public const string Prefixo = "aze_";

    /// <summary>Rotação: o token antigo continua valendo por este tempo.</summary>
    public static readonly TimeSpan GracaRotacao = TimeSpan.FromHours(48);

    public static string Novo()
    {
        var b64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return Prefixo + b64;
    }

    public static string Sha256(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>O suficiente para a tela mostrar <c>…/aze_7f3a••••</c>, nada que reconstrua o token.</summary>
    public static string PrefixoExibido(string token) => token[..(Prefixo.Length + 4)];
}
