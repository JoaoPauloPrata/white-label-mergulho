using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.NextFit;

/// <summary>Monta o cliente Next Fit de uma escola. Interface para os testes injetarem um falso.</summary>
public interface IFabricaClienteNextFit
{
    /// <summary>Com a Api Key que está no cofre.</summary>
    Task<Resultado<IClienteNextFit>> CriarAsync(ConfigEscolaNextFit config, CancellationToken ct);
}

/// <summary>É aqui — e só aqui — que a Api Key sai do cofre.</summary>
public sealed class FabricaClienteNextFit(
    Func<HttpClient> criarHttp,
    IRepositorioNextFit repositorio,
    TimeProvider tempo,
    ILoggerFactory logs) : IFabricaClienteNextFit
{
    public async Task<Resultado<IClienteNextFit>> CriarAsync(ConfigEscolaNextFit config, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!config.TemCredencial)
        {
            return Resultado<IClienteNextFit>.Falha("cadastre a Api Key da Next Fit primeiro");
        }

        // A chave só sai do cofre para um host da Next Fit.
        if (!CredencialNextFit.HostPermitido(config.ApiBaseUrl))
        {
            return Resultado<IClienteNextFit>.Falha("o endereço da API não é um endereço da Next Fit (https://….nextfit.com.br)");
        }

        var chave = await repositorio.ObterCredencialAsync(config.SchoolId, ct);
        if (!chave.Ok)
        {
            return chave.PropagarFalha<IClienteNextFit>();
        }

        var credencial = new CredencialNextFit(config.ApiBaseUrl, chave.Valor);
        return Resultado<IClienteNextFit>.Sucesso(
            new ClienteNextFit(criarHttp(), credencial, tempo, logs.CreateLogger<ClienteNextFit>()));
    }
}
