using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using AzuliaEvo.Core.Azulia;
using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.Tecnofit;

/// <summary>Onde o token de acesso fica entre um cliente e outro. Só em memória.</summary>
public interface ICofreDeTokens
{
    /// <summary>O token guardado para esta credencial, se ainda não venceu.</summary>
    string? Obter(CredencialTecnofit credencial, DateTimeOffset agora);

    void Guardar(CredencialTecnofit credencial, TokenTecnofit token);

    void Esquecer(CredencialTecnofit credencial);
}

/// <summary>
/// Guarda o token pela impressão digital da credencial (sha256 da chave e do
/// segredo), nunca pela credencial em si. Trocar a chave na tela muda a impressão
/// digital, e o token da chave antiga deixa de ser usado sozinho.
/// </summary>
public sealed class CofreDeTokens : ICofreDeTokens
{
    private readonly ConcurrentDictionary<string, TokenTecnofit> _tokens = new(StringComparer.Ordinal);

    public string? Obter(CredencialTecnofit credencial, DateTimeOffset agora) =>
        _tokens.TryGetValue(Chave(credencial), out var t) && t.VenceEm > agora ? t.Valor : null;

    public void Guardar(CredencialTecnofit credencial, TokenTecnofit token) => _tokens[Chave(credencial)] = token;

    public void Esquecer(CredencialTecnofit credencial) => _tokens.TryRemove(Chave(credencial), out _);

    private static string Chave(CredencialTecnofit c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{c.BaseUrl}\n{c.ApiKey}\n{c.ApiSecret}")));
    }
}

/// <summary>Monta o cliente Tecnofit de uma escola. Interface para os testes injetarem um falso.</summary>
public interface IFabricaClienteTecnofit
{
    /// <summary>Com a credencial que está no cofre.</summary>
    Task<Resultado<IClienteTecnofit>> CriarAsync(ConfigEscolaTecnofit config, CancellationToken ct);

    /// <summary>
    /// Com uma credencial digitada agora na tela, ainda não gravada (descobrir
    /// unidades antes de salvar). O segredo só vive em memória durante a chamada.
    /// </summary>
    IClienteTecnofit CriarComCredencial(CredencialTecnofit credencial);
}

/// <summary>É aqui — e só aqui — que a chave e o segredo saem do cofre.</summary>
public sealed class FabricaClienteTecnofit(
    Func<HttpClient> criarHttp,
    IRepositorioTecnofit repositorio,
    LimitadorTecnofit limitador,
    ICofreDeTokens tokens,
    TimeProvider tempo,
    ILoggerFactory logs) : IFabricaClienteTecnofit
{
    public async Task<Resultado<IClienteTecnofit>> CriarAsync(ConfigEscolaTecnofit config, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!config.TemCredencial)
        {
            return Resultado<IClienteTecnofit>.Falha("cadastre a API_KEY e a API_SECRET da Tecnofit primeiro");
        }

        var par = await repositorio.ObterCredencialAsync(config.SchoolId, ct);
        if (!par.Ok)
        {
            return par.PropagarFalha<IClienteTecnofit>();
        }

        var credencial = new CredencialTecnofit(config.ApiBaseUrl, par.Valor.ApiKey, par.Valor.ApiSecret, config.TecnofitCompanyId);
        return Resultado<IClienteTecnofit>.Sucesso(CriarComCredencial(credencial));
    }

    public IClienteTecnofit CriarComCredencial(CredencialTecnofit credencial) =>
        new ClienteTecnofit(criarHttp(), credencial, limitador, tokens, tempo, logs.CreateLogger<ClienteTecnofit>());
}
